title: Known gaps and open work
lede: What is unfinished, what is deliberately out of scope, and where the authoritative status lives.
---
> [note] **This page summarises; it does not replace `docs/HANDOFF.md`.** That file is a
> dated snapshot maintained alongside the work, and it is the thing to read on a fresh
> checkout. Re-verify anything here before relying on it.

## Where status actually lives

| Question | Source |
|---|---|
| What is the current state? | `docs/HANDOFF.md` — dated snapshot: gates, traps, open work |
| Why was this built this way? | `docs/superpowers/specs/` |
| How was it implemented? | `docs/superpowers/plans/` |
| What changed? | `git log` |
| How do I not break it? | `CLAUDE.md` and [Conventions](#/conventions) |

## Open workstreams

### P2a-2 — .NET classes in native projects — ✅ COMPLETE

Tasks 1–15 (Step 4 included) are done and shipped (`docs/HANDOFF.md`, merged in `77e415b`,
IDE refresh `fbb3694`). What remains open on this thread is the C++ backend's BCL API surface
(see below), which is a separate catalogue.

### IL2CPP backend — working vertical slice, shim-bound BCL

The `.bas → MSIL → IL reader → C++ → native` pipeline works (27 portable E2E tests), but the
BCL is a hand-written C++ shim (`BclShim.h`, ~75 methods) — the design's Option B (compile the
whole BCL from IL) is not implemented, so arbitrary .NET assemblies are out of reach.
Windows-only (MSVC + ilasm). See `docs/superpowers/specs/2026-11-01-il2cpp-design.md`.

### VS Code extension host

Roughly **24 unimplemented requests**, enumerated and enforced by
`ExtensionHostRequestCoverageTests.KnownUnimplemented` — a second test fails once an entry
is implemented, so the list can only shrink.

- A missing `sendNotification` handler is a **silent no-op**.
- A missing `sendRequest` handler **rejects inside `activate()`** and kills the extension.
- **Webviews still render as source text.**

Recovery ledger: `docs/superpowers/specs/2026-08-05-extensions-recovery-ledger.md`.

### JavaScript backend

- The `lib.dom.d.ts` → `.bli` generator was **closed by decision (ADR-0022)**:
  `dom-core.bli` is a curated, gate-pinned surface (`DomCoreLibraryShapeTests`), and the
  untyped `::` hatch is the permanent escape. The generator is not going to be built.
- The New Project wizard's JavaScript path **has not been clicked through by a human**.
  View-model and template-service tests cover it; nothing in the suite can drive the
  Avalonia window.

### C++ backend gaps

Broad .NET API surface — parts of `List`, `Console` and `String` — is missing on the
native backend. Catalogue:
`docs/superpowers/specs/2026-07-07-cpp-backend-preexisting-gaps.md`.

## Front-end gaps affecting every backend

Verified 2026-12-10 against master (`docs/backend-gaps-2026-12-10.md`) — every named item is
now closed:

- ✅ `For Each … In items.Select(…)` — fixed 2026-12-10 (the direct LINQ method syntax types
  as `IEnumerable(Of U)` and lowers through the query's own `QueryOperator` seam).
- ✅ `Inherits ArgumentException` — fixed 2026-12-10 (the 12 known .NET exception types are
  admitted as qualified opaque bases without a `Using System`).
- ✅ Assigning an inherited field from a derived class — fixed (stale wiki item).
- ✅ C++ `raise_X()` taking no parameters — fixed (stale wiki item).
- ⚠ Module-level non-constant initializers — refused by name with a clear diagnostic:
  a stated language limitation, not a silent defect.

## Baseline test failures

Four failures are pre-existing and **not yours**:

1. `SearchSnippets_*` (two of them — these also show in the fast subset)
2. `Cli_Build_CppProject_ProjectReference_Warns…`
3. `NonEx_variants…` — passes alone, fails only when the Native tier runs alongside it

See [Building and testing](#/build-test) for how to distinguish these from real failures
and from contention artifacts.

## Out of scope — settled decisions

| Decision | Meaning |
|---|---|
| **LLVM backend** | Do not test, fix, or file bugs on it. It builds; that is the whole promise. |
| **COM interop (Windows)** | Ruled out. Do not add it. NewCOM is the cross-platform replacement. |
| **The legacy VB.NET IDE** (`VisualGameStudio`) | Removed. Do not resurrect from old docs. |
| **`VS.BasicLang` VSIX** | Removed. The current VS extension is `BasicLang.VisualStudio`. |

## Recently landed

A JavaScript project type in the IDE. The compiler could already emit a web site, the
build service could build one, and `F5` could preview one — but the New Project wizard had
no way to *create* one. See [JavaScript backend](#/js-backend) for the pieces, and
`docs/superpowers/plans/2026-08-06-javascript-backend-interop-and-dom.md` (Plan 2d) for the
full account, including the three defects found reviewing it.
