# e02-f02-s01 questions

## Q1. Approval for configuration dependencies
Status: answered | Blocking: yes
Context: plan task 1; spec sections "Project" and "Approvals and open items"; implement-story dependency approval rule
Question: The plan adds direct references to `Microsoft.Extensions.Configuration.EnvironmentVariables` and `Microsoft.Extensions.Configuration.UserSecrets`, but the spec records owner approval only for `Microsoft.Playwright`. Are both configuration dependencies approved?
Options: A) Approve both packages, subject to the license check. B) Revise the design to use already approved dependencies. Recommended: A, because both implement the specified configuration sources.
Answer: A. The owner approved both packages on 2026-12-16, subject to the CI `nuget-license` check. Record them in ADR-0011 next to Microsoft.Playwright (plan task 8). Spec updated.

## Q2. Settings error marker in a standalone project
Status: answered | Blocking: yes
Context: plan task 1; spec section "Project"; ADR-0013; `.agents/rules/csharp-style.md`
Question: `MissingSettingsError` is an operation-specific error, so the rules require it to implement `IError` from `GameOver.BuildingBlocks.Contracts`. The spec also forbids all product project references. Which rule applies to this test-only project?
Options: A) Permit this test-only error to omit `IError`. B) Permit a reference to the building-block contracts project. C) Revise the settings result design. Recommended: C, with a design that respects both the standalone project and the error rules.
Answer: C. No union and no error type. `E2ESettings` gets `static IReadOnlyList<string> FindMissingKeys(IConfiguration configuration)` (the keys from the plan's Global Constraints that have no value) and `static E2ESettings Read(IConfiguration configuration)`, which throws `InvalidOperationException` naming the missing keys when called with any missing: a caller that did not check first is a programmer error. `StackProbe` takes the configuration and calls `FindMissingKeys` first. `MissingSettingsError` and `E2ESettingsResult` are dropped. Plan tasks 1 and 5 updated.

## Q3. Failures after the stack probe
Status: answered | Blocking: yes
Context: plan task 5; spec section "Running"; `.agents/rules/csharp-style.md`
Question: Task 5 marks every setup failure as unavailable and therefore inconclusive, including discovery parsing, Chromium installation, and browser startup failures after both services are reachable. The spec only describes inconclusive results for missing settings or unreachable services, and the rules require infrastructure failures to be surfaced. Should failures after a successful probe fail the tests?
Options: A) Mark only missing settings and unreachable services inconclusive; fail setup for other errors. B) Treat specified additional failures as inconclusive and document why. Recommended: A, because it exposes broken setup rather than reporting a successful skipped run.
Answer: A. Only missing settings, an unreachable discovery endpoint, and an unreachable Mailpit give `Inconclusive`. Any failure after a successful probe (discovery parsing, Chromium install, browser start) propagates from `[OneTimeSetUp]` and fails the run. Plan task 5 updated.
