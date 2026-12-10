# Backend gaps — verification batch 2026-12-10

Verification of the five cross-backend gaps named by the roadmap's "Front-end gaps
affecting every backend" section (all verified against master with the shipped CLI,
2026-12-10). Two were stale wiki items — already fixed. Two remain open. One is a stated
deliberate limitation.

## 1. `For Each … In items.Select(…)` inside a class method — ⛔ OPEN

- Repro (measured):
  ```basic
  Class Box
    Public Function Evens() As Integer
      Dim items As New List(Of Integer)
      items.Add(1) : items.Add(2) : items.Add(4)
      Dim total As Integer = 0
      For Each n In items.Select(Function(x) x * 2)
        total = total + n
      Next
      Return total
    End Function
  End Class
  ```
- Measured failure: `Function(x)` gets "Cannot infer type for lambda parameter 'x'" — the
  LINQ lambda's parameter is not inferred from `List(Of Integer).Select`. With the type
  annotated (`Function(x As Integer)`), the failure moves to `total = total + n`:
  "Arithmetic operator '+' requires numeric operands" — the For Each element type over a
  `.Select(...)` RESULT is not derived (stays Object). vbc answer: 14.
- Suspected site: SemanticAnalyzer's For Each element-type resolution over LINQ
  method-call expressions (`items.Select(...)` → `IEnumerable(Of Integer)`).

## 2. Assigning an inherited field from a derived class — ✅ FIXED (stale wiki item)

`SymbolTable.ResolveMember` walks the base chain; the repro compiles clean on C#. Strike
this from the roadmap's open list.

## 3. Module-level non-constant initializers — ⚠ STATED LIMITATION (refused by name)

Measured refusal: "the module-level variable 'G' has an initializer that cannot be computed
at compile time. Only a constant expression is supported at module scope; assign it in Main
(or another procedure) instead." This is a deliberate, clearly-diagnosed language
limitation, not a silent defect. Closing it would mean lowering module initializers to
type-initializer-style emission on every backend — a real feature, not a bug fix. Keep the
diagnostic; track here rather than as an open bug.

## 4. C++ `raise_X()` taking no parameters — ✅ FIXED (stale wiki item)

A zero-argument `RaiseEvent Ping()` compiles clean on `--target=cpp` (the earlier "Symbol
'Beep' is already defined" was the repro class colliding with the VB builtin `Beep`, not a
compiler defect). Strike from the roadmap.

## 5. `Inherits ArgumentException` — ✅ FIXED 2026-12-10

Before: `Unknown base class 'ArgumentException'` unless a `Using System` was present. Now:
the front end admits the 12 known .NET exception types (`CppExceptionTypes.TryGetFullName`)
even without a Using; the base carries its qualified name and the C# backend emits the bare
name over an injected `using System;` — csc-valid with no source Using.
`Inherits ArgumentException` + `MyBase.New(m)` runs and prints the message
(`BclExceptionBaseTests`). Other backends decide their own lowering for the base exactly as
they do for the `Using System` path.
