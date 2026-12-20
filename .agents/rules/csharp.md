---
paths: "src/**/*.cs, src/**/*.razor"
globs:
  - "src/**/*.cs"
  - "src/**/*.razor"
---

# C# rules

Target `net11.0` with the default C# 15 language version ([ADR-0012](../../docs/architecture/decisions/0012-dotnet-11-csharp-15.md)). Your training data may predate C# 15 and C# 14: read this file before writing C#, and prefer the newest feature that fits. Readability wins over novelty: do not use a feature where the result is harder to read.

## C# 15

- Closed set of cases you own, with shared members: `closed` base class. A `switch` expression over it needs no default arm. Mark intermediate classes `closed` too if they should stay exhaustive.
  ```csharp
  public closed record SyncResult;
  public record Applied(int Version) : SyncResult;
  public record Rejected(string Reason) : SyncResult;
  ```
- Value that is one of several independent or existing types (no common base): `union`. Replaces `object`, marker interfaces, and `OneOf`-style libraries. For expected errors see `csharp-style.md`.
  ```csharp
  public union PairingOutcome(Paired, CodeExpiredError, FamilyFullError);
  ```
- Branch over a `closed` hierarchy or a `union` with a `switch` expression, not a `switch` statement: only expressions get exhaustiveness checking. Never add a `_ => throw` default arm: it hides missing cases that the compiler would report. A default `union` value has null contents, so add a `null` arm to a union `switch` instead ([union types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/union)).
- When the arms only have side effects (logging, sending) and produce no value, the `switch` expression still picks what to do: it returns an `Action` and the caller invokes it. A new case then fails the build instead of being skipped silently. Use this outside hot paths, where the delegate allocation does not matter.
  ```csharp
  Action report = result switch
  {
      ServerReachable reachable => () => LogReachable(reachable),
      ServerUnreachable unreachable => () => LogUnreachable(unreachable),
      null => throw new UnreachableException(),
  };
  report();
  ```
- Collection needs constructor arguments (capacity, comparer): `with(...)` as the first element of a collection expression, not `new` plus `Add` or `AddRange`.
  ```csharp
  HashSet<string> names = [with(StringComparer.OrdinalIgnoreCase), .. source];
  List<Interval> buffer = [with(capacity: count)];
  ```
- Leaving or continuing an outer loop: labeled `break` / `continue`. Never a Boolean flag or `goto` for this (IDE0410).
  ```csharp
  outer: foreach (var day in days)
  {
      foreach (var window in day.Windows)
      {
          if (window.Contains(now))
              break outer;
      }
  }
  ```
- Index-like access on a type you do not own: extension indexer in an `extension` block, not a `GetAt` / `ElementAt` helper method.

## C# 14

- New extension members: `extension(Receiver r) { ... }` blocks, including extension properties and static extensions. Do not write new `this`-parameter extension methods; leave existing ones unless you are editing them anyway.
  ```csharp
  public static class PolicyExtensions
  {
      extension(Policy policy)
      {
          public bool IsUnlimited => policy.DailyLimit is null;
      }
  }
  ```
- Property needs logic in one accessor: `field` keyword, not a hand-written backing field. Keep an explicit field when several members share it.
  ```csharp
  public string Name { get; set => field = value?.Trim() ?? throw new ArgumentNullException(nameof(value)); }
  ```
- Assign only when the target is not null: `target?.Member = value;` (also `?.` with `+=` and similar). Not `if (x is not null) x.Member = ...`.
- `nameof(List<>)` for unbound generic type names, not `nameof(List<object>)`.
- Lambda parameter modifiers without types: `(text, out result) => int.TryParse(text, out result)`.
- Arrays and spans convert implicitly to `Span<T>` / `ReadOnlySpan<T>`, including as extension receivers: do not add `.AsSpan()` just to make a call compile.
- Partial constructors and partial events: use only when a source generator requires them.

## C# 13

- Lock objects: `private readonly Lock _gate = new();` (`System.Threading.Lock`), never `object`.
- New APIs taking a variable number of items: `params ReadOnlySpan<T>` (or `params IEnumerable<T>` when the method stores or defers the items), not `params T[]`.
- Partial properties and indexers: use when a source generator requires them.
- Escape character: `\e`, not `\u001b` or `\x1b`.
- `ref struct` interfaces, `allows ref struct`, and `ref` locals in `async` / iterator methods: only in measured hot paths.

## Earlier idioms that stay the default

- File-scoped namespaces; `required` and `init` for DTOs; `record` for immutable data. Services use explicit constructors, not primary constructors (see `csharp-style.md`).
- Collection expressions (`[]`, `[.. a, .. b]`) instead of `new List<T>()`, `Array.Empty<T>()`, or `ToList()` for literals.
- Materializing a sequence: use `[.. source]` when the target type is already stated (return value, argument, field, property, explicitly typed variable) or when combining several sources (`[.. a, .. b, extra]`). Keep `.ToList()` / `.ToArray()` at the end of a LINQ chain assigned to `var`; do not write out a type just to use `[..]`. Both compile to the same call for a single spread.
  ```csharp
  var active = devices.Where(device => device.IsActive).ToList();
  return [.. active.Select(DeviceMapper.ToModel)];
  ```
- Raw string literals (`"""`) for JSON, SQL, and multiline text.
- Pattern matching (`is`, `switch` expressions, list patterns) instead of chains of `if` with casts.

## Forbidden

- `LangVersion` in project files, and every preview feature, including the C# 15 memory safety preview (`unsafe(expr)`, `safe`, `updated-memory-safety-rules`).

## Sources

- [What's new in C# 15](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-15)
- [What's new in C# 14](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-14)
- [What's new in C# 13](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-13)
