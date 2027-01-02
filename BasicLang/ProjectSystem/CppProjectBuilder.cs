using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BasicLang.Compiler.CodeGen.CPlusPlus;
using BasicLang.Compiler.CodeGen.Net;
using BasicLang.Compiler.IR;
using BasicLang.Compiler.SemanticAnalysis;
using BasicLang.Net;

namespace BasicLang.Compiler.ProjectSystem
{
    /// <summary>
    /// Spec §10.1's phase model, named in code. The ordinals ARE the spec's — do not renumber
    /// them to match the section comments inside <see cref="CppProjectBuilder.EmitCore"/>, which
    /// carry their own older 1..7 numbering for a different partition of the same work.
    ///
    /// <para><b>Which phases run for IntelliSense</b> (<c>forIntelliSense: true</c>) — §10.1's
    /// table, verbatim, because "phases 1–4 give full C++ IntelliSense at zero publish cost" is
    /// a load-bearing claim and the only place it is written down in code:</para>
    /// <list type="table">
    /// <item><description>1 <see cref="ResolveReferences"/> — yes</description></item>
    /// <item><description>2 <see cref="TranspileToIr"/> — yes</description></item>
    /// <item><description>3 <see cref="CollectNetSurface"/> — yes</description></item>
    /// <item><description>4 <see cref="EmitNative"/> — yes</description></item>
    /// <item><description>5 <see cref="GenerateAndPublishShim"/> — <b>no</b></description></item>
    /// <item><description>6 <see cref="CompileAndLink"/> — no</description></item>
    /// <item><description>7 <see cref="Deploy"/> — no</description></item>
    /// </list>
    ///
    /// <para>1–5 live in <see cref="CppProjectBuilder.EmitCore"/> and 6–7 in
    /// <see cref="CppProjectBuilder.Build"/>. Phase 5 is LAST in <c>EmitCore</c> — after the
    /// toolchain gate, whose identity §10.2's cache key needs, and after the compile-database
    /// write, so a shim failure still leaves the editor's view of the project consistent.</para>
    /// </summary>
    internal enum CppBuildPhase
    {
        ResolveReferences = 1,
        TranspileToIr = 2,
        CollectNetSurface = 3,
        EmitNative = 4,
        GenerateAndPublishShim = 5,
        CompileAndLink = 6,
        Deploy = 7,
    }

    /// <summary>
    /// What spec §10.1's phase 5 actually did, reported on <see cref="CppEmitOutcome.PhaseFive"/>.
    ///
    /// <para><b>This exists so a skip test cannot be faked by the test seam.</b> Every phase-5
    /// skip looks identical from the outside — no shim path, nothing on disk — so a fixture
    /// asserting ABSENCE stays green if a future maintainer sets <c>publishShim: false</c> on its
    /// helper for speed, proving nothing at all. A test that names the REASON
    /// (<see cref="SkippedEmptySurface"/>, <see cref="SkippedForIntelliSense"/>) goes red the
    /// moment the seam is what did the skipping, because the seam reports
    /// <see cref="DisabledForTest"/>.</para>
    /// </summary>
    internal enum NetShimPhaseOutcome
    {
        /// <summary>EmitCore returned before reaching the phase-5 gate (an earlier failure).</summary>
        NotReached = 0,

        /// <summary>The <c>publishShim</c> test seam is off. Never happens in production.</summary>
        DisabledForTest,

        /// <summary>§10.1's table: IntelliSense runs phases 1–4 and never publishes.</summary>
        SkippedForIntelliSense,

        /// <summary>No .NET surface, so there is no shim to generate — every pre-P2a-2 project.</summary>
        SkippedEmptySurface,

        /// <summary>§10.2's content-hash cache validated a previous publish; nothing was rebuilt.</summary>
        CacheHit,

        /// <summary>A shim was generated and published, and the cache entry committed.</summary>
        Published,

        /// <summary>
        /// Phase 5 ran and FAILED — the shim could not be written, the publish failed, or ILC
        /// reported a BL6020 error. Distinct from <see cref="NotReached"/>, whose contract is
        /// "EmitCore returned before reaching the gate": leaving a phase-5 failure reported as
        /// NotReached made that docstring false, and made the enum unable to describe the one
        /// outcome most worth naming. Nothing branches on it (the failure is already on
        /// <c>result.Diagnostics</c>) — it exists so the enum is total.
        /// </summary>
        Failed,
    }

    public sealed class CppProjectBuildResult
    {
        public bool Success { get; set; }
        public string ExecutablePath { get; set; }    // set for OutputType=Exe on success
        public string OutputPath { get; set; }        // output dir
        public List<CppDiagnostic> Diagnostics { get; } = new List<CppDiagnostic>();
        public List<string> Messages { get; } = new List<string>();   // progress lines for CLI/IDE output
        public string RawToolchainOutput { get; set; } = "";
    }

    /// <summary>
    /// Everything <see cref="CppProjectBuilder.EmitCore"/> produces that a caller
    /// might continue from. <see cref="Completed"/> is the only success signal:
    /// when it is false the core already recorded the failure on the result.
    /// </summary>
    internal sealed class CppEmitOutcome
    {
        /// <summary>True when the core ran all the way through the compile-database
        /// write; false means the caller must stop and return the result as-is.</summary>
        public bool Completed { get; set; }
        public CppCompileRequest Request { get; set; }
        /// <summary>The resolved toolchain, or NULL — legitimately so on the IntelliSense
        /// path, which does not require one (the emitter falls back to the blessed clang++
        /// identity). Non-null whenever <see cref="Completed"/> is true on a BUILD, because
        /// EmitCore hard-fails BL6005/BL6015 first; that is the only reason Build may dereference
        /// it unguarded. The declared type cannot express this, and BasicLang.csproj has
        /// CS8602/CS8604 in NoWarn, so the compiler will not warn a future caller either.</summary>
        public CppToolchain Toolchain { get; set; }
        /// <summary>Resolved engine import library whose DLLs need deploying, or null.
        /// Always null on the IntelliSense path (link-time concern).</summary>
        public string EngineLib { get; set; }
        public string OutputDir { get; set; }
        public bool IsExe { get; set; }
        /// <summary>
        /// The .NET assembly closure resolved in phase 1 (spec §10.1) — the declared
        /// <c>&lt;Reference&gt;</c>/<c>&lt;PackageReference&gt;</c> assemblies, the framework set,
        /// and every reference diagnostic regardless of which path recorded it on
        /// <see cref="CppProjectBuildResult.Diagnostics"/>. Non-null whenever EmitCore got past
        /// phase 1, which is before every other phase; null only if it never ran at all.
        /// Tasks 8, 12, 14 and 15 consume this.
        /// </summary>
        public NetReferenceClosure NetReferences { get; set; }

        /// <summary>
        /// The .NET surface phase 3 collected (spec §10.1) — <see cref="NetSurface.Empty"/> for
        /// every project that does not touch .NET, which is what every consumer must treat as the
        /// normal case. Set on BOTH paths, so IntelliSense callers can see it too; null only if
        /// EmitCore never reached phase 3.
        /// </summary>
        public NetSurface Surface { get; set; }

        /// <summary>
        /// The AOT-published shim DLL phase 5 produced or found in the cache (spec §10.2/§10.4),
        /// or NULL — which is the normal answer for an empty surface, for the IntelliSense path
        /// (§10.1 promises IntelliSense never publishes), and for a build that stopped before
        /// phase 5. <see cref="Build"/>'s phase 7 copies it next to the executable; without that
        /// copy the program dies at startup in <c>blnet_load_module</c>.
        /// </summary>
        public string ShimDllPath { get; set; }

        /// <summary>
        /// What phase 5 did, and WHY when it did nothing — see <see cref="NetShimPhaseOutcome"/>
        /// for why the reason is carried rather than left to be inferred from
        /// <see cref="ShimDllPath"/> being null.
        /// </summary>
        public NetShimPhaseOutcome PhaseFive { get; set; } = NetShimPhaseOutcome.NotReached;
    }

    /// <summary>
    /// Builds a Language=Cpp project: gathers translation units, resolves
    /// includes/libs, emits compile_commands.json, drives CppToolchain, parses
    /// diagnostics, deploys engine DLLs. The ONLY native-project build path —
    /// shared verbatim by the CLI (Program.cs) and the IDE (BuildService) so the
    /// two entry points cannot drift.
    ///
    /// Everything up to and including the compile_commands.json write lives in
    /// <see cref="EmitCore"/>, which <see cref="IntelliSenseEmitter"/> also drives
    /// (toolchain-free, build gates bypassed). <see cref="Build"/> adds only the
    /// compile / link / deploy tail — there is no second emission implementation.
    /// </summary>
    public static class CppProjectBuilder
    {
        /// <summary>
        /// <paramref name="resolveById"/> / <paramref name="probeAvailability"/> are test
        /// seams for <see cref="CppToolchain.TryFindById"/> /
        /// <see cref="CppToolchain.ProbeAvailability"/> (null = the real ones), threaded
        /// through to <see cref="EmitCore"/>'s toolchain gate the same way
        /// resolveToolchain is. <paramref name="resolveToolchain"/> is the unpinned-project
        /// toolchain resolver (null = <see cref="CppToolchain.Find"/>); the IDE's
        /// BuildService injects an override-aware resolver here, keeping this compiler
        /// layer settings-agnostic.
        ///
        /// <para><paramref name="cancellationToken"/> (spec §10.3) is honored at the
        /// <see cref="CppBuildPhase"/> boundaries, where it throws
        /// <see cref="OperationCanceledException"/> naming the phase it stopped before — the
        /// cooperative-cancellation idiom, deliberately NOT a failed
        /// <see cref="CppProjectBuildResult"/>, because a user-initiated cancel must not be
        /// indistinguishable from a build error in the IDE's error list.</para>
        ///
        /// <para><b>An uncancelled build is completely unaffected.</b> The parameter is optional
        /// and defaults to <see cref="CancellationToken.None"/>, whose
        /// <c>IsCancellationRequested</c> is a constant false — so every existing caller keeps
        /// compiling unchanged and can never observe the exception.</para>
        ///
        /// <para><b>What is NOT interruptible yet.</b> Cancellation is checked BETWEEN phases,
        /// not inside them, so a long-running step still runs to completion: notably the blocking
        /// NuGet restore in phase 1 (see <see cref="RestorePackagesForClosure"/>), because
        /// <c>PackageManager.RestoreAsync</c> accepts no token and it is shared with the C#
        /// backend. Making that interruptible is a PackageManager change, not this one.</para>
        /// </summary>
        public static CppProjectBuildResult Build(ProjectFile project, string configuration,
            Func<string, CppToolchain> resolveById = null,
            Func<CppToolchainAvailability> probeAvailability = null,
            Func<CppToolchain> resolveToolchain = null,
            CancellationToken cancellationToken = default)
        {
            var result = new CppProjectBuildResult();
            var emit = EmitCore(project, configuration, result,
                resolveToolchain ?? CppToolchain.Find, forIntelliSense: false, resolveById, probeAvailability,
                cancellationToken: cancellationToken);
            if (!emit.Completed)
                return result;

            var request = emit.Request;

            // ---- Phase 6 (spec §10.1): compile + link ----
            Checkpoint(cancellationToken, CppBuildPhase.CompileAndLink);
            var (ok, output) = emit.Toolchain.Compile(request);
            ApplyCompileOutcome(result, ok, output, emit.OutputDir, project.FilePath);
            if (!result.Success)
                return result;

            if (emit.IsExe) result.ExecutablePath = request.OutputPath;
            result.Messages.Add($"Output: {request.OutputPath}");

            // ---- Phase 7 (spec §10.1): deploy ----
            // Cancellation is checked here rather than per-DLL: on a build that is going to
            // SUCCEED, a half-deployed output dir next to a linked exe is worse than a fully
            // deployed one, and the copies are milliseconds. That reasoning is about CANCELLING
            // a healthy build and does not extend to a FAILING one — the shim deploy below
            // returns early on failure, deliberately: "fully deployed" is neither achievable nor
            // desirable once the build is fatally broken, and the likeliest trigger (the previous
            // exe still running) would otherwise bury the BL6006 under a cascade of
            // "warning: could not deploy" lines naming DLLs that were never the problem.
            Checkpoint(cancellationToken, CppBuildPhase.Deploy);

            // ---- .NET shim deploy (spec §10.4) ----
            // The published shim is a SELF-CONTAINED native DLL (NativeLib=Shared), so this is an
            // ordinary File.Copy exactly like the engine and MinGW runtime deploys below — no .NET
            // runtime is required on the target machine, which is transport A's whole value.
            // blnet_startup.g.cpp loads it by BARE NAME, and the OS resolves a bare name from the
            // executable's own directory first, so "next to the exe" is not a convenience: it is
            // where the loader will look.
            // Null for every project with an empty .NET surface — i.e. every project that existed
            // before P2a-2 — so this line is inert for all of them.
            //
            // NOT DeployDll: that one warns and carries on, which is right for the engine and
            // MinGW runtime DLLs below (a stale copy of those still works) and wrong for this one.
            // See DeployShimDll.
            if (emit.ShimDllPath != null && !DeployShimDll(result, emit.OutputDir, emit.ShimDllPath))
                return result;

            // ---- Engine DLL deploy ----
            if (emit.EngineLib != null)
                foreach (var dll in EngineDeployment.LocateNativeDlls(emit.EngineLib))
                    DeployDll(result, emit.OutputDir, dll);

            // ---- MinGW C++ runtime deploy ----
            // A MinGW-linked exe (g++ / winlibs-clang) dynamically imports libstdc++-6.dll,
            // libgcc_s_seh-1.dll and libwinpthread-1.dll. With the toolchain off PATH the exe
            // cannot resolve them at standalone launch ("libstdc++-6.dll not found"), so copy
            // them next to it. Self-detecting via the compiler's bin dir: a no-op for MSVC-ABI
            // toolchains (none of those DLLs live beside cl/clang there) and for libraries.
            if (emit.IsExe)
                foreach (var dll in CppRuntimeDeployment.LocateRuntimeDlls(emit.Toolchain?.ResolveCompilerDirectory()))
                    DeployDll(result, emit.OutputDir, dll);

            return result;
        }

        /// <summary>
        /// Deploys the AOT-published shim (spec §10.4). Returns false — having recorded a BL6006 —
        /// when the copy fails.
        ///
        /// <para><b>Why this one is fatal where <see cref="DeployDll"/> is tolerant.</b> A stale or
        /// missing engine/MinGW DLL is survivable; a stale or missing SHIM is not, and both of its
        /// failure shapes are actively misleading:</para>
        /// <list type="bullet">
        /// <item><description><b>Missing</b> — <c>blnet_startup.g.cpp</c> cannot load the module and
        /// the program exits with <c>NetProxyEmitter.StartupFailureExitCode</c> before reaching
        /// <c>main</c>. The user gets an exit code and no explanation, from a build that said
        /// "succeeded".</description></item>
        /// <item><description><b>STALE</b> — the far worse one. <c>File.Copy(overwrite: true)</c>
        /// failing leaves the PREVIOUS shim beside a freshly regenerated proxy table, so a slot
        /// whose signature changed now binds to the old export. §9.3's handshake fails, or worse it
        /// passes and a call goes through a mismatched signature — and it all looks like a codegen
        /// bug.</description></item>
        /// </list>
        /// <para>Both are ordinary: the previous run's exe still holding the DLL open, or antivirus
        /// briefly locking a freshly written native binary. Failing the build names the real
        /// problem at the moment it happens, on <c>Diagnostics</c> (which the IDE error list reads)
        /// rather than on <c>Messages</c> (which the GUI Shell discards).</para>
        /// </summary>
        private static bool DeployShimDll(CppProjectBuildResult result, string outputDir, string shimDll)
        {
            try
            {
                File.Copy(shimDll, Path.Combine(outputDir, Path.GetFileName(shimDll)), overwrite: true);
                result.Messages.Add($"Deployed {Path.GetFileName(shimDll)}");
                return true;
            }
            catch (Exception ex)
            {
                Fail(result, "BL6006",
                    $"Could not deploy the .NET shim '{Path.GetFileName(shimDll)}' next to the "
                    + $"executable: {ex.Message} The program loads this DLL by name at startup and "
                    + "cannot run without it, and a stale copy left in place would be bound to a "
                    + "proxy table that no longer matches. Close any still-running instance of the "
                    + "program (or whatever else holds the file open) and build again.",
                    result.ExecutablePath ?? outputDir);
                return false;
            }
        }

        // Copy one DLL next to the built exe. A locked DLL (a previous game run still
        // open) must never discard a successful build result — warn and continue,
        // mirroring the CLI's existing deploy precedent. The SHIM is deliberately NOT
        // deployed through here — see DeployShimDll for why it is fatal instead.
        private static void DeployDll(CppProjectBuildResult result, string outputDir, string dll)
        {
            try
            {
                var dest = Path.Combine(outputDir, Path.GetFileName(dll));
                File.Copy(dll, dest, overwrite: true);
                result.Messages.Add($"Deployed {Path.GetFileName(dll)}");
            }
            catch (Exception ex)
            {
                result.Messages.Add($"warning: could not deploy {Path.GetFileName(dll)}: {ex.Message}");
            }
        }

        /// <summary>
        /// The shared emission core: partition sources, transpile, generate and write
        /// obj/gen, resolve the toolchain, assemble the compile request, write
        /// obj/compile_commands.json. Used by <see cref="Build"/> (which continues to
        /// compile/link) and by <see cref="IntelliSenseEmitter"/> (which stops here).
        ///
        /// <paramref name="forIntelliSense"/> is a MODE SELECTOR, not just a gate switch: it
        /// also suppresses build-progress messages, skips creating bin/&lt;config&gt; (opening
        /// a project is not a build), and makes a failed compile-database write fatal rather
        /// than advisory (the database is IntelliSense's whole deliverable, but only a hint
        /// to a build). Grep <c>forIntelliSense</c> for the full set of sites.
        ///
        /// The gates it bypasses are the ones that are BUILD rules rather than IntelliSense
        /// rules — none of them changes a compile flag:
        /// <list type="bullet">
        /// <item>BL6007 no-sources — a project mid-creation still deserves completion.</item>
        /// <item>The entry-point rule — a project with no <c>Sub Main</c> YET would
        /// otherwise get no headers at all, which is the normal mid-edit state.</item>
        /// <item>BL6005 no-toolchain (and BL6015 pinned-toolchain-missing) — the entire
        /// point of the seam.</item>
        /// <item>BL6025 library-output-uses-.NET — a LINK-time rule (the startup object cannot
        /// be guaranteed to survive being pulled from a static archive). Enforcing it here would
        /// deny the project every generated header, and with them every completion.</item>
        /// <item>Native libs (BL6009) and the engine framework auto-link — LINK-time
        /// concerns. <c>request.Libraries</c> never reaches <c>CppToolchain.FlagsFor</c>,
        /// so libraries contribute NOTHING to a compilation database (it carries compile
        /// flags only). Skipping them loses nothing and stops a game project whose engine
        /// .lib does not resolve from being denied IntelliSense entirely.</item>
        /// </list>
        /// A transpile failure is deliberately NOT bypassed: broken source yields no IR at
        /// all, and failing here returns BEFORE the obj/gen clean, so the last good headers
        /// survive for clangd to keep serving. Regen-on-success-only, never wipe on failure.
        ///
        /// <paramref name="resolveToolchain"/> is a factory rather than a value so the probe
        /// stays lazy and keeps its original position (after the obj/gen write) — the
        /// ordering Task 8's test pins.
        ///
        /// <para>This method is spec §10.1 phases 1–<b>5</b> (<see cref="CppBuildPhase"/>); phases
        /// 6–7 are <see cref="Build"/>'s tail. Phase 5 went live in P2a-2 Task 7b and is the LAST
        /// thing this method does — see the block itself for why it sits after the toolchain gate
        /// and the compile-database write, and <see cref="CppEmitOutcome.PhaseFive"/> for what it
        /// reports back.</para>
        /// </summary>
        /// <param name="surfaceOverride">
        /// <b>A TEST SEAM, and nothing else.</b> Phase 3
        /// (<see cref="CppBuildPhase.CollectNetSurface"/>) runs
        /// <see cref="NetSurfaceCollector.Collect"/> since P2a-2 Task 3; a non-null override
        /// SUBSTITUTES for the collector wholesale (the collector does not run, and no
        /// collector diagnostics are produced) — it is not a second, parallel input. Kept so
        /// tests can hand the pipeline an arbitrary surface without authoring IR carriage or a
        /// <c>&lt;NetProxy&gt;</c>. Production callers pass null.
        /// </param>
        /// <param name="cancellationToken">
        /// See <see cref="Build"/>. Honored at phase boundaries only; defaults to
        /// <see cref="CancellationToken.None"/>, so existing callers are unaffected.
        /// </param>
        /// <param name="publishShim">
        /// <b>A TEST SEAM, and nothing else.</b> False makes phase 5
        /// (<see cref="CppBuildPhase.GenerateAndPublishShim"/>) a complete no-op:
        /// <see cref="CppEmitOutcome.ShimDllPath"/> stays null and nothing is generated,
        /// published or cached. It exists because phase 5 spawns <c>dotnet publish</c> for tens of
        /// seconds, which a fixture asserting on <c>obj/gen</c> file sets or on a diagnostic has no
        /// business paying for — and because a <paramref name="surfaceOverride"/> surface is
        /// hand-built and may name types no assembly declares, which would fail the shim compile
        /// for reasons that say nothing about the code under test. Production callers pass true
        /// (the default); a test that WANTS phase 5 uses a real program and
        /// <c>[Category("Integration")]</c>.
        /// </param>
        internal static CppEmitOutcome EmitCore(ProjectFile project, string configuration,
            CppProjectBuildResult result, Func<CppToolchain> resolveToolchain, bool forIntelliSense,
            Func<string, CppToolchain> resolveById = null,
            Func<CppToolchainAvailability> probeAvailability = null,
            NetSurface surfaceOverride = null,
            CancellationToken cancellationToken = default,
            bool publishShim = true)
        {
            // Before ANY side effect — a token already cancelled on entry must leave the project
            // directory exactly as it found it (no bin/<config>, no obj/gen, no restore).
            Checkpoint(cancellationToken, CppBuildPhase.ResolveReferences);

            // Phase 0 guard: NewCOM component output is not wired yet.
            if (string.Equals(project.OutputType, "Component", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException(
                    "NewCOM component output (OutputType=Component) is not yet wired. " +
                    "Phase 1 (IL2CPP component emission) is pending; use the manual C++ annotation path meanwhile.");

            var outcome = new CppEmitOutcome();
            var projectDir = Path.GetDirectoryName(project.FilePath) ?? ".";
            var outputName = project.AssemblyName ?? project.ProjectName ?? "Program";
            var isExe = !string.Equals(project.OutputType, "Library", StringComparison.OrdinalIgnoreCase);
            outcome.IsExe = isExe;

            // Native projects use bin/<config> in BOTH entry points (no TFM — it
            // is meaningless for native output). Only a real build creates it:
            // opening a project in the IDE must not litter it with empty output
            // dirs, and nothing on the IntelliSense path writes there (the compile
            // database keys off projectDir, not the working directory).
            var outputDir = Path.Combine(projectDir, "bin", configuration);
            if (!forIntelliSense)
                Directory.CreateDirectory(outputDir);
            // NOTE: reported on BOTH paths, but for IntelliSense this is where output WOULD
            // go — the directory is deliberately not created, so it may not exist.
            result.OutputPath = outputDir;
            outcome.OutputDir = outputDir;

            var objGenDir = Path.Combine(projectDir, "obj", "gen");

            // ---- Resolve .NET references (spec §10.1 phase 1) ----
            // Deliberately unnumbered: the spec's phase 1 is THIS, and its phase 2 is the BL->IR
            // transpile that the "3." below already covers, so any ordinal here would put the
            // file's 1..7 permanently one out of step with the spec's. Position conveys "first".
            // Runs on BOTH paths. Until P2a-1 every reference element was parsed into the project
            // model and then silently discarded on the native path (Program.cs returned before
            // restore, and this builder read no reference item at all), so a typo'd <HintPath>
            // produced no output whatsoever. BL6021 replaces that silence.
            //
            // INERTNESS: a project that declares no <Reference>/<PackageReference>/
            // <ProjectReference> — which is every native project that exists today — produces
            // zero diagnostics, an empty declared set, and touches neither the network nor the
            // project directory here. Nothing in this block requires a toolchain, so it is safe
            // on the toolchain-free IntelliSense path.
            var (packageAssemblies, packageErrors) =
                RestorePackagesForClosure(project, configuration, forIntelliSense);
            var netReferences = NetReferenceResolver.Resolve(
                project, project.FilePath, packageAssemblies, packageErrors);

            // P2a-1 Task 8 (spec §6.5): the analyzer's warning-only .NET resolver, built over this
            // closure. MEMOIZED — one resolver for every unit of this compilation — and LAZY: the
            // Roslyn metadata read happens only if some unit actually names an unclaimed .NET type,
            // so a project that touches no .NET pays nothing and the toolchain-free IntelliSense
            // path is unaffected.
            NetTypeResolver netResolver = null;
            Func<NetTypeResolver> netResolverFactory = () =>
                netResolver ??= NetTypeResolver.Create(netReferences.All);

            // The resolver's OWN diagnostics (BL6021 for a reference Roslyn cannot read as
            // metadata) belong to the closure, MERGED — not to a third bag and not to
            // result.Diagnostics directly. IntelliSenseEmitterTests pins that
            // outcome.NetReferences.Diagnostics is the complete record; a second channel would
            // break it and start denying header regeneration. Only forced when the project
            // DECLARED something, because the framework set is already filtered to managed
            // assemblies and can produce none of these.
            if (netReferences.AssemblyPaths.Count > 0)
            {
                var resolverDiagnostics = netResolverFactory().Diagnostics;
                if (resolverDiagnostics.Count > 0)
                {
                    netReferences = new NetReferenceClosure(
                        netReferences.AssemblyPaths,
                        netReferences.FrameworkPaths,
                        netReferences.Diagnostics.Concat(resolverDiagnostics).ToList());
                }
            }

            outcome.NetReferences = netReferences;

            // Diagnostics reach result ONLY on a build. IntelliSense's OUTPUTS stay byte-for-byte
            // as they were (it does pay for the resolution work itself): it bypasses the
            // BUILD-rule gates (BL6007/BL6005/BL6009) for the same reason — an unresolvable
            // reference must not cost the user their generated headers — and IntelliSenseEmitter
            // derives Success from outcome.Completed, so an error here would otherwise turn a
            // perfectly good header regeneration into an Output-panel failure line on every typo'd
            // HintPath. outcome.NetReferences.Diagnostics is the complete record on both paths.
            // Pinned by IntelliSenseEmitterTests.Emit_WithUnresolvableReference_*.
            if (MergeNetDiagnostics(netReferences.Diagnostics, ref netReferences, outcome, result,
                    project.FilePath, forIntelliSense, alreadyOnClosure: true) > 0)
            {
                return outcome;   // Completed stays false — the caller returns the result as-is.
            }

            // ---- 1. Partition sources ----
            // BasicLang sources are transpiled to C++; C++ translation units compile
            // directly. Headers and anything else are ignored (reachable via the
            // include path). Build-output dirs (bin/obj) are never sources.
            var blSources = project.GetSourceFiles()
                .Where(f => !ProjectFile.IsInBuildOutputDir(projectDir, f))
                .Where(f => ProjectFile.BasicLangSourceExtensions.Contains(
                    Path.GetExtension(f).ToLowerInvariant()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var userTus = project.GetCppTranslationUnits()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // ---- 2. Nothing to build ----
            // Bypassed for IntelliSense: an empty project mid-creation gets a degenerate
            // (empty) compile database rather than a hard error.
            if (!forIntelliSense && blSources.Count == 0 && userTus.Count == 0)
            {
                // Explicit <Compile> items get a message about THOSE items; only the
                // no-items case actually ran the directory glob.
                var message = project.SourceFiles.Count > 0
                    ? "No C++ translation units or BasicLang sources among the project's <Compile> items (listed items may be missing on disk or headers-only)."
                    : "Project contains no C++ translation units and no BasicLang sources (looked under "
                      + projectDir + ", excluding bin/ and obj/).";
                Fail(result, "BL6007", message, project.FilePath);
                return outcome;
            }

            // ---- 3. Transpile stage (BasicLang -> C++) — spec §10.1 phase 2 ----
            Checkpoint(cancellationToken, CppBuildPhase.TranspileToIr);
            CompilationResult compilation = null;
            List<IRModule> unitIRs = null;
            var basicLangMainCount = 0;
            if (blSources.Count > 0)
            {
                // ⛔ OptimizeAggressive asks the SAME question as the CLI's managed build route
                // (ProjectFile.OptimizationsEnabledFor): a Release build runs the aggressive IR
                // pipeline here exactly as it does on C#, JavaScript and MSIL. Leaving it unset (it
                // was, until task #134) silently ran the STANDARD pipeline for every C++ project in
                // every configuration. Here in EmitCore, not in Build, so the IntelliSense headers
                // carry the same code the build compiles.
                var compiler = new BasicCompiler(new CompilerOptions
                {
                    TargetBackend = "cpp",
                    NetResolverFactory = netResolverFactory,
                    OptimizeAggressive = project.OptimizationsEnabledFor(configuration),
                });
                compilation = compiler.CompileProjectFiles(blSources);

                // The analyzer's §6.5 findings. MERGED into the closure's existing bag — not
                // a third channel — because IntelliSenseEmitterTests pins
                // outcome.NetReferences.Diagnostics as the complete record. Merged before the
                // failure return so a unit that failed for an unrelated reason still carries
                // them. Since the P2a-2 flip (§6.3) this is the native path's build-breaking
                // channel: every finding arrives IsWarning:false, MergeNetDiagnostics routes
                // it through Fail(), and the returned error count arms the abort below.
                var analyzerNetErrors = MergeNetDiagnostics(
                    compilation.NetDiagnostics, ref netReferences, outcome, result,
                    project.FilePath, forIntelliSense);

                // Mapped on success as well as failure: analyzer warnings are non-fatal
                // (a SUCCESSFUL compilation can carry Warning-severity entries) and must
                // surface as CppDiagnostic { IsWarning = true }. AddTranspileDiagnostic
                // never touches result.Success, so warnings cannot fail the build here.
                MapTranspileDiagnostics(result, compiler, compilation, project.FilePath);

                if (!compilation.Success)
                {
                    // On failure result.Units is empty; errors are attributed per-unit
                    // through the registry (mirrors BuildService.MapCompilerDiagnostics).
                    result.Success = false;
                    return outcome;   // Completed stays false — note this returns BEFORE the
                                      // obj/gen clean, which is what preserves stale headers.
                }

                // The flip's fail-fast (§6.3/D-P3): a program with .NET errors
                // (BL6016/17/18/19/23/24) stops HERE — the capability checker and codegen
                // never run on it, which is what keeps resolved-.NET shapes out of the
                // checker's BL6001 string blob. Pinned by
                // NetInertnessTests.NetFindingsAreNativeErrors_FailingTheBuild.
                if (analyzerNetErrors > 0)
                    return outcome;   // Completed stays false; Fail already set Success = false.

                unitIRs = compilation.Units.Select(u => u.IR).Where(ir => ir != null).ToList();
                // Count Main from the PER-UNIT IRs, never CombinedIR: the combiner is
                // first-wins on duplicate cross-file Sub Main, so CombinedIR has at most
                // one (Task 3 probe pins this). Registry.Modules == compilation.Units here
                // (we already returned on failure); it is used only for failure-safety
                // symmetry with MapTranspileDiagnostics, which reads the registry directly.
                basicLangMainCount = CountBasicLangMains(compiler.Registry.Modules.Select(u => u.IR));
            }

            // ---- Collect the .NET surface (spec §10.1 phase 3) ----
            // Runs on BOTH paths (§10.1's table: IntelliSense includes phase 3, so a declared
            // <NetProxy> project gets its proxy headers for clangd too). P2a-2 Task 3: the
            // collector is LIVE — §7.1's used-only walk over the optimized IR (the module
            // GenerateSplit emits from) plus §7.2's <NetProxy> expansion. Every project without
            // Task-2 carriage and without a <NetProxy> still collects NetSurface.Empty, which is
            // what keeps the artifact merge below inert for the entire existing repo
            // (NetInertnessTests + NetBuildPipelineTests are the standing gates).
            Checkpoint(cancellationToken, CppBuildPhase.CollectNetSurface);
            NetSurface surface;
            // §11.3's tier-1 provenance, declared half: (mangled export → the <NetProxy> item that
            // produced it). Filled by the collector because it is the last place that still knows
            // WHICH declaration a member came from. The §7.1 call-site half rides on
            // compilation.NetCallSiteOrigins; phase 5 merges the two.
            var declaredProvenance = new List<KeyValuePair<string, NetWrapperOrigin>>();
            if (surfaceOverride != null)
            {
                surface = surfaceOverride;   // the test seam substitutes for the collector
            }
            else
            {
                // Collector diagnostics (BL6022/BL6023/BL6026) ride the SAME two channels the
                // reference-resolution and analyzer findings above use — MergeNetDiagnostics
                // is that shared shape.
                var collectorDiagnostics = new List<NetReferenceDiagnostic>();
                surface = NetSurfaceCollector.Collect(
                    compilation?.CombinedIR is IRModule combined
                        ? new[] { combined }
                        : Array.Empty<IRModule>(),
                    project, netResolverFactory, collectorDiagnostics, declaredProvenance);

                if (MergeNetDiagnostics(collectorDiagnostics, ref netReferences, outcome, result,
                        project.FilePath, forIntelliSense) > 0)
                {
                    return outcome;   // Completed stays false.
                }
            }
            outcome.Surface = surface;

            // ---- 4. Entry-point rule (pre-link, so 0/2-main cases give clickable diags) ----
            // Bypassed for IntelliSense: "no Sub Main yet" is the normal mid-edit state and
            // must not cost the user their headers. Skipping the block also skips reading
            // every user TU off disk, which the rule is the only consumer of.
            if (!forIntelliSense)
            {
                var cppMains = userTus
                    .Select(t => (file: Path.GetFileName(t), count: NativeEntryPoints.CountCppMains(TryReadAllText(t))))
                    .ToList();
                var entryDiags = NativeEntryPoints.Apply(isExe, basicLangMainCount, cppMains);
                if (entryDiags.Count > 0)
                {
                    result.Diagnostics.AddRange(entryDiags);
                    result.Success = false;
                    return outcome;
                }
            }
            // BasicLang owns the single entry point iff it has the one Main; if the sole
            // entry is a user C++ main, basicLangMainCount == 0 so emitMain is false and
            // the C++ side provides main().
            var emitMain = isExe && basicLangMainCount == 1;

            // ---- BL6025: a library output cannot use .NET (spec §9.5, §14.12) ----
            // §9.5 reads the rule off emitMain, whose false case covers TWO shapes — a
            // user-written C++ main() in an executable, and a library with no main at all. Only
            // the SECOND is rejected, so the condition here is !isExe and not !emitMain: an exe
            // whose entry point is hand-written C++ is fully supported (blnet_startup.g.cpp's
            // static-initializer object covers both executable shapes). What v1 cannot do is make
            // that object survive being pulled from a static archive no symbol references —
            // a linker problem, deferred as §15.13.
            //
            // INERT: surface.IsNonEmpty is false for every project in the repo, so a library
            // builds exactly as it does today. Bypassed for IntelliSense alongside the other
            // BUILD-rule gates (BL6007, the entry-point rule, BL6005/BL6015): refusing a
            // library's generated headers would cost the user every completion in the editor to
            // enforce a rule that only bites at link time.
            if (!forIntelliSense && !isExe && surface.IsNonEmpty)
            {
                Fail(result, "BL6025",
                    "A library output cannot use .NET. This project's OutputType is Library and it "
                    + "has a non-empty .NET surface, but the generated startup object that loads the "
                    + "shim and performs the ABI handshake only runs from an executable. Change "
                    + "<OutputType> to Exe, or remove the .NET usage.",
                    project.FilePath);
                return outcome;
            }

            // ---- 5. Generate the native artifact set (spec §10.1 phase 4) ----
            // TWO producers, ONE merged file set (§9.5): GenerateSplit's per-module C++, keyed on
            // the presence of .bas sources, and NetProxyEmitter's .NET artifacts, keyed on the
            // SURFACE. Neither gates the other — a pure-C++ project that reaches .NET gets the
            // proxy artifacts with no .bas file in sight, and a BasicLang project with no .NET
            // gets exactly what it got before this task existed.
            Checkpoint(cancellationToken, CppBuildPhase.EmitNative);

            // GenerateSplit's precondition: projectName must be filename-safe (it is
            // used verbatim in <Project>.g.h etc). The builder owns that guarantee.
            // Hoisted out of the .bas gate because the shim assembly name derives from it too.
            var safeProject = SanitizeProjectName(outputName);

            CppSplitResult split = null;
            if (blSources.Count > 0)
            {
                // ---- 5a. Pure codegen (BL6001) — no file IO happens in here. -------------
                // Generate the full file set into memory BEFORE touching obj/gen. A codegen
                // failure (CppCapabilityException on an unsupported construct, or the
                // reserved-name ArgumentException) must NOT wipe the previously generated
                // headers: IntelliSense (clangd) reads them between builds, so one
                // unsupported construct silently destroying every header is a real
                // regression. split.Files is fully in-memory, so generate -> clean -> write
                // is a safe reorder, not a redesign.
                try
                {
                    // Debug-only #line: keyed off the SAME per-config DebugSymbols bit that
                    // decides /Zi | -g (CppCompileRequest below) so source-mapped line tables
                    // and debug info always travel together. Release output stays
                    // byte-identical (DebugSymbols defaults false there, ProjectFile.cs).
                    // IntelliSense emission stays clean: clangd serves the generated headers
                    // to user .cpp and #line would remap its diagnostics onto .bas lines.
                    bool emitLineDirectives = !forIntelliSense;
                    if (emitLineDirectives
                        && project.Configurations.TryGetValue(configuration, out var cfgForCodegen))
                        emitLineDirectives = cfgForCodegen.DebugSymbols;
                    split = new CppCodeGenerator(new CppCodeGenOptions
                    {
                        EmitLineDirectives = emitLineDirectives
                    }).GenerateSplit(compilation.CombinedIR, safeProject, unitIRs, emitMain);
                }
                catch (CppCapabilityException ex)
                {
                    // The CODE comes off the exception (P2a-2 Task 7a): the checker's own blob
                    // stays BL6001 (D-P3), while a lowering refusal reports its real §11.4 code
                    // — BL6017/BL6019. Hard-coding BL6001 here showed users one code over text
                    // that named another.
                    Fail(result, ex.DiagnosticCode, ex.Message, project.FilePath);
                    return outcome;
                }
                catch (ArgumentException ex)
                {
                    // Reserved-name collision (a module named like a generated file) — the
                    // exception message names the offending module.
                    Fail(result, "BL6001", ex.Message, project.FilePath);
                    return outcome;
                }
            }

            // ---- 5b. The .NET artifact set (§9.1), also pure — no file IO in here. --------
            // Keyed on the SURFACE alone: an empty surface returns an empty dictionary and an
            // empty TU list, which is what collapses everything below back to today's behavior.
            //
            // P2a-2 Task 7a: NetProxyEmitter's NotSupportedException (a ByRef handle/String
            // parameter — §8.3 leaves their ownership unspecified) became REACHABLE the moment
            // the collector populated real surfaces, so it maps to BL6019 here ("unsupported
            // marshaling at the boundary", §11.4) — a diagnostic, never a crash. Reaching it
            // needs a <NetProxy>-declared member the §7.2 omission filter admitted (a BL call
            // site with a ByRef winner is refused by the analyzer first).
            //
            // The code is SPELLED HERE rather than read off the exception (contrast the
            // CppCapabilityException arm above, which reports ex.DiagnosticCode): this is a
            // plain NotSupportedException carrying no code, and the emitter has exactly ONE
            // throw site, so BL6019 is exhaustive for it. Unifying the two channels means
            // giving that throw a code-bearing type — deliberately not done.
            //
            // P2a-2 Task 8 did NOT delete this throw (an earlier version of this comment said
            // it would). Task 8 lowered §8.3's ref/out pointer slots for the by-value SCALAR
            // rows plus Char and the single-slot §6.4 pairs — the shapes NetProxyEmitter
            // already emitted — and put a POSITIONED BL6019 in front of the two it still
            // refuses (ByRef String, ByRef handle: §8.3 leaves their ownership unspecified and
            // guessing is a double release). So this stays the residual, POSITIONLESS channel
            // for the one route that bypasses the analyzer: a <NetProxy>-declared member the
            // §7.2 omission filter admitted. Task 8c owns the remaining wire forms.
            IReadOnlyDictionary<string, string> netArtifacts;
            try
            {
                netArtifacts = NetProxyEmitter.Emit(
                    surface,
                    NetProxyEmitter.ShimModuleFileName(NetShimGenerator.ShimAssemblyName(safeProject)));
            }
            catch (NotSupportedException ex)
            {
                Fail(result, "BL6019", ex.Message, project.FilePath);
                return outcome;
            }
            var netTus = NetProxyEmitter.TranslationUnitFileNames(surface);

            // BL6027 (facade decision D8): a C++ name two or more .NET things would share. The
            // facade omits every side rather than picking one, and says so HERE because the
            // alternative — a comment inside obj/gen/blnet_facade.g.hpp — is not a diagnostic:
            // nobody opens a generated header to discover why a name they expected is missing.
            //
            // ALWAYS a warning, never an error. The proxy table is complete and each colliding
            // member stays callable under its mangled name, so the build is correct and merely
            // less ergonomic; failing it would let a convenience header stop a working project
            // from building. MergeNetDiagnostics' return is therefore deliberately ignored — it
            // counts ERRORS, and there are none to count here.
            MergeNetDiagnostics(NetProxyEmitter.FacadeDiagnostics(surface), ref netReferences,
                outcome, result, project.FilePath, forIntelliSense);

            // ---- 5c. File IO (BL6006) — a separate try so an IO fault is never -----------
            // mislabeled as a codegen error. ArgumentException belongs to BL6006 HERE
            // (an invalid path out of Path.Combine/WriteAllText), which is exactly why
            // the two stages cannot share one catch list: the same exception type means
            // "codegen rejected a name" above and "the filesystem rejected a path" here.
            // (A mid-loop IO fault at the write step can still leave a partial set —
            // a genuine environment failure, out of scope.)
            //
            // The gate is the MERGED set being non-empty, NOT blSources.Count > 0. Those are the
            // same condition whenever the surface is empty — codegen failure already returned, so
            // split != null iff there were .bas sources — which is why an existing project's
            // obj/gen is untouched by this change, down to whether the directory gets created at
            // all. It is NOT a widened `if`: split stays null for a pure-C++ project and is
            // dereferenced only under its own null check (§9.5).
            var hasGeneratedArtifacts = split != null || netArtifacts.Count > 0;
            if (hasGeneratedArtifacts)
            {
                try
                {
                    // Stale generated files from renamed/removed modules would otherwise
                    // still compile — clean before writing the fresh set (OrdinalIgnoreCase-
                    // safe on Windows).
                    foreach (var stale in CleanGeneratedDir(objGenDir))
                        result.Messages.Add($"warning: could not delete stale generated file {stale}");
                    Directory.CreateDirectory(objGenDir);
                    // split first, then the .NET artifacts — the two name sets are disjoint, so
                    // the order is documentation rather than precedence, and split's writes stay
                    // in the position (and the order) they have always been in.
                    if (split != null)
                        foreach (var kv in split.Files)
                            File.WriteAllText(Path.Combine(objGenDir, kv.Key), kv.Value);
                    foreach (var kv in netArtifacts)
                        File.WriteAllText(Path.Combine(objGenDir, kv.Key), kv.Value);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                                                             || ex is ArgumentException
                                                             || ex is NotSupportedException)
                {
                    Fail(result, "BL6006", "Failed to write generated C++ to obj/gen: " + ex.Message,
                        project.FilePath);
                    return outcome;
                }
            }

            // The UNION of both producers' translation units (§9.5). Without blnet_startup.g.cpp
            // in here the .NET artifacts would be emitted and then never compiled or linked.
            // split's TUs keep their original order and position; the de-dup is belt-and-braces
            // against a module whose generated .g.cpp name collides with a blnet artifact (both
            // sets live in one directory, so a collision would otherwise pass the same file to
            // the compiler twice).
            var generatedTus = new List<string>();
            if (split != null)
                generatedTus.AddRange(split.TranslationUnitFileNames.Select(n => Path.Combine(objGenDir, n)));
            foreach (var name in netTus)
            {
                var path = Path.Combine(objGenDir, name);
                if (!generatedTus.Contains(path, StringComparer.OrdinalIgnoreCase))
                    generatedTus.Add(path);
            }

            // ---- 6. Toolchain (hard requirement for ALL native projects, D6) ----
            // Deliberately after the obj/gen write: the headers must exist even when this
            // gate fires (Task 8's test pins that ordering, Task 9 depends on it).
            //
            // A project may pin one specific toolchain via <CppToolchain> ("llvm" | "gcc" |
            // "msvc"); then ONLY that toolchain satisfies the build — a machine that has
            // some other compiler installed gets BL6015 naming both sides, never a silent
            // substitute. No pin = the machine probe (pure C++ only — see below). The pin drives
            // IntelliSense emission through the SAME resolution (so the compile database
            // matches what a build would use), but IntelliSense keeps tolerating a null
            // result the same way it tolerates BL6005's — clang++-identity fallback below.
            // A BasicLang native project is ALWAYS "msvc" for a BUILD (ProjectFile
            // .EffectiveCppToolchain, owner directive) — so it takes the by-id path below and the
            // machine probe never runs for it. Only a pure C++ project can still be unpinned and
            // reach resolveToolchain().
            //
            // IntelliSense is deliberately EXEMPT (IntelliSenseEmissionService's D2): resolving the
            // policy here would send every emission through TryFindById("msvc") -> vswhere, a
            // process spawn on the project-open hot path that D2 exists to avoid. So the
            // IntelliSense path keeps today's behavior exactly — a pure C++ project still honors
            // its pin, and a BasicLang project resolves to the caller-supplied toolchain (null =
            // the clang++ default identity). The divergence is the bounded, self-correcting one
            // D2 already accepts: the session's first build rewrites the database with MSVC's own
            // identity, and that build is now guaranteed to BE MSVC.
            var requestedId = forIntelliSense
                ? (project.IsCppProject ? project.CppToolchain : null)
                : project.EffectiveCppToolchain;
            var toolchain = string.IsNullOrEmpty(requestedId)
                ? resolveToolchain()
                : (resolveById ?? CppToolchain.TryFindById)(requestedId);
            outcome.Toolchain = toolchain;
            if (toolchain == null && !forIntelliSense)
            {
                if (!string.IsNullOrEmpty(requestedId))
                {
                    // Two different causes share this code, and the remedy differs: a pure C++
                    // project asked for this toolchain in its project file (editable), while a
                    // BasicLang project got MSVC from policy — telling THAT user to "change
                    // <CppToolchain>" would send them after an element that has no effect.
                    var detected = (probeAvailability ?? CppToolchain.ProbeAvailability)().DetectedList;
                    Fail(result, "BL6015",
                        project.IsCppProject
                            ? $"C++ toolchain '{requestedId}' requested by the project is not installed. "
                              + $"Detected: {detected}. "
                              + $"Install {requestedId} or change <CppToolchain> in the project file."
                            : "BasicLang native projects always compile with MSVC, which is not installed. "
                              + $"Detected: {detected}. "
                              + "Install Visual Studio 2022 or Build Tools with the "
                              + "\"Desktop development with C++\" workload.",
                        project.FilePath);
                    return outcome;
                }
                Fail(result, "BL6005",
                    "No C++ toolchain found. Probed: clang++ (PATH), g++ (PATH), MSVC (vswhere). "
                    + "Install LLVM/clang (https://releases.llvm.org), MinGW-w64, or Visual Studio Build Tools.",
                    project.FilePath);
                return outcome;
            }

            // The compiler IDENTITY, defaulted before anything dereferences it — the request's
            // OutputPath extension already needs Kind, so a null toolchain would be an NRE
            // here, not a missing flag. A null toolchain only reaches this line on the
            // IntelliSense path (Build hard-fails above); clang++ is the spec's blessed
            // toolchain, so that is the default. When a toolchain IS installed we prefer its
            // own identity.
            //
            // Kind and driver ALWAYS come from the same source. clangd picks its parsing mode
            // from arguments[0], so a "cl" driver carrying GNU flags — or a "clang++" driver
            // carrying /std: — parses silently wrong. Pairing them here is what makes that
            // unrepresentable, including on an MSVC machine, where a real build legitimately
            // emits cl + /std:c++20 and clangd reads it in cl-driver mode.
            var kind = toolchain?.Kind ?? CppToolchainKind.ClangLike;
            var driver = toolchain?.DriverName ?? "clang++";

            if (!forIntelliSense)
                result.Messages.Add($"Compiling C++ with {toolchain.DisplayName}...");

            // ---- 7. Request ----
            var request = new CppCompileRequest
            {
                OutputPath = Path.Combine(outputDir, outputName + (isExe ? ".exe"
                    : kind == CppToolchainKind.Msvc ? ".lib" : ".a")),
                LinkExecutable = isExe,
                CppStandard = project.CppStandard,
                WorkingDirectory = outputDir,
                DebugSymbols = true,
                // The answer the IR pipeline got in the transpile stage: -O2 and the aggressive
                // passes travel together.
                Optimize = project.OptimizationsEnabledFor(configuration),
                // A C++ project's own files may be in any code page, so only a BasicLang project says this.
                Utf8Sources = !project.IsCppProject,
            };
            if (project.Configurations.TryGetValue(configuration, out var config))
                request.DebugSymbols = config.DebugSymbols;
            // User C++ TUs plus the generated per-module .g.cpp files (both absolute).
            // The .g suffix keeps generated basenames from colliding with user files.
            request.SourceFiles.AddRange(userTus);
            request.SourceFiles.AddRange(generatedTus);

            // projectDir first (so user quote-includes and #CppInclude "helper.h" resolve),
            // then obj/gen (so user C++ can #include the generated shim headers), then items.
            // Gated on the MERGED artifact set, not on .bas sources: a pure-C++ project's
            // #include "blnet_proxies.g.hpp" needs this line as much as a BasicLang project's
            // #include "Logic.g.h" does. Equivalent to the old condition whenever the surface is
            // empty, for the reason spelled out at the merged write above.
            request.IncludeDirs.Add(projectDir);
            if (hasGeneratedArtifacts)
                request.IncludeDirs.Add(objGenDir);
            foreach (var inc in project.IncludeDirs)
                request.IncludeDirs.Add(Path.IsPathRooted(inc) ? inc : Path.Combine(projectDir, inc));
            request.Defines.AddRange(project.Defines);

            // ---- Native libs (engine lib resolves via EngineDeployment) ----
            // Skipped wholesale for IntelliSense: libraries are LINK inputs and never reach
            // CppToolchain.FlagsFor, so they contribute nothing to compile_commands.json.
            // Running the block would only import its BL6009 failure — which sits BEFORE the
            // compile-database write — and deny a game project with an unresolved engine .lib
            // any IntelliSense at all, for zero benefit.
            string engineLib = null;
            foreach (var lib in forIntelliSense ? Enumerable.Empty<string>() : project.NativeLibs)
            {
                var local = Path.IsPathRooted(lib) ? lib : Path.Combine(projectDir, lib);
                if (File.Exists(local))
                {
                    request.Libraries.Add(local);
                    // A vendored engine import lib must still deploy its native
                    // DLLs next to the exe (LocateNativeDlls looks in the lib's
                    // dir first, then the compiler's base dir) — otherwise the
                    // built game dies at startup with a missing-DLL error and
                    // no build-time hint.
                    if (string.Equals(Path.GetFileName(lib), EngineDeployment.EngineImportLibName,
                            StringComparison.OrdinalIgnoreCase))
                        engineLib = local;
                    continue;
                }

                if (string.Equals(Path.GetFileName(lib), EngineDeployment.EngineImportLibName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    engineLib = EngineDeployment.LocateImportLib();
                    if (engineLib != null)
                    {
                        request.Libraries.Add(engineLib);
                        result.Messages.Add($"Engine import library: {engineLib}");
                        continue;
                    }
                }
                Fail(result, "BL6009", $"Native library not found: {lib}", project.FilePath);
                return outcome;
            }

            // ---- Engine framework auto-link ----
            // A mixed/BasicLang game that calls Framework_* engine functions but declares
            // no explicit <NativeLib> still needs the engine import library linked (and its
            // DLLs deployed). Only kicks in when codegen actually emitted framework calls.
            // Skipped for IntelliSense for the same reason as the block above (and its
            // BL6009 is precisely this repo's known env .lib gap, on the flagship project
            // type).
            if (!forIntelliSense && split != null && split.UsesFramework && engineLib == null)
            {
                engineLib = EngineDeployment.LocateImportLib();
                if (engineLib != null)
                {
                    request.Libraries.Add(engineLib);
                    result.Messages.Add($"Engine import library: {engineLib}");
                }
                else
                {
                    Fail(result, "BL6009",
                        $"Engine framework used but {EngineDeployment.EngineImportLibName} not found: "
                        + "the project calls Framework_* engine functions but the engine import library "
                        + "could not be located. Build the native engine (x64) or add a <NativeLib> reference.",
                        project.FilePath);
                    return outcome;
                }
            }
            outcome.EngineLib = engineLib;
            outcome.Request = request;

            // ---- compile_commands.json ----
            // Advisory for a BUILD (a compile that succeeds is a success even if the editor
            // hint could not be written), but it IS the deliverable for IntelliSense — so
            // there, a write failure is a real failure rather than a warning nobody reads.
            try
            {
                var ccPath = CompileCommandsWriter.Write(projectDir, kind, driver, request);
                result.Messages.Add($"Compilation database: {ccPath}");
            }
            catch (Exception ex)
            {
                if (forIntelliSense)
                {
                    Fail(result, "BL6006", "Failed to write compilation database: " + ex.Message,
                        project.FilePath);
                    return outcome;
                }
                result.Messages.Add($"warning: could not write compilation database: {ex.Message}");
            }

            // ---- 8. Generate + publish the .NET shim (spec §10.1 phase 5) ----
            // BUILD PATH ONLY. §10.1's table makes "phases 1-4 give full C++ IntelliSense at zero
            // publish cost" a promise, not an optimization: the proxy header is pure C++
            // declarations and needs no shim to exist, so clangd resolves proxies on a project that
            // has never been published, and F5 is the only thing that ever waits.
            //
            // INERT for an empty surface — every project that existed before P2a-2 — because there
            // is no shim to generate (NetShimGenerator's own rule) and nothing to cache.
            //
            // POSITION: last in EmitCore, AFTER the toolchain gate and the compile-database write,
            // and still before phase 6 in Build. Three reasons, all deliberate:
            //   * §10.2's cache key carries the toolchain identity, which does not exist until the
            //     gate above has run;
            //   * a machine with no C++ compiler fails BL6005 in milliseconds instead of after a
            //     ~27 s publish it could never have linked;
            //   * a phase-5 failure leaves obj/gen AND compile_commands.json fully refreshed, so
            //     the editor stays consistent with the sources on disk while the user fixes it.
            // The reason is recorded BEFORE the block runs, so every path out of the gate names
            // itself — see NetShimPhaseOutcome for why "it skipped" is not a sufficient answer.
            outcome.PhaseFive =
                !publishShim ? NetShimPhaseOutcome.DisabledForTest
                : forIntelliSense ? NetShimPhaseOutcome.SkippedForIntelliSense
                : !surface.IsNonEmpty ? NetShimPhaseOutcome.SkippedEmptySurface
                : NetShimPhaseOutcome.NotReached;   // overwritten by the block below

            if (publishShim && !forIntelliSense && surface.IsNonEmpty)
            {
                Checkpoint(cancellationToken, CppBuildPhase.GenerateAndPublishShim);
                if (!GenerateAndPublishShim(project, projectDir, objGenDir, configuration,
                        safeProject, surface, netReferences, netResolverFactory,
                        compilation, declaredProvenance, toolchain, outcome, result))
                {
                    // Named rather than left at NotReached, whose contract is "returned BEFORE
                    // the gate" — it reached the gate and failed inside it.
                    outcome.PhaseFive = NetShimPhaseOutcome.Failed;
                    return outcome;   // Completed stays false — the failure is already recorded.
                }
                // §10.3, the far side of the long operation. `dotnet publish` is a child process
                // this builder cannot interrupt (it has its own 10-minute guard), so a cancel
                // arriving mid-publish takes effect HERE, the moment it returns — which still
                // saves the C++ compile and link. Build's own phase-6 checkpoint would catch it a
                // few statements later; taking it inside the phase-5 block is what makes "the token
                // is honored around the publish" true rather than approximately true.
                Checkpoint(cancellationToken, CppBuildPhase.CompileAndLink);
            }

            outcome.Completed = true;
            return outcome;
        }

        /// <summary>
        /// Applies a toolchain compile outcome to the result: parses diagnostics
        /// and — load-bearing — falls back to BL6006 with the raw output when a
        /// FAILED compile parses zero errors (gcc/ld/lld grammars the parser
        /// doesn't know must never fail silently). Internal for direct testing.
        /// </summary>
        internal static void ApplyCompileOutcome(CppProjectBuildResult result, bool ok,
            string output, string workingDirectory, string projectFilePath)
        {
            result.RawToolchainOutput = output;
            result.Diagnostics.AddRange(CppDiagnosticsParser.Parse(output, workingDirectory));

            if (!ok)
            {
                if (!result.Diagnostics.Any(d => !d.IsWarning))
                {
                    Fail(result, "BL6006", "C++ compilation failed: " + output, projectFilePath);
                }
                result.Success = false;
                return;
            }
            result.Success = true;
        }

        /// <summary>
        /// Lazily created, process-wide. See <see cref="RestorePackagesForClosure"/> for why it is
        /// shared and why it must not be created eagerly.
        /// </summary>
        private static readonly Lazy<PackageManager> SharedPackageManager = new(() => new PackageManager());

        /// <summary>
        /// Produces the <c>&lt;PackageReference&gt;</c> half of the .NET reference closure, so
        /// <see cref="NetReferenceResolver.Resolve"/> can stay a pure synchronous function.
        ///
        /// <para><b>A project with no packages does nothing at all</b> — no PackageManager is
        /// constructed, no <c>obj/</c> is created, no console line is written, no network call is
        /// made. That guard is load-bearing: <see cref="PackageManager.RestoreAsync"/> writes
        /// <c>obj/project.assets.json</c> and prints progress unconditionally, so calling it
        /// blindly would change what every existing native project does on disk and on stdout.</para>
        ///
        /// <para><b>Build path.</b> Blocks on the async restore. Safe because no caller runs on a
        /// UI thread: the IDE wraps <see cref="Build"/> in <c>Task.Run</c>
        /// (BuildService.BuildInternalAsync) and the CLI is a console app with no
        /// SynchronizationContext, so there is no continuation to deadlock against.</para>
        ///
        /// <para><b>IntelliSense path.</b> Cache-only, and never blocks: it reads assemblies out
        /// of the already-restored package folder and makes no network call. Opening a project
        /// must not hang on nuget.org, and a package that has never been restored simply
        /// contributes nothing and reports nothing — the next build restores it and reports for
        /// real. A floating version ("*", a range) cannot be pinned without the network, so it is
        /// skipped here rather than guessed at.</para>
        ///
        /// <para><b>KNOWN GAP, still open after Task 13.</b> The blocking restore has no timeout
        /// beyond <c>HttpClient</c>'s default 100 s per request, cannot be interrupted, and its
        /// progress goes to <c>Console</c>, which the GUI Shell discards — so an IDE build of a
        /// package-declaring native project can sit silent for minutes. All three are pre-existing
        /// <see cref="PackageManager"/> properties, but THIS change is what put them on the native
        /// build path. Task 13 threaded spec §10.3's <c>CancellationToken</c> through
        /// <see cref="Build"/>, and it is honored at every <see cref="CppBuildPhase"/> boundary —
        /// but NOT inside this call, because <c>PackageManager.RestoreAsync</c> accepts no token.
        /// Cancelling mid-restore therefore takes effect only when the restore returns. Fixing it
        /// means widening <c>PackageManager</c>'s signature, which the C# backend shares.</para>
        ///
        /// <para><c>internal</c> rather than private so tests can pin all four behaviors directly
        /// — the same seam-for-testability precedent as <see cref="ApplyCompileOutcome"/>.</para>
        /// </summary>
        internal static (IReadOnlyList<string> Assemblies, IReadOnlyList<string> Errors)
            RestorePackagesForClosure(ProjectFile project, string configuration, bool forIntelliSense)
        {
            if (project.PackageReferences.Count == 0)
                return (Array.Empty<string>(), Array.Empty<string>());

            // One PackageManager per process, created on first USE (so a project that declares no
            // packages never triggers its ctor, which allocates a never-disposed HttpClient and
            // does Directory.CreateDirectory(~/.basiclang/packages)). Sharing it also stops a
            // long-lived IDE from leaking a fresh HttpClient + handler on every debounced
            // IntelliSense emission. GetPackageAssemblies is a pure path walk but is an INSTANCE
            // method reading _globalPackagesFolder, so it cannot be reached without one — and
            // PackageManager is shared with the C# backend, so its shape is not ours to change.
            var manager = SharedPackageManager.Value;

            if (!forIntelliSense)
            {
                var restore = manager.RestoreAsync(project, configuration).GetAwaiter().GetResult();
                return (restore.ResolvedAssemblies, restore.Errors);
            }

            var cached = new List<string>();
            foreach (var package in project.PackageReferences)
            {
                var version = package.Version;
                if (string.IsNullOrEmpty(version) || version == "*"
                    || version.StartsWith("[") || version.StartsWith("("))
                    continue;
                cached.AddRange(manager.GetPackageAssemblies(package.Name, version, project.TargetFramework));
            }
            return (cached, Array.Empty<string>());
        }

        /// <summary>
        /// Spec §10.3's cancellation point, taken BEFORE <paramref name="nextPhase"/> starts.
        ///
        /// <para>Throws rather than returning a failed <see cref="CppProjectBuildResult"/> on
        /// purpose: a cancel is not a build error, and a caller that cannot tell them apart shows
        /// the user a red error list for their own Ctrl-C. The message names the phase so a caller
        /// (or a test) can tell WHERE a build stopped, which is the only observable difference
        /// between "cancelled before it did anything" and "cancelled after obj/gen was written".</para>
        ///
        /// <para>Costs nothing when nobody cancels: <see cref="CancellationToken.None"/>'s
        /// <c>IsCancellationRequested</c> is a constant false, so the uncancelled path is one
        /// predictable branch per phase.</para>
        /// </summary>
        private static void Checkpoint(CancellationToken cancellationToken, CppBuildPhase nextPhase)
        {
            if (!cancellationToken.IsCancellationRequested) return;
            throw new OperationCanceledException(
                $"The native build was cancelled before phase {(int)nextPhase} ({nextPhase}).",
                cancellationToken);
        }

        /// <summary>
        /// Spec §10.1's phase 5, whole: cache probe → generate <c>obj/gen/shim</c> → AOT publish →
        /// map ILC's output onto BL6020 (§11.3/§15.10) → commit the cache entry → hand the DLL to
        /// <see cref="Build"/>'s phase 7 through <see cref="CppEmitOutcome.ShimDllPath"/>.
        ///
        /// <para>Returns false when the build must stop; the diagnostic is already on
        /// <paramref name="result"/>. A phase-5 WARNING (§15.10's trim-analysis and aggregate rows)
        /// returns true — the program still builds and runs, which is exactly what §15.10 decided.</para>
        ///
        /// <para><b>The cache is allowed to be absent, never allowed to be wrong.</b>
        /// <c>NetShimCache.KeyFor</c> answers null for any input it cannot identify with certainty
        /// (an unreadable reference, no <c>dotnet</c> on PATH), <c>TryGetHit</c> answers null for
        /// any manifest it cannot fully vouch for, and <c>Commit</c> refuses a null key. All three
        /// degrade to "publish unconditionally", so nothing here needs to special-case them.</para>
        /// </summary>
        private static bool GenerateAndPublishShim(
            ProjectFile project, string projectDir, string objGenDir, string configuration,
            string safeProject, NetSurface surface, NetReferenceClosure netReferences,
            Func<NetTypeResolver> netResolverFactory, CompilationResult compilation,
            IReadOnlyList<KeyValuePair<string, NetWrapperOrigin>> declaredProvenance,
            CppToolchain toolchain, CppEmitOutcome outcome, CppProjectBuildResult result)
        {
            // The csproj's <Reference><HintPath> set AND §10.2's key component 1. The same list on
            // purpose: the key must identify what the shim actually compiles against. The FRAMEWORK
            // closure is deliberately NOT in either — the shim compiles against its own net8.0
            // reference assemblies, which the SDK identity already keys, and hashing ~170 framework
            // MVIDs per build would be a measurable cost for no discrimination.
            var referencePaths = netReferences?.AssemblyPaths ?? (IReadOnlyList<string>)Array.Empty<string>();

            var environment = new NetShimCacheEnvironment(
                configuration,
                NetShimGenerator.TargetFramework,
                NetShimPublisher.DefaultRuntimeIdentifier,
                toolchain?.DisplayName ?? string.Empty,
                NetShimCache.ProbeSdkIdentity(projectDir) ?? string.Empty);

            // Derived BEFORE the cache probe, not with the generate step, because it POISONS
            // the key: this set decides shim content, sits outside §10.2's key, and degrades
            // silently (see ValueTypeReceiverNames). An incomplete answer must neither trust a
            // stored entry nor commit a new one — "absent, never wrong".
            var (valueTypeReceivers, receiversComplete) =
                ValueTypeReceiverNames(surface, netResolverFactory);

            var key = receiversComplete
                ? NetShimCache.KeyFor(surface, referencePaths, environment)
                : null;
            var hit = NetShimCache.TryGetHit(projectDir, configuration, key);
            if (hit != null)
            {
                // §10.2: "Hit → skip entirely. The ordinary edit-run loop pays nothing." The
                // generate step is skipped too, not only the publish — obj/gen/shim's contents are
                // an input to a publish that is not going to run, and rewriting them would make the
                // hit cost file IO for nothing.
                outcome.ShimDllPath = hit.DllPath;
                outcome.PhaseFive = NetShimPhaseOutcome.CacheHit;
                result.Messages.Add($".NET shim: up to date ({Path.GetFileName(hit.DllPath)})");
                return true;
            }

            var shimDir = Path.Combine(objGenDir, "shim");
            var csprojPath = Path.Combine(
                shimDir, NetShimGenerator.ProjectFileName(NetShimGenerator.ShimAssemblyName(safeProject)));
            try
            {
                NetShimGenerator.WriteTo(
                    shimDir, surface, safeProject, referencePaths, valueTypeReceivers);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                                                        || ex is ArgumentException
                                                        || ex is NotSupportedException)
            {
                Fail(result, "BL6006", "Failed to write the generated .NET shim to obj/gen/shim: "
                    + ex.Message, project.FilePath);
                return false;
            }

            result.Messages.Add("Publishing .NET shim (Native AOT)...");
            NetShimPublishResult publish;
            try
            {
                publish = NetShimPublisher.Publish(
                    csprojPath, NetShimCache.PublishDirectory(projectDir, configuration),
                    workingDirectory: shimDir);
            }
            catch (Exception ex) when (ex is TimeoutException || ex is FileNotFoundException
                                                             || ex is IOException
                                                             || ex is UnauthorizedAccessException
                                                             || ex is ArgumentException
                                                             || ex is NotSupportedException)
            {
                // WIDER than Publish's docstring used to advertise, deliberately. It named only
                // the timeout and the missing csproj, but Publish does path and directory work
                // BEFORE it spawns anything — Path.GetFullPath (ArgumentException,
                // NotSupportedException, PathTooLongException) and Directory.CreateDirectory
                // (UnauthorizedAccessException, IOException, DirectoryNotFoundException). A
                // read-only obj/, a path over MAX_PATH or a permission-denied cache directory
                // would otherwise escape as an unhandled exception out of the compiler — the exact
                // shape Publish catches proc.Start() failures to avoid. None of them is a
                // diagnosable AOT finding, so none is a BL6020. Publish's docstring now matches.
                Fail(result, "BL6006", ".NET shim publish failed: " + ex.Message, project.FilePath);
                return false;
            }

            // §11.3 + §15.10. Run on SUCCESS too: a publish that succeeded can still carry
            // IL2xxx warnings, and §15.10 keeps those non-fatal precisely so the user sees the
            // ceiling coming instead of hitting it.
            var errors = MergeAotDiagnostics(publish.Output, surface, compilation, declaredProvenance,
                referencePaths, project.FilePath, result);

            if (!publish.Success)
            {
                // A BL6020 ERROR already failed the build and already says WHY, in §11.3's terms.
                // Only add the raw-output fallback when nothing did — the same "a failed compile
                // that parses zero errors must never fail silently" rule ApplyCompileOutcome has.
                if (errors == 0)
                {
                    // ExitCode -1 is Publish's OWN sentinel for "dotnet could not be started" —
                    // it never comes from the SDK. Branching on it matters because that is the
                    // likeliest first-run failure on a fresh machine (§10.5 makes the SDK on PATH
                    // a stated requirement), and the generic message below would tell such a user
                    // to go hunting through generated C# for a member that spells wrong.
                    Fail(result, "BL6006",
                        publish.ExitCode == -1
                            ? "The .NET SDK is required to build a native project that uses .NET, "
                              + "and `dotnet` could not be started. Install the .NET SDK and make "
                              + "sure it is on PATH (spec §10.5), then build again. Details: "
                              + publish.Output
                            : $".NET shim publish failed (exit {publish.ExitCode}). This is a "
                              + "compile of GENERATED code, so the fault is usually a member the "
                              + "surface admitted but the shim cannot spell:\n" + publish.Output,
                        project.FilePath);
                }
                return false;
            }
            if (errors > 0)
                return false;

            // The cache write is best-effort by design (Commit refuses a null key), but a silent
            // refusal costs the user ~25 s on EVERY build forever — the 23.8 s -> 10.0 s hit is
            // the whole point of §10.2 — so say so. A null key is the ordinary cause: no `dotnet`
            // on PATH for ProbeSdkIdentity, or a reference whose MVID could not be read.
            if (!NetShimCache.Commit(projectDir, configuration, key, publish.DllPath))
            {
                result.Messages.Add(
                    "warning: the .NET shim cache entry could not be written, so every build will "
                    + "re-publish the shim (~25 s). Usually the .NET SDK is not on PATH, one of "
                    + "the project's <Reference> assemblies could not be read, or a .NET type the "
                    + "surface uses as a receiver could not be resolved.");
            }

            outcome.ShimDllPath = publish.DllPath;
            outcome.PhaseFive = NetShimPhaseOutcome.Published;
            result.Messages.Add($".NET shim: {publish.DllPath}");
            return true;
        }

        /// <summary>
        /// The surface's VALUE-type receivers (spec §8.5) — the declaring types of non-static,
        /// non-constructor members that are structs or enums, which the shim must reach through
        /// <c>Unsafe.Unbox&lt;T&gt;</c> rather than an unboxing cast — together with whether the
        /// answer is COMPLETE.
        ///
        /// <para>Answered from the resolver rather than guessed from a name: a
        /// <see cref="NetMemberDescriptor"/> carries no value-type flag, and getting this wrong is
        /// not cosmetic — an unboxing cast on a value-type receiver mutates the temporary the
        /// unboxing produced (§8.5's infinite-<c>MoveNext</c> failure), and a property SET through
        /// one is a hard CS0445 that makes the whole shim fail to compile.</para>
        ///
        /// <para><b>Why <c>Complete</c> exists (P2a-2 Task-8 Step 0, 7b-I7).</b> This set
        /// determines shim CONTENT but is not part of §10.2's cache key, and it degrades
        /// SILENTLY: <c>TypeSymbol(name)</c> answers null for a name the resolver cannot
        /// resolve, which reads as "reference type". Reference-closure failures are protected by
        /// accident (an unreadable assembly also fails <c>TryReadMvid</c>, so the key is null
        /// anyway) — but FRAMEWORK paths are deliberately excluded from the key, so a framework
        /// STRUCT receiver that fails to resolve once would yield a wrong-but-COMPILING shim
        /// that is then <c>Commit</c>ed and hit forever. That violates the stated invariant that
        /// the cache may be ABSENT but never WRONG, so an incomplete answer poisons the key.</para>
        ///
        /// <para>Costs nothing new: any surface non-empty enough to reach phase 5 already forced
        /// the resolver, in the analyzer's probe or in the collector's <c>&lt;NetProxy&gt;</c>
        /// expansion, and <c>NetTypeResolver</c> caches every lookup.</para>
        ///
        /// <para><c>internal</c> rather than private so the derivation can be pinned without a
        /// publish — the same seam-for-testability precedent as
        /// <see cref="MergeAotDiagnostics"/>. Its failure modes (CS0445; §8.5's
        /// mutate-the-temporary infinite <c>MoveNext</c>) are the most expensive in this
        /// pipeline, and it is a BY-NAME lookup, which makes nested generic spellings such as
        /// <c>List&lt;T&gt;.Enumerator</c> the highest-risk input.</para>
        /// </summary>
        internal static (IReadOnlyCollection<string> Names, bool Complete) ValueTypeReceiverNames(
            NetSurface surface, Func<NetTypeResolver> netResolverFactory)
        {
            var receivers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in surface.Members)
            {
                if (member.IsStatic || member.Kind == NetMemberCategory.Constructor) continue;
                if (!string.IsNullOrEmpty(member.DeclaringTypeFullName))
                    receivers.Add(member.DeclaringTypeFullName);
            }
            if (receivers.Count == 0)
                return (Array.Empty<string>(), true);   // nothing to be wrong about

            var resolver = netResolverFactory?.Invoke();
            if (resolver == null)
                return (Array.Empty<string>(), false);

            var valueTypes = new List<string>();
            var complete = true;
            foreach (var name in receivers)
            {
                var symbol = resolver.TypeSymbol(name);
                if (symbol == null)
                {
                    // Not "assume reference type and move on": that is the silent degradation.
                    complete = false;
                    continue;
                }
                if (symbol.IsValueType)
                    valueTypes.Add(name);
            }
            return (valueTypes, complete);
        }

        /// <summary>
        /// Maps ILC's trim/AOT output onto BL6020 and merges it into
        /// <paramref name="result"/> at §15.10's severity, returning how many ERRORS were recorded.
        ///
        /// <para>The location is carried STRUCTURALLY (<c>FilePath</c>/<c>Line</c>/<c>Column</c>)
        /// so the IDE's error list can navigate to the <c>.bas</c> line, which is the whole point
        /// of §11.3's provenance map — hence <c>Format(includeLocation: false)</c>: the renderers
        /// print the position themselves and it must not appear twice.</para>
        ///
        /// <para>A diagnostic with no location at all (tier 3, and tier 2 when ILC names no source)
        /// is attributed to the <c>.blproj</c>, matching what every other project-level finding in
        /// this file does.</para>
        ///
        /// <para><c>internal</c> rather than private so §15.10's severity split can be pinned
        /// against REAL captured ILC text without paying for a publish — the same
        /// seam-for-testability precedent as <see cref="ApplyCompileOutcome"/>.</para>
        /// </summary>
        internal static int MergeAotDiagnostics(
            string ilcOutput, NetSurface surface, CompilationResult compilation,
            IReadOnlyList<KeyValuePair<string, NetWrapperOrigin>> declaredProvenance,
            IReadOnlyList<string> referencePaths, string projectFilePath,
            CppProjectBuildResult result)
        {
            // ORDER IS THE PREFERENCE, and it reads backwards: NetProvenanceMap is LAST-WRITE-WINS
            // (its own remarks), so the source whose location we would rather show goes LAST.
            // §7.2 declarations first, §7.1 call sites second — a member reachable BOTH ways (a
            // <NetProxy Include="X"/> plus a .bas call into X, which mangle identically because
            // both descriptors come from NetTypeResolver.Describe) is far more useful reported at
            // the .bas line the user wrote than at the .blproj item that also happened to pull it
            // in, and the .blproj origin carries no line at all. Getting this backwards silently
            // downgrades §11.3's tier 1 to a file-only attribution — pinned by
            // NetShimPhaseTests.AMemberReachedBothWays_PrefersTheBasCallSiteOverTheNetProxyItem.
            var origins = new List<KeyValuePair<string, NetWrapperOrigin>>();
            if (declaredProvenance != null)
                origins.AddRange(declaredProvenance);
            if (compilation != null)
                origins.AddRange(compilation.NetCallSiteOrigins);

            var provenance = NetShimGenerator.Provenance(surface, origins);
            var referenceNames = referencePaths
                .Select(Path.GetFileNameWithoutExtension)
                .Where(n => !string.IsNullOrEmpty(n))
                .ToList();

            var errors = 0;
            foreach (var diagnostic in AotDiagnosticMapper.Map(ilcOutput, provenance, referenceNames))
            {
                var isWarning = diagnostic.IsWarning;
                result.Diagnostics.Add(new CppDiagnostic
                {
                    FilePath = diagnostic.File ?? projectFilePath,
                    Line = diagnostic.File == null ? 0 : diagnostic.Line,
                    Column = diagnostic.File == null ? 0 : diagnostic.Column,
                    IsWarning = isWarning,
                    Code = AotDiagnosticMapper.DiagnosticCode,
                    Message = diagnostic.Format(includeLocation: false),
                });
                if (isWarning) continue;

                // Not routed through Fail(): Fail() would ALSO append its own CppDiagnostic, and
                // the one above is the formatted, located copy. Only the Success flag is wanted.
                result.Success = false;
                errors++;
            }
            return errors;
        }

        private static void Fail(CppProjectBuildResult result, string code, string message, string filePath)
        {
            result.Success = false;
            result.Diagnostics.Add(new CppDiagnostic
            { FilePath = filePath, Line = 0, Column = 0, IsWarning = false, Code = code, Message = message });
        }

        /// <summary>
        /// The ONE .NET-diagnostic merge shape <c>EmitCore</c> uses for every producer
        /// (reference resolution, the analyzer's §6.5 findings, the surface collector — and any
        /// later phase). Extracted in P2a-2 Task 4 from three hand-copied blocks.
        ///
        /// <para>Two halves, both order-sensitive:</para>
        /// <list type="number">
        /// <item><description><b>Closure merge</b> (skipped when <paramref name="alreadyOnClosure"/>
        /// — the reference-resolution diagnostics are born on the closure): the new diagnostics are
        /// appended to <c>netReferences.Diagnostics</c> and <c>outcome.NetReferences</c> is
        /// refreshed. This runs on BOTH paths — IntelliSenseEmitterTests pins
        /// <c>outcome.NetReferences.Diagnostics</c> as the complete record, and a second channel
        /// would break it.</description></item>
        /// <item><description><b>Build-result mapping</b> (build path only — IntelliSense outputs
        /// stay byte-for-byte as they were): warnings become hand-constructed
        /// <c>CppDiagnostic { IsWarning = true }</c> — NEVER routed through <see cref="Fail"/>,
        /// which forces <c>Success = false</c>; do NOT "unify" the two arms — and errors go through
        /// <see cref="Fail"/>, ALL of them before the caller stops (one diagnostic per broken item
        /// is far more useful than the first alone).</description></item>
        /// </list>
        /// </summary>
        /// <returns>How many non-warning diagnostics were mapped; the caller decides whether a
        /// positive count aborts its phase.</returns>
        private static int MergeNetDiagnostics(
            IReadOnlyList<NetReferenceDiagnostic> newDiagnostics,
            ref NetReferenceClosure netReferences,
            CppEmitOutcome outcome,
            CppProjectBuildResult result,
            string projectFilePath,
            bool forIntelliSense,
            bool alreadyOnClosure = false)
        {
            if (newDiagnostics == null || newDiagnostics.Count == 0)
                return 0;

            if (!alreadyOnClosure)
            {
                netReferences = new NetReferenceClosure(
                    netReferences.AssemblyPaths,
                    netReferences.FrameworkPaths,
                    netReferences.Diagnostics.Concat(newDiagnostics).ToList());
                outcome.NetReferences = netReferences;
            }

            if (forIntelliSense)
                return 0;

            var errors = 0;
            foreach (var diag in newDiagnostics)
            {
                if (diag.IsWarning)
                {
                    result.Diagnostics.Add(new CppDiagnostic
                    {
                        FilePath = projectFilePath,
                        Line = 0,
                        Column = 0,
                        IsWarning = true,
                        Code = diag.Code,
                        Message = diag.Message
                    });
                    continue;
                }
                Fail(result, diag.Code, diag.Message, projectFilePath);
                errors++;
            }
            return errors;
        }

        /// <summary>
        /// Maps a transpile's errors AND non-fatal warnings into build diagnostics
        /// (called on success too — a successful compilation can carry Warning-severity
        /// entries) with the best file
        /// attribution available (loosely modeled on BuildService.MapCompilerDiagnostics,
        /// a different assembly's consumer): per-unit errors carry the unit's file path;
        /// the SemanticError type has no path of its own. Each DISTINCT source error
        /// yields exactly one diagnostic — never a second copy pinned to the .blproj.
        ///
        /// The subtlety: FinalizeResult -> WithInlineLocation REPLACES every located
        /// (Line &gt; 0) AllErrors entry with a fresh, message-prefixed copy ("Error at
        /// line L, column C: &lt;original&gt;") while leaving unit.Errors holding the
        /// ORIGINAL object. So the rewritten AllErrors copy is no longer reference-equal
        /// to the already-attributed per-unit error; a reference-only dedup would leak it
        /// through as a spurious .blproj orphan with a double-prefixed message. Orphan
        /// detection therefore also matches by VALUE (same line+column, and the AllErrors
        /// message ends with the attributed per-unit message).
        /// </summary>
        private static void MapTranspileDiagnostics(CppProjectBuildResult result,
            BasicCompiler compiler, CompilationResult compilation, string projectFilePath)
        {
            // Registry.Modules holds units even when compilation aborted before
            // CompilationResult.Units was populated (e.g. parse errors).
            var units = compiler.Registry.Modules.ToList();

            // Per-unit errors carry the unit's file path — the clean, non-prefixed
            // message straight off unit.Errors. Reference-dedup so a single error object
            // shared across units is attributed once.
            var attributed = new HashSet<SemanticError>(ReferenceEqualityComparer.Instance);
            var attributedList = new List<SemanticError>();
            foreach (var unit in units)
                foreach (var error in unit.Errors)
                    if (attributed.Add(error))
                    {
                        AddTranspileDiagnostic(result, error, unit.FilePath);
                        attributedList.Add(error);
                    }

            // A genuine orphan is an AllErrors entry that reached no unit (parse /
            // infrastructure errors) — neither reference-attributed NOR a value-duplicate
            // of an attributed per-unit error (WithInlineLocation copy).
            var orphans = compilation.AllErrors
                .Where(e => !attributed.Contains(e) && !IsDuplicateOfAttributed(e, attributedList))
                .ToList();

            string fallbackPath = null;
            var unattributedFailedUnits = units
                .Where(u => u.Status == CompilationStatus.Error && u.Errors.Count == 0)
                .ToList();
            if (unattributedFailedUnits.Count == 1)
                fallbackPath = unattributedFailedUnits[0].FilePath;

            foreach (var error in orphans)
                AddTranspileDiagnostic(result, error, fallbackPath ?? projectFilePath);
        }

        // True when <paramref name="candidate"/> (an AllErrors entry) is the
        // WithInlineLocation rewrite of an already-attributed per-unit error: same
        // location, and the candidate's message is the per-unit message with only a
        // "<Severity> at line L, column C: " prefix prepended (so it ends with it).
        private static bool IsDuplicateOfAttributed(SemanticError candidate, List<SemanticError> attributed)
        {
            var cm = candidate.Message ?? string.Empty;
            foreach (var a in attributed)
            {
                if (a.Line != candidate.Line || a.Column != candidate.Column)
                    continue;
                var am = a.Message ?? string.Empty;
                // EndsWith subsumes exact equality; require a non-empty per-unit message
                // so an empty message can't match every candidate at the same location.
                if (am.Length > 0 && cm.EndsWith(am, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        // Task #223: the code goes in Code and ONLY there — a VB-coded error's message already
        // starts with it, and FormatNormalized prints Code itself (CppDiagnosticsParser.
        // MessageWithoutCode says why the split is made here and not at the source).
        private static void AddTranspileDiagnostic(CppProjectBuildResult result, SemanticError error, string filePath)
        {
            var code = string.IsNullOrEmpty(error.ErrorCode) ? "BL3001" : error.ErrorCode;
            result.Diagnostics.Add(new CppDiagnostic
            {
                FilePath = filePath,
                Line = error.Line,
                Column = error.Column,
                IsWarning = error.Severity != ErrorSeverity.Error,
                Code = code,
                Message = CppDiagnosticsParser.MessageWithoutCode(code, error.Message),
            });
        }

        /// <summary>
        /// Counts standalone BasicLang <c>Main</c> functions (case-insensitive) across
        /// the per-unit IRs. Standalone = not external, not a lambda, and not a class
        /// method — the shared <see cref="CppCodeGenerator.IsClassMethod"/> makes exactly
        /// the same distinction the free-function codegen passes use. Counting per-unit
        /// (rather than from the combined IR) is deliberate: the IR combiner keeps only
        /// the first Sub Main across files, so the combined module undercounts a
        /// duplicate-entry error.
        /// </summary>
        private static int CountBasicLangMains(IEnumerable<IRModule> unitModules)
        {
            var count = 0;
            foreach (var module in unitModules)
            {
                if (module?.Functions == null) continue;
                foreach (var fn in module.Functions)
                {
                    if (fn == null || fn.IsExternal || fn.IsLambda) continue;
                    if (!string.Equals(fn.Name, "Main", StringComparison.OrdinalIgnoreCase)) continue;
                    if (CppCodeGenerator.IsClassMethod(fn, module)) continue;
                    count++;
                }
            }
            return count;
        }

        // Filename-safe token for GenerateSplit's precondition: keep [A-Za-z0-9_],
        // replace everything else with '_', fall back to "Program" when empty. The
        // generated aggregate-header basename (<safe>.g.h) intentionally diverges from the
        // unsanitized exe name — users #include the per-module shim (<Module>.g.h), not the
        // aggregate, so the sanitized project token never surfaces in user-facing code.
        private static string SanitizeProjectName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Program";
            var chars = name.Select(ch =>
                (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') ||
                (ch >= '0' && ch <= '9') || ch == '_' ? ch : '_').ToArray();
            var safe = new string(chars);
            return string.IsNullOrEmpty(safe) ? "Program" : safe;
        }

        /// <summary>
        /// The .NET artifact names <see cref="NetProxyEmitter"/> writes into <c>obj/gen</c>, read
        /// off the emitter's own constants so the two cannot drift. Six of the seven escape the
        /// <c>.g.cpp</c>/<c>.g.h</c> suffix test below (<c>blnet.h</c>, <c>blnet_runtime.hpp</c>,
        /// <c>blnet_marshal.hpp</c>, and the three <c>.g.hpp</c> headers — note that <c>.g.hpp</c>
        /// does NOT end in <c>.g.h</c>), which is why an exact-name set exists at all: without it,
        /// a project that stops using .NET leaves a removed member's proxy header on the include
        /// path, where user C++ can still <c>#include</c> it.
        /// <c>NetProxyEmitterTests</c> and this file's clean filter are held equal by
        /// <c>NetBuildPipelineTests.CleanGeneratedDirRemovesEveryNetArtifact</c>.
        /// </summary>
        private static readonly HashSet<string> NetArtifactFileNames =
            new(StringComparer.OrdinalIgnoreCase)
            {
                NetProxyEmitter.ContractHeaderFileName,
                NetProxyEmitter.RuntimeHeaderFileName,
                NetProxyEmitter.MarshalHeaderFileName,
                NetProxyEmitter.BindingsFileName,
                NetProxyEmitter.ProxiesFileName,
                NetProxyEmitter.StartupFileName,
                NetProxyEmitter.FacadeFileName,
            };

        /// <summary>
        /// Deletes stale generated files so a renamed/removed module's old .g.cpp/.g.h — or a
        /// removed .NET member's old proxy header — can never be picked up by a later compile,
        /// and returns the ones it could NOT delete.
        ///
        /// <para><b>What the filter matches, and why it cannot eat a user file.</b> Two suffixes,
        /// <c>.g.cpp</c> and <c>.g.h</c> (unchanged — this is <c>CppCodeGenerator</c>'s naming
        /// convention for generated output), plus <b>seven exact file names</b> taken from
        /// <see cref="NetArtifactFileNames"/>. No new suffix CLASS is admitted: <c>.hpp</c> and
        /// <c>.h</c> at large are untouched, so a hand-written <c>helper.h</c> is as safe as it
        /// ever was, and the only additional names are seven literals the build itself writes.
        /// <see cref="Directory.EnumerateFiles(string)"/> is non-recursive, so <c>obj/gen/shim/</c>
        /// (spec §9.1) is out of reach. And <c>obj/gen</c> is a build-output directory that
        /// <c>ProjectFile.IsInBuildOutputDir</c> already excludes from source discovery, so
        /// nothing here is ever a project source in the first place.</para>
        ///
        /// <para>Deletion stays best-effort ON PURPOSE: any process may hold a transient handle on
        /// a generated file — an indexer, antivirus, a concurrent build, an open editor —
        /// and promoting that to a hard BL6006 would let an unrelated process break the
        /// build. But a skipped file must not be SILENT either: a stale one that survives
        /// goes on to be compiled. The caller surfaces each failure as a warning.</para>
        ///
        /// <para><c>internal</c> rather than private only so the drift test can drive it directly
        /// — same seam-for-testability precedent as <see cref="ApplyCompileOutcome"/>.</para>
        /// </summary>
        internal static List<string> CleanGeneratedDir(string objGenDir)
        {
            var failed = new List<string>();
            if (!Directory.Exists(objGenDir)) return failed;
            foreach (var file in Directory.EnumerateFiles(objGenDir)
                .Where(f => f.EndsWith(".g.cpp", StringComparison.OrdinalIgnoreCase)
                         || f.EndsWith(".g.h", StringComparison.OrdinalIgnoreCase)
                         || NetArtifactFileNames.Contains(Path.GetFileName(f))))
            {
                try { File.Delete(file); }
                catch { failed.Add(file); }
            }
            return failed;
        }

        // A translation unit that vanished between discovery and read contributes no
        // entry-point candidates; the real compile then surfaces the missing-file error.
        private static string TryReadAllText(string path)
        {
            try { return File.ReadAllText(path); }
            catch { return string.Empty; }
        }
    }
}
