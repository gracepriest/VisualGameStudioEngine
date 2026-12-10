# ADR-0022 — The JavaScript DOM surface is a hand-curated declaration library, by decision

- **Date:** 2026-12-10
- **Status:** Accepted
- **Replaces:** the roadmap's open thread "the `lib.dom.d.ts` → `.bli` generator was never
  built" — that thread is now CLOSED BY DECISION, the same way the LLVM backend is closed by
  owner ruling.

## Context

`BasicLang/lib/js/dom-core.bli` declares the DOM surface the JavaScript backend types
(Document, Window, Element, HTMLElement, DomEvent, …) as `Public Extern Class` — emission-free
declarations whose members carry the exact JavaScript names. The roadmap has listed the
absence of a TypeScript-declaration generator (`lib.dom.d.ts` → `.bli`) as an open gap since
the JavaScript backend landed.

`lib.dom.d.ts` is ~27,000 declarations. A faithful generator produces an uncurated 1:1
surface whose members are a direct product of the upstream typing — the wrong shape for this
project's promise. The house rule for every OTHER catalog (FormControlCatalog, the engine
wrapper) is: **the catalog is curated, reviewed, and pinned by a gate**; nothing enters
unreviewed. A generator would invert that rule for the largest surface in the repo.

## Decision

1. **`dom-core.bli` is the permanent DOM strategy.** It is a curated surface: each entry is
   added when a real feature needs it (the pattern since plan 2c), reviewed like a catalog
   row, and documented in the file header.
2. **The `lib.dom.d.ts` generator is not going to be built.** If the DOM surface ever needs
   to grow by hundreds of declarations in one step, revisit — but the revisit starts from
   "curate a batch", not "generate the whole of lib.dom.d.ts".
3. Anything not declared remains reachable untyped through the `::` hatch or verbatim
   `javascript{ }` — the escape hatch is the permanent answer to "how do I reach X", and it
   is typed nothing, by design.
4. **A gate pins the surface**: `DomCoreLibraryShapeTests` asserts the top-level
   `Public Extern Class` names in `dom-core.bli`, so a declaration cannot drift or be
   removed silently, and an addition is a visible, deliberate change to the curated list.

## Consequences

- The "JavaScript backend" roadmap section's generator item is closed; what remains open
  there is the New Project wizard's JavaScript path never being clicked through by a human.
- Anyone wanting a new DOM declaration must add it to `dom-core.bli` AND the pin list in
  `DomCoreLibraryShapeTests` in the same commit.
