# Visual Game Studio Engine — Claude Code Guide

Operating guide for this repo. **This is not a changelog.** History lives in
`git log`, design rationale in `docs/superpowers/{plans,specs}/`, and current work
status in the auto-memory (`MEMORY.md`, loaded automatically each session). Keep
this file durable — don't append dated bug-fix logs.

## What this is

BasicLang (a VB-like language + compiler), a cross-platform IDE (Avalonia), and a
2D game engine (C++/Raylib) with a VB.NET P/Invoke binding layer.

## Projects (`VisualGameStudioEngine.sln`)

**Compiler**

| Project | Lang | Role |
|---|---|---|
| BasicLang | C# | Compiler: preprocess → lex → parse → semantic → IR → optimize → backends (C#, C++, JavaScript, LLVM, MSIL); also runs as `--lsp` server and `--debug-adapter` |

**IDE**

| Project | Lang | Role |
|---|---|---|
| VisualGameStudio.Core | C# | Abstractions / service interfaces / models |
| VisualGameStudio.Editor | C# | Avalonia code editor (highlighting, IntelliSense, folding) |
| VisualGameStudio.ProjectSystem | C# | Projects, build service, LSP client, debugging |
| VisualGameStudio.Shell | C# | IDE app shell — **the build/run target for the IDE** |
| VisualGameStudio.Tests | C# | NUnit suite (~2,400 tests) |
| BasicLang.VisualStudio | C# (VSIX) | VS 2022 CPS extension — details in `docs/vs-extension-notes.md` |

**GameEngine**

| Project | Lang | Role |
|---|---|---|
| VisualGameStudioEngine | C++ | 2D engine DLL on Raylib (C-ABI exports in `framework.h`) |
| RaylibWrapper | VB.NET | P/Invoke bindings to the engine DLL |
| CPPengineTest | C++ | Native engine smoke / game-loop test |
| TestVbDLL | VB.NET | Sample game exercising engine + wrapper |

Not in the `.sln`: `vscode-basiclang` (VS Code extension). Removed (do not resurrect
from old docs): the legacy `VisualGameStudio` VB.NET IDE and the `VS.BasicLang` VSIX.

## Build / test / run

Canonical shortcuts (preferred over ad-hoc command lines — they encode the traps below):

```powershell
tools/build.ps1               # clean + build the IDE shell (Release)
tools/test-fast.ps1           # the fast subset — the per-change gate (~2 min)
tools/refresh-ide-drop.ps1    # robocopy the Shell build into IDE/ (binaries are not tracked)
```

Raw commands (what the scripts do):

```powershell
dotnet build VisualGameStudio.Shell/VisualGameStudio.Shell.csproj -c Release   # the IDE
dotnet build BasicLang/BasicLang.csproj -c Release                             # compiler alone
dotnet test VisualGameStudio.Tests/VisualGameStudio.Tests.csproj -c Release                            # full suite (~39 min; integration tests compile/run native code, spawn clangd/DAP)
dotnet test VisualGameStudio.Tests/VisualGameStudio.Tests.csproj -c Release --filter "TestCategory!=Integration"  # fast subset (~2 min; skips the [Category("Integration")] compile/run/spawn tests)
IDE/VisualGameStudio.exe                                                       # run the IDE (requires a local drop first: tools/build.ps1 + tools/refresh-ide-drop.ps1)
IDE/BasicLang.exe MyFile.bas --target=csharp                                   # CLI compile a file (pass source directly — there is no `compile` subcommand)
IDE/BasicLang.exe build MyProject.blproj                                        # CLI build a project
IDE/BasicLang.exe --lsp                                                         # language server
IDE/BasicLang.exe --debug-adapter                                              # debug adapter (--dap-legacy = old)
```

The native C++ engine builds via VS 2022 MSBuild on `VisualGameStudioEngine.vcxproj`
(x64/Release), auto-discovered through vswhere.

**On Linux (a cloud session):** both commands above are expected to run with **zero failures**
(install a .NET 8 SDK first — in a fresh container the package index is stale, so
`apt-get update && apt-get install -y --no-install-recommends dotnet-sdk-8.0`; g++/clang++ and
Node cover the C++/JS execution tiers). Windows-only
requirements — MSVC, `ilasm`, the native engine DLL/`.lib`, `dbgshim.dll`, the Windows Desktop
SDK, the NuGet-restored `packages/raylib.5.5.0` — make their tests **skip**, not fail. So a green
Linux run is necessary but not sufficient: anything touching the .NET shim, MSVC builds, MSIL or
the engine still needs a Windows run. Current measured numbers are in `docs/HANDOFF.md`. A new
Linux failure is a regression or a missing skip — never baseline it. When comparing two runs,
compare the sorted FAILURE NAMES, never the counts: a count alone hides a regression that lands as
another test goes green.

## Working conventions — READ THIS, these prevent real mistakes

- **PowerShell is the primary shell.** Use the dedicated tools (Read/Edit/Write/
  Grep/Glob) for files — a PreToolUse hook (`.claude/hooks/prefer-native-tools.js`)
  blocks reflexive `grep`/`cat`/`find`/`sed`/… through the Bash tool.
- **Never round-trip repo files through PowerShell `Get-Content`/`Set-Content`** — it
  corrupts the BOM-less UTF-8 files here (has caused mojibake more than once). Use
  Edit/Write. For a multi-line git commit message, write a file and use `git commit -F`.
- **After AXAML changes, `dotnet clean` before building** — stale build cache causes crashes.
- **`IDE/` is a WINDOWS xcopy drop, and its binaries are NOT tracked in git** (they churn
  on every agent rebuild). Build and refresh it with `tools/build.ps1` +
  `tools/refresh-ide-drop.ps1` (robocopy `<Shell bin> IDE /E` — **never `/MIR`**, and never
  from a Linux build, which would swap the Windows executables for ELF apphosts).
  A fresh clone has no `IDE/*.dll`/`*.exe` until that pair runs; the tracked contents of
  `IDE/` are the text assets only (`lib/js/forms/*.bas`, `*.bli`, config).
- **Validate codegen through the CLI *and* the IR optimizer**, not only the non-optimizing
  unit-test helper — the green suite has hidden bugs the optimizer/CLI exposed. Run the CLI,
  or use the optimizer-running test helper (`CompileToCppOptimized` in `CppCollectionTests.cs`).
- **A test that RUNS a loop on C# goes through `CSharpProcessRunner` (or `TempProbe.HangSafe`)**,
  never the in-process `FourBackends.RunEmittedCSharp*`: those have no timeout, so a hanging
  loop freezes the whole test host instead of failing one test (#256, #227 — a regression of either hangs).
- **Test both entry points.** The IDE build delegates to the CLI engine
  (`CompileProjectFiles`); a fix verified only through the test helper can still break
  via the IDE or the CLI. Exercise both.
- **Some resolver source is shared across consumers — change it once, not per-consumer.**
  `ModuleResolver.cs` backs both the compiler and the LSP; `ModuleTypeWalker.cs` is shared
  across the compiler and the C++ backend / capability checkers. ⚠ Also MIRRORED rather than shared:
  `ProjectFile.GetSourceFiles`' default glob and `ProjectGlobSafety.MaterialiseGlobbedSources` —
  the second exists to reproduce the first exactly, and a guard added to one and not the other let
  the IDE write an explicit `<Compile>` item for a file the compiler's glob rejects. Once the list
  is explicit, `GetSourceFiles` takes its explicit branch, which does **no** extension filtering.
- ⛔ **`git merge-tree` is not a conflict check here — it has given false negatives repeatedly.**
  It reported branches as clean against master while the real merge conflicted. To answer "will this
  merge", do the merge: `git worktree add --detach <dir> <sha>` (the `--detach` is required, or it
  refuses with *"already used by worktree"*), `git merge origin/master` in it, read the result, then
  remove the worktree.
- ⚠ **Win32 globbing over-matches THREE-character extensions**: `*.bas` matches `.basic` and `*.cls`
  matches `.class`, so both globs above need an exact-extension check or those files are swept twice.
  Not reproducible on Linux — confirm it on the Windows run.
- **Paths read from `.blproj`/`.blsln` are MSBuild-style (`Source\Main.bas`).** Off Windows a
  backslash is a file-name character, so never `Path.Combine` a stored path raw — go through
  `ProjectFile.ToLocalPath` (both project loaders already apply it at load). Likewise the built
  program is `<Name>.exe` only on Windows.
- **A test that needs a Windows-only prerequisite must SKIP without it, not fail.** Use the
  existing gates: `Native/NativeBuildSkip` (a BasicLang native build ALWAYS uses MSVC — "any C++
  compiler" is the wrong gate), `NativeEngineSkip.DllNotFound` (the reason for a `DllNotFoundException`
  skip — every engine call, `finally` cleanup included, must go through the fixture's guard), and
  `[Platform(Include = "Win")]` for Windows-only input (`C:\` paths, PATHEXT, file locking).
  Inside `Assert.Multiple`, `Assert.Ignore` FAILS the test — use
  `TestSkip.IgnoreEvenInsideMultiple`.

## Compiler layout (`BasicLang/`)

Pipeline: `Preprocessor.cs` → `BasicLangLexer.cs` → `Parser.cs` → `SemanticAnalyzer.cs`
→ `IRBuilder.cs` (`IRNodes.cs`) → `IROptimizer.cs` → backends.
Backends: `CSharpBackend.cs`, `LLVMBackend.cs`, `MSILBackend.cs`, `CppCodeGenerator.cs`
(+ `CppCapabilityChecker.cs`). Resolution/types: `ModuleResolver.cs`,
`ModuleTypeWalker.cs`, `TypeMapper.cs`. LSP: `BasicLang/LSP/` (server +
per-feature handlers, `CompletionService.cs`). `MyBase.New(...)` is an `IRBaseConstructorCall`
**instruction** ending the constructor's entry-block prologue (ADR-0016) — not a list on
`IRConstructor`; a use with no home in any block is invisible to every pass.
`IRValue.IsCompilerTemp`, set by `IRBuilder.MarkCompilerTemps` (and `IRFunction.DeclareTemp`), is
the dead-code pass's removal licence (ADR-0017): a temp is never recognized by spelling (a user may
name a variable `t5`, `T5` or `_tmp1`). An optimizer pass mints ONLY through
`IRFunction.DeclareTemp`, which skips every name the program owns (`IRFunction.ReservedNames` plus
the module-level names), marks and DECLARES the temp (ADR-0018); never call `GetNextTempName` from a
pass (a test reads the IL for it). `ReservedNames` is not a declaration list: no backend may read
it, and `LocalVariables` stays "what the backend declares".

## Form designer (`BasicLang/Forms/`, `VisualGameStudio.Shell/Controls/`)

Two document formats, one reader and one writer. `.blform` (WinForms, absolute pixels) and
`.blwebform` (web, Grid/Flow) share the element grammar and diverge in layout vocabulary and
catalog; `FormDocumentReader`/`FormDocumentWriter` pick the vocabulary from the ROOT element, and a
file whose name disagrees with its root is refused. `FormControlCatalog` is the single source of
truth for which controls exist and what can be set on them — toolbox, property grid, emitters and
the CI gate all read it. **Add a row; never hand-write a `[TestCase]` list beside it.**

The designer writes into two marked regions inside the user's own `.bas` (`RegionWriter`), refusing
rather than overwriting anything hand-edited. Design view is a MODE on the existing code editor, not
a second document type.

- ⛔ **A WinForms catalog row is unfalsifiable without `csc`.** `EnableNetResolution` returns early
  for `UseWindowsForms` and the resolver cannot reach `System.Windows.Forms.dll`, so every
  `Form`/`Button`/`Point` member types as `Object` with no diagnostic — **a misspelled property name
  compiles green**. `WinFormsCatalogSweepTests` generates every control with every property and
  requires csc to accept it; that gate has already caught six wrong catalog rows.
- `With` now compiles and runs (followup 2: the parser desugars `.M` into a member access on the
  With's own name or a `Dim __withN` carrier), but generators still don't emit it — one statement
  per property is what `FormRegionWriterTests` pins and what the recognizer reads back.
- ⛔ **Geometry fans in**: `Location = New Point(x, y)` as ONE statement. `Location.X = 96` is
  CS1612, and BasicLang reports nothing because the member degrades to `Object`.
- ⚠ The handler-ordering rule (a handler must precede the region that wires it) is **web-only** —
  measured. On WinForms the same shape compiles, which is why the shipped VSIX template does it.
- The canvas is a **schematic**, not a preview: the IDE has no browser and no WinForms surface. F5
  to the real target is the renderer. ⚠ "Schematic" has never meant "all kinds look alike" —
  `DrawControl` reads `FormSchematic` off the **catalog row**, so a Button, a CheckBox and a Panel
  draw differently. Never switch on `control.Kind` in the canvas: that is a second list of controls,
  and it falls to its default the day a row is added — a new control silently drawing as a plain box.
- ⛔ **The canvas IS testable, and "verified by running the IDE" is no longer true.**
  `Avalonia.Headless` + `Avalonia.Skia` drive the real control and render real pixels;
  `FormCanvasRenderTests` renders every catalog kind and hashes the frames, and killed the
  one-grey-box defect on a mutation. Two of the three designer bugs the owner found in one week were
  in view code that had no tests because this was believed impossible. When you add view behaviour
  here, a headless test is available — use it.
  - ⚠ **Skia is required.** `UseHeadlessDrawing = true` is the default and makes
    `CaptureRenderedFrame` throw: a renderless platform draws nothing to compare.
  - ⚠ **`[AvaloniaTest]`** (Avalonia.Headless.NUnit) runs the body on the dispatcher thread. Without
    it the control constructs on a worker thread and fails in ways that look like product bugs.
  - ⛔ **Give every fixture control the SAME id.** The canvas labels a control `Text ?? Id`, so
    ids like `Button1`/`TextBox1` make each frame differ by its text alone and a rendering test
    passes with the defect fully present.
  - ⚠ A `ListBox` with `Width`/`Height` set is **centred** in its window, so a fixed press point
    lands on empty chrome — a layout problem wearing a routing problem's error message.
- ⛔⛔ **"It compiles" was the ceiling here for the whole feature, and it hid two defects.**
  `WinFormsCompile` says so in its own summary — *compile only, never run* — so until
  `FormDesignerAcceptanceTests` no form this designer produced had ever been EXECUTED on either
  target. Running them found that every web form died on load, and that the WinForms z-order was
  inverted. Both builds were green throughout. **When you change what the designer emits, run it.**
  - ⚠ `Button.PerformClick()` checks `CanSelect`, which needs the control and every parent **visible
    and enabled** — so on a form that was never `Show()`n it silently does nothing and the handler
    looks unwired when it is not.
  - ⚠ The generated C# lands in `namespace GeneratedCode`.
- ⛔⛔ **A thing with no caller is the failure mode here — FIVE separate pieces of this feature were
  complete, unit-tested and unreachable, with a green suite throughout.** `RegionWriter.Write`
  never ran, so a scaffolded form's `InitializeComponent` was never generated; `DispatchSource`
  never ran, so every page's `data-form` was read by nothing; `JavaScriptEmitter.Emit(forms:)` was
  optional and only tests passed it, so no page was ever written; the default project shape emitted
  no pages at all; and `AddNewFormAsync` reached no menu, so **the IDE had no way to create a form**
  — the entry point to the entire designer, found by the owner opening the IDE and asking where it
  was. ⚠ Its `[RelayCommand]` was PRESENT but bound to the wrong method: a doc comment for
  `SaveProjectOrReportAsync` had been inserted between the attribute and the method it was written
  for, and **an attribute binds to the next DECLARATION — an intervening doc comment is trivia**. The
  toolkit generated a `SaveProjectOrReportCommand` nothing binds and no `AddNewFormCommand` at all,
  it compiles either way, and the only symptom is a menu item that cannot exist. Keep the attribute
  adjacent to its method. When you add one, the question is **who calls it in a shipping
  build** — and the answer must be a test that drives the real entry point (`SaveAsync`, the CLI,
  the generated command), not one that constructs the thing. For UI, that test must also read the
  AXAML for the binding: a `[RelayCommand]` no menu binds is as unreachable as an un-attributed
  method. ⛔ **A gate enforces this automatically now:** `RelayCommandWiringTests` fails on
  (1) a `[RelayCommand]` not directly on its method and (2) a generated `XxxCommand` (the toolkit
  strips a trailing `Async`) that no Shell markup/code-behind/source binds. Dead commands are
  pinned in `DeadCommandsPinnedUntilWired` (75 harvested on rollout, 2026-12-10); wiring or
  deleting one is a one-line allowlist removal. `FormClipboard` is still unreachable; see `docs/form-designer-followups.md`.
- ⚠ **A form document OPENS in the designer.** `MainWindowViewModel.OpenFileAsync` calls
  `CodeEditorDocumentViewModel.EnterDesignModeForFormDocument`; without it a `.blform` opens as raw
  XML with a Design button nobody knows to press, which is how "I can't see the form designer"
  happened with every piece of it working. It is called on the OPEN route only — a later reload must
  not throw a user who chose Code view back into the canvas — and a refused document stays in Code
  view, because its model is empty and Code view is where the problem is visible.
- ⛔⛔ **A retargeted form (`FormRetarget`, `design --retarget`, "Retarget Form…") is a PAIR that
  lives in its OWN directory and is NOT added to the source project.** Document and code-behind
  pair by BASE NAME (`FormCodeBehind.PathFor`) and the class is named after the form, so
  `LoginForm.blwebform` written beside `LoginForm.blform` pairs with the WinForms class already
  there — the designer's next save writes web regions into it — and a second `LoginForm.bas` in
  one project is a duplicate class. `--out` is required and the IDE asks for a folder; neither
  ever overwrites. ⚠ The pixel ⇄ cell edge is DERIVED by a stated rule and reported per control
  (`BL8025`); an unknown attribute the destination would read as layout (`Col` on a `.blform`
  control, `Width` on a `.blwebform` root) is dropped-and-named (`BL8024`), never carried —
  `Create()` writes unknown attributes after the modelled ones, and a stale one would overrule the
  derived position with nothing looking wrong.
- ⛔ **A tray component is a `FormControl` with no place** — `Geometry == null`, no children, no tab
  index, in `FormDocument.Components`, catalog row `IsComponent` — and **every walker chooses its
  lists explicitly**: the region writer, the id namespace (`FindById`, `ListContaining`, duplicate
  ids) and the retarget visit the tray; the canvas, the markup emitter and tab renumbering do not.
  `AllControls()` is the visual tree and never includes components. The reader is the only place
  the invariant is enforced (a component element never acquires geometry or TabIndex; BL8020
  refuses a component under `<Controls>` or a control under `<Components>`). ⛔ Component types
  are emitted FULLY QUALIFIED (`System.Windows.Forms.Timer`, `System.ComponentModel.BackgroundWorker`)
  because a user `Using System.Threading` makes a bare `Timer` CS0104, the C# backend adds that
  using itself whenever the body contains "Thread", and the scaffold never imports
  `System.ComponentModel` — BasicLang silent on all three (measured). ⛔ The web Timer's handler is
  PARAMETERLESS and the emitted call is the TYPED `w.setInterval` over `Dim w As Window = ::window`:
  `Window.setInterval` takes an `Action` and refuses `Action(Of DomEvent)`; the untyped `::window`
  hatch accepts it and would also accept any typo. ⚠ `WinFormsCatalogSweepTests` builds a component
  row into `Components` with no geometry — measured before that change: csc rejects
  `Location`/`Size`/`Anchor` and `Controls.Add` for every component and nothing else, so the gate
  can see a component placed as a control. ⚠ It compiles only the FIRST value of an Enum row;
  `EveryEnumValue_OfEveryControl_…` compiles every member, one control per value.
- ⛔⛔ **The designer has ONE selection store, and every write to the property grid goes through
  it.** `CodeEditorDocumentViewModel.SelectInDesigner` sets `Selection` and the grid together, and
  the constructor makes the grid follow `Selection.Changed`. A drop that wrote the grid ALONE while
  a tray click wrote `Selection` alone let the two disagree after the first click — `Set` is a no-op
  for the control already selected — and the tray's Delete, which passes the GRID's control,
  removed the wrong component with the other one highlighted (found by review, never by a test,
  because the tray tests asserted one store each). Never set `PropertyGrid.SelectedControl` from
  the view model directly.
- ⚠ **"Wired means running" is a catalog rule, not a Timer special case.** A web script component
  runs the moment it is wired; WinForms says that with a property (`FormWebScript.Implies` =
  `Enabled=true`). `FormRetarget` applies it BOTH ways and names it (BL8027) — before it, a wired
  web Timer arrived on the window with `Enabled` absent and never fired, silently. On the web a
  component is wired ONLY through its template on its default event: any other bind is warned
  (BL8028) and excluded from the BL8013 ordering check, and a kind with no web row is warned
  (BL8029) — `RegionWriter.IsEmittedBind` is the one answer the emitter and both checks share.
- ⛔⛔ **A drag that re-parents must exclude the dragged subtree from the search for a target.**
  Two failures, one fix. The pointer is over the control being dragged, so without excluding it a
  non-container swallows its own point and nothing can ever be dragged into anything. And a
  container dropped into ITSELF or its own descendant makes a loop in the tree — which every walker
  here recurses through (`FormDocumentWriter`, `FormCanvasTransform.Layout`, `RegionWriter`,
  `AllControls`), so the symptom is a stack overflow that takes the IDE down with no diagnostic.
  `FormCanvasTransform.ContainerAt` takes an `ignore` for exactly this.
- ⛔ **Canvas drags are tracked in ABSOLUTE form space, not the control's own coordinates.** A
  child's X/Y are relative to its container, so the same point on screen is different numbers on
  each side of a Panel boundary; a drag that re-bases halfway through jumps. `MoveToForm` converts
  once, into whichever container the control landed in. `MoveTo` (parent-relative, no reparent) is
  the other one — don't mix them up.
- ⛔ **A `.blwebform` is laid out by CELL, and the canvas grid is an approximation that says so.**
  `Cols`/`Rows` are CSS `grid-template-*` lists kept verbatim because the browser is the renderer;
  `FormGridLayout` honours `fr` and `px` and draws everything else (`auto`, `%`, `calc()`) as one
  flexible share. It shows WHICH CELL a control is in — never what the page will look like.
  ⚠ `FormAssetEmitter.Tracks` and `FormGridLayout.ParseTracks` are a MIRRORED pair: both split the
  track list on commas, and a canvas that split differently would draw a grid the page does not
  have. Change them in the same commit (`docs/form-designer-followups.md` 16).
- ⚠ **`SurfaceSize` on `FormCanvasTransform` is the ONE answer to "how big is the form".** Four
  places had their own `Width ?? 400, Height ?? 300` and the web grid would have been a fifth; a
  drifted copy puts the grid lines somewhere other than the page they divide, so a drop lands in a
  cell the user did not aim at with nothing looking wrong.
- ⛔ **Ask the CATALOG what a value means, never the shape of the string.** A `Type.Member` regex
  used to decide "is this already source?" and was wrong in both directions:
  `Text="config.json"` emitted unquoted (form stops building), and
  `TextAlign="ContentAlignment.Bogus"` sailed past the Degraded check into CS0117 with no
  diagnostic. `FormPropertyDef.IsSourceForm` is the answer.
- ⛔⛔ **A GREEN BUILD IS NOT A RUNNING PAGE.** The D7 dispatch was generated from a
  `Public Module`; it compiled clean, every string a test looked for was there, and every page died
  on load with `ReferenceError: VgsForms is not defined` — the JavaScript backend **flattens a
  module's members to bare globals while emitting the call site qualified**, so the script referenced
  an object that appears nowhere in the file. No string assertion can see that. `FormBuildEmissionTests`
  now RUNS the emitted script under node. The dispatch is generated as `Public Class` + `Public Shared
  Sub`, which emits a real `class` with a `static` member; module calls across files work now (next
  bullets), but the dispatch stays a class.
- ✅ **Unqualified self-calls and bare cross-file `Sub`s work** on JavaScript, C# and C++ (measured by
  RUNNING, 2026-09-29): `Unqualified()` in a constructor emits `this.Unqualified()`, and a top-level
  `Sub Helper` in `Util.bas` is callable bare from `Main.bas`. `FormScaffolder`'s
  `Me.InitializeComponent()` is harmless.
  ⚠ **A file's name is a C# class name.** Each file's top level becomes `static class <FileName>`, so
  a top-level `Sub Helper` in `Helper.bas` is CS0542, and a `Class Widget` in `Widget.bas` beside
  top-level code (or a lambda) is CS0101. Name the file differently.
- ⛔ **A Module member is reachable in every spelling, from any file** (JavaScript / C# / C++,
  measured by RUNNING):

  | | same file | Module in own-named file | Module block in another file |
  |---|---|---|---|
  | `M.Go()` qualified | ✅ | ✅ | ✅ |
  | `Go()` bare | ✅ | ✅ | ✅ |

  ⚠ A Module BLOCK is named by its author, not its file (`Module Program` holding `Main` sits in
  `Main.bas`), so any cross-unit lookup keyed on the FILE name misses it — that is what broke the
  right-hand column. `SemanticAnalyzer.TryResolveOtherUnitModuleBlockMember` is the channel, and an
  imported procedure must keep its `OwningModule` or C# qualifies it by the file.
  `CrossFileBindingTests` runs every shape in both compile orders.
- ⛔ **A member access on a user class never reaches the "PascalCase = .NET" fallback when the class's
  members are all known** (`SemanticAnalyzer.LacksDeclaredMember`). That fallback claims any receiver
  named with two letters or more, so a missing member on `LoginForm` compiles clean and dies at load
  on JavaScript (`TypeError: this.X is not a function`) — only csc catches it on C#. Stays permissive
  for an `Extern Class`, a .NET or unresolved base, and anything it cannot enumerate; an `Extension`
  method on the class (or a base, or Object) is never refused — typed Object and bound by the
  backend, which today means C# only (JavaScript `TypeError`, C++ `C2039`). `Inherits` /
  `Implements` / `Extension Function` over a type from ANOTHER file resolve in either compile order
  (`ResolveDeclaredTypeAcrossUnits`: type manager, then sibling shells — a lookup that asks the type
  manager alone is order-dependent). A base declared BELOW its derived class in the same file does
  run on every backend.
- ⛔ **`Place` decides "strip" vs "item" vs "positioned", and each has its own rule.** A **strip**
  (`FormPlace.Docked`) is geometry-less — `Geometry == null`, its edge is a `Dock` PROPERTY not a
  rect, it draws as a BAND on the canvas, and it is page chrome on the web (before/after the form
  `<div>`, never a grid cell). An **item** (`FormPlace.Item`) lives under its host and is added by
  the HOST row's verb, in DOCUMENT order — reversing that order runs File/Edit/Help as Help/Edit/File
  from a green build, with nothing else looking wrong. A retarget carries this rule with it: `Place`
  places only `Positioned` siblings and returns early when none exist; it never recurses into a
  Docked/Item control's own children. `FormCatalogShapes.Canonical` is the one fixture shape every
  catalog gate (render, sweep, coverage) builds from — never hand-roll a second one.

## BasicLang language

VB-like syntax; classes / interfaces / modules; generics; pattern matching (`When`
guards); LINQ; Async/Await; conditional compilation (`#If`/`#IfDef`/`#Else`/`#EndIf`);
multi-file projects (Import/Using); .NET interop via `Using`; five backends. Source
files: `.bas` (also `.mod`, `.cls`). In a `.cls` file, a
first code-line `Option Public` marks the implicit class public (legacy bare `Public`
still works but warns).
`New T() { … }` is a typed array-literal constructor call — parentheses are REQUIRED (`New T {…}` is
refused with the fix in the message) — whose elements are checked by the literal's OWN rules, NOT
the `Dim` path's: a non-literal must be `T` or WIDEN to it (no narrowing — stricter than `Dim`); a
numeric literal has a literal-fit rule stricter than `Dim`'s (a floating literal never enters an
integral `T`) plus `CheckConstantFitsNumericTarget` per element; `Nothing` is admitted into any
`T` (a value type gets its default, task #186); and either side being an unresolvable .NET type
defers to csc. Never "harmonise" them
with the `Dim` path — see `docs/superpowers/specs/2026-09-19-menus-toolbars-statusbars-design.md` §9.

## C++ backend (`CppCodeGenerator.cs` ↔ engine)

- **Two-layer std:** collections lower to `std::shared_ptr<BasicLang::List<T>>`
  (**reference** semantics, matching .NET — value wrappers diverged and were wrong);
  `String`/structs stay values. Foreign C++ via `#CppInclude` / `::`. Targets `-std=c++20`.
- **Arrays are references too:** `BasicLang::Array<T>` (`CppArrayRuntime`), a handle to shared
  `std::vector` storage with the vector's surface. A bare `std::vector` array was a VALUE, so
  `b = a`, a Sub writing its argument, and `lst.Add(a)` each silently copied. Only the outermost
  rank is the handle (`Integer(,)` → `Array<std::vector<int32_t>>`); `ReDim` builds a new array.
- **Reference vs value:** classes/interfaces → `shared_ptr<T>` + `->`; `Structure` → value
  `struct`. Generics → real C++ templates. A class is created only by `BasicLang::New<T>`, never a
  bare `make_shared` — two-phase construction (tag constructor, then `ctor_`), so `Me` is owned
  before any user code runs and is spelled `BasicLang::Self(this)` as a value everywhere but a
  member receiver / `Is` operand (ADR-0015).
- **Closures go through `ClosureLowering` by default (ADR-0019): environments, capture by reference.
  A root it refuses runs the old by-copy `[=]` path ONLY if W2 holds for it, else the program is
  refused with both reasons.** W2 is ONE rule, `CppCapabilityChecker.CheckLambdaCaptureWrites` over
  `ControlFlowGraph.ExecutionSuccessors`, now just the fallback's soundness proof (deleted with
  `[=]`). `CppCodeGenerator.ClosurePaths` is the seam that says which path each root took; the
  fallback set is pinned by name in `CppClosurePathTests` and **may only shrink**.
- Exceptions via the `IRThrow` node; a `Return` or `Exit` out of a `Try` carries its own copy
  of every `Finally` it leaves (a C++ `return`/`goto` runs no handler); iterators are real C++20 coroutines (`Generator<T>` /
  `co_yield`); async is synchronous `Task<T>` emulation (no scheduler).
- Plans/specs in `docs/superpowers/`. Known gap: broad .NET API surface
  (List/Console/String methods) on the C++ backend —
  `docs/superpowers/specs/2026-07-07-cpp-backend-preexisting-gaps.md`.

## Engine ⇄ wrapper sync invariant

Every `__declspec(dllexport)` in `VisualGameStudioEngine/framework.h` needs a matching
`<DllImport>` in `RaylibWrapper/RaylibWrapper.vb` — `extern "C"`, `__cdecl`, `LPStr`
string marshaling. The export count is in the thousands and drifts — grep to confirm,
never trust a cached number. `EngineWrapperSyncTests` compares every name, parameter and return
kind, and fails on any drift. On a successful build the compiler auto-injects the
wrapper reference and deploys the native DLL for game apps.

## Where things live (don't duplicate it here)

- **On a machine with no auto-memory** (a cloud session, a fresh clone) → start at
  `docs/HANDOFF.md`: the in-repo snapshot of state, gates and traps. The auto-memory
  below lives outside the repo and does not travel.
- **Current work / status** → auto-memory `MEMORY.md` (loaded each session)
- **History / rationale** → `git log` and `docs/superpowers/{plans,specs}/`
- **Authoritative engine API** → `framework.h` + `RaylibWrapper.vb` (+ `docs/`)
- **Per-area subagent guides** → `BasicLangAgent/`, `IDEAgent/`, `EngineAgent/`,
  `VSExtensionAgent/` each have a focused CLAUDE.md
