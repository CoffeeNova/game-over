# Architecture test for the member order: implementation plan

Story: E01-F01-S11

Communication: none. The design session implements the story itself (owner decision).

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** an architecture test checks the member order of `.agents/rules/csharp-style.md`, and the code under `src/` follows it.

**Architecture:** a new part of `CodeRules` parses the source files with Roslyn and compares the group of each member with the group of the member above it. The existing violations are fixed first with a throwaway script outside the repository that sorts members by group and keeps the order inside a group.

**Tech Stack:** `Microsoft.CodeAnalysis.CSharp` 5.9.0, NUnit, Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-25-member-order-test-design.md`

## Global Constraints

- Groups in order (constants moved before fields by the owner on 2026-12-26): constants, fields, constructors, public (everything not private), private, P/Invoke, nested types.
- No comments and no `#region` that mark the groups.
- Members only move. Their text, comments, and attributes do not change, except the initializers in `Locale.cs` (Task 1). Moved comments are kept word for word, although `csharp-style.md` (Comments) counts them as added: the story allows moves only.
- Product code moves while every test file stays unchanged; test code moves in a later commit.
- Run `dotnet` from `src/`. CSharpier formats every changed file.

## Review Focus

- A static or instance initializer that reads another member: a move must not run it earlier than the value it needs. Checked by hand in Tasks 1 and 2.
- A `#if` or `#pragma` between members: the script refuses such a type, and it is moved by hand.
- A comment above a member: it moves with the member. A comment that heads several members is checked by hand.
- A member without an access modifier: private in a class, public in an interface. Covered in Task 3.
- A file with syntax newer than the parser: the test fails and names the file. Covered in Task 3.

---

### Task 1: Move members in product code

**Files:** the 28 files outside `src/tests/` that the counting script reports.

- [ ] Record the results of `dotnet test --solution linux.slnf` and `dotnet test --solution windows.slnf` on the unchanged code.
- [ ] Run the move script on the 28 files, then `dotnet csharpier format` on them.
- [ ] Run the comparison script against `origin/main`: every type has the same members with the same text. Expected: no difference.
- [ ] `Locale.cs` needs more than a move: the field `_lookup` reads the property `Default` in its initializer and would read `null` once it stands above it. Add `private static readonly Locale _english = new("en-US");` as the first field, set `Default { get; } = _english;`, and use `_english` in `_lookup`. This is the only difference the comparison may show.
- [ ] Read the whole diff: initializers, comments, blank lines.
- [ ] Run both test commands again. Expected: the same totals as in the first step. `git diff --stat` shows no file under `src/tests/`.
- [ ] Commit: `refactor: Order members in product code`.

### Task 2: Move members in test code

**Files:** the 93 files under `src/tests/` that the counting script reports.

- [ ] Run the move script, CSharpier, and the comparison script as in Task 1. Expected: no difference in members.
- [ ] Read the diff of the files in which a field or constructor moved above another member, and a sample of the rest.
- [ ] Run both test commands. Expected: the same totals as in Task 1. Build `GameOver.slnx`, which also compiles the end-to-end tests.
- [ ] Commit: `refactor: Order members in test code`.

### Task 3: The rule, its tests, and the documentation

**Files:**
- Modify: `src/Directory.Packages.props` (group `Tests`), `src/tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`
- Create: `src/tests/fitness/GameOver.ArchitectureTests/Code/CodeRules.MemberOrder.cs`
- Create: `src/tests/fitness/GameOver.ArchitectureTests/Code/MemberOrderRulesTests.cs`
- Modify: `.agents/rules/csharp-style.md` (Types and members), `docs/architecture/decisions/0014-clean-architecture-modules.md` (Enforcement), `docs/backlog/epics/E01-platform.md`

**Interfaces:**
- `public static Task<IReadOnlyList<Violation>> CodeRules.MemberOrderViolations(string sourceRoot, CancellationToken cancellationToken)`
- `public static IReadOnlyList<Violation> CodeRules.MemberOrderViolations(IEnumerable<(string Path, string Text)> files)`
- `Violation.Project` is `path:line`; `Violation.Detail` is `Sample.Name: a public member must stand before private members`, with the group of the member above as the last part. A file with a syntax error gives the detail `does not parse: <diagnostic>`.

- [ ] Write the tests in `MemberOrderRulesTests`:
  - `MemberOrderViolations_ReturnsNone_WhenRealCodeIsScanned`
  - `MemberOrderViolations_ReturnsNone_WhenOrderIsRight`: one type with all seven groups.
  - `MemberOrderViolations_ReportsMember_WhenGroupIsMisplaced`: one case for each of the first six groups placed after a later one, plus a nested type above a private member; asserts path, line, and full detail.
  - `MemberOrderViolations_CountsMemberAsPublic_WhenItIsNotPrivate`: `internal`, `protected`, `private protected`, explicit implementation, `extension` block, each after a private member.
  - `MemberOrderViolations_ReportsMember_WhenModifierIsMissing`: a member without a modifier above a public one in a class is reported; the same in an interface is not.
  - `MemberOrderViolations_ReportsMember_WhenTypeIsNested` and `..._WhenMemberIsInExtensionBlock`.
  - `MemberOrderViolations_ReportsOne_WhenHelperStandsAboveSeveralPublicMembers`.
  - `MemberOrderViolations_ReturnsNone_WhenCodeIsGenerated`: a path under `Data/Migrations/`, and an `<auto-generated>` header.
  - `MemberOrderViolations_ReportsFile_WhenSourceDoesNotParse`.
- [ ] Run them against an implementation that returns no violations. Expected: every test that plants a violation fails.
- [ ] Implement the rule. Run the architecture tests. Expected: all pass.
- [ ] Swap two members in one real product file and one real test file, see the real-code test name both, and revert.
- [ ] Update the three documents. `csharp-style.md`: what belongs to the public and private groups, and that `MemberOrderViolations` checks the order. ADR-0014, Enforcement: the rule, its exemptions, the Razor gap, and why it uses Roslyn. The backlog story gets status `Done` and notes with the decisions, without naming the spec or plan.
- [ ] Run `dotnet csharpier check .`, the license check, both test commands, and the inspection gate. Expected: no findings.
- [ ] Commit: `test: Check the member order`.
