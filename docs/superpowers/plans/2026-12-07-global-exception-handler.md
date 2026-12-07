# Global Exception Handler Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every unhandled exception in the API host becomes one structured error log record and a generic `500` `application/problem+json` response with a `traceId`, in every environment (story E01-F01-S06).

**Architecture:** One `IExceptionHandler` in the host (`GameOver.Host/ErrorHandling/`), registered with `AddExceptionHandler` and activated with `UseExceptionHandler`. It logs once and writes the body through `IProblemDetailsService`. Since .NET 10, `ExceptionHandlerMiddleware` suppresses its own error record when an `IExceptionHandler` returns `true` (default of `ExceptionHandlerOptions.SuppressDiagnosticsCallback`, per the XML docs in `Microsoft.AspNetCore.App.Ref/11.0.0`), so no options are set; a test proves it.

**Tech Stack:** ASP.NET Core 11 minimal APIs, `Microsoft.Extensions.Diagnostics.Testing` (`FakeLogCollector`), NUnit, Shouldly, NSubstitute, `WebApplicationFactory` (`GameOverFactory`).

**Spec:** the story in `docs/backlog/epics/E01-platform.md` (E01-F01-S06) plus the decisions agreed in chat on 2026-12-07, restated here:
- Handler lives in the host, not in `BuildingBlocks.Api`.
- Body: status `500`, framework default title and type, `traceId` extension. No exception type, message, or stack trace, in Testing, Development, and Production.
- Log: exactly one `Error` record per exception from the handler, exception attached, template with method, endpoint route pattern (never the raw path or query string), and `{TraceId}` equal to the body's `traceId`. EF Core's own error records are out of scope.
- Client disconnect (`OperationCanceledException` with `RequestAborted` cancelled): no `Error` record; at most `Debug`.
- Remove the `StatusOf` workaround in `RegistrationDatabase`; add a Production-environment variant of `RegistrationLoggingTests`.

## Global Constraints

- Read `.agents/rules/backend.md`, `csharp.md`, `csharp-style.md`, and `src/.editorconfig` before writing C#. Run all `dotnet` commands from `src/`.
- No new packages. No commits (owner decision for this story).
- Logging: `ILogger` extension calls with named placeholders; the host already references `stbychkov.AutoLoggerMessage`. No personal data in logs.
- Implementations `internal sealed`; services use explicit constructors with `private readonly` fields, not primary constructors. No `Async` suffix except the framework member `TryHandleAsync`.
- Tests: `Method_Outcome_WhenCondition` names, `// Arrange`, `// Act`, `// Assert`; literals for contract values (`500`, `application/problem+json`, `traceId`).
- Done means: `dotnet csharpier check .` clean, `dotnet build server.slnf` clean, `dotnet test --solution server.slnf` green, architecture tests green, inspection gate green, `server/host/openapi/gameover-api-v1.json` unchanged by the build.

## Review Focus

- Client sends `Accept: text/html` only: the default problem details writer declines to write, so the response must still be `500` with no exception text (test in Task 1).
- Exception thrown before an endpoint matched or after the endpoint was cleared: the route placeholder must not crash the handler. The endpoint comes from `IExceptionHandlerFeature.Endpoint`, because the middleware clears `HttpContext` endpoint and route values before calling handlers; a null endpoint logs a null route (covered by reading the feature, no extra test).
- Exception message carrying personal data (Npgsql unique violation detail with an email): the attached exception is logged; Npgsql redacts `Detail` by default. Covered by the Production variant of the registration logging test (Task 3).
- Development environment: `WebApplication` adds the developer exception page outside our handler; our handler must handle the exception first so the page never renders (test in Task 1).
- Response already started when the exception is thrown: the framework cannot call the handler and logs on its own. Not tested; no endpoint streams today.

---

### Task 1: Unhandled exception handler

**Files:**
- Create: `src/server/host/GameOver.Host/ErrorHandling/UnhandledExceptionHandler.cs`
- Modify: `src/server/host/GameOver.Host/Bootstrap/HostBootstrap.cs` (register handler in `AddGameOverHost`)
- Modify: `src/server/host/GameOver.Host/Program.cs` (`app.UseExceptionHandler();` before `app.MapGameOverEndpoints();`)
- Create: `src/tests/integration/GameOver.Host.IntegrationTests/ErrorHandling/UnhandledExceptionTests.cs`
- Create (if Task 2 also needs it): `src/tests/integration/GameOver.Host.IntegrationTests/ErrorHandling/ThrowingMediator.cs`, a test helper that builds a `GameOverFactory` whose `IMediator` is an NSubstitute substitute with a configurable `Send` behavior for `RegisterParentCommand`, plus fake logging at `LogLevel.Trace` (same setup as `RegistrationLoggingTests.CreateFactory`).

**Interfaces:**
- Produces: `internal sealed class UnhandledExceptionHandler : IExceptionHandler` with constructor `(ILogger<UnhandledExceptionHandler> logger, IProblemDetailsService problemDetails)` and `ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)`.
- Produces (tests): a factory helper `ThrowingMediator.CreateFactory(string environmentName, Func<CallInfo, ValueTask<RegisterParentResult>> send)` returning `GameOverFactory`; tests post a valid body to `/api/v1/registrations` so the fake `Send` runs. Connection string: `PostgresFixture.ConnectionString` (no database access happens; the substitute replaces the mediator).

- [ ] **Step 1: Write the failing tests** in `UnhandledExceptionTests` (fake `Send` throws `new InvalidOperationException(Sentinel)` with `const string Sentinel = "sentinel-7f3c"`):
  - `Register_Returns500ProblemWithoutExceptionDetails_WhenEndpointThrows` with `[TestCase("Testing")]`, `[TestCase("Development")]`, `[TestCase("Production")]`: status `500`; `Content-Type` media type `application/problem+json`; body parses as JSON with `status` = `500` and a non-empty string `traceId`; body text contains neither `Sentinel`, `"InvalidOperationException"`, nor `" at "`.
  - `Register_LogsOneErrorWithTraceId_WhenEndpointThrows`: across all captured records exactly one has `Level >= LogLevel.Error`; its `Category` is `GameOver.Host.ErrorHandling.UnhandledExceptionHandler`; its `Exception` message is `Sentinel`; its structured state has `TraceId` equal to the body's `traceId`, `Method` = `POST`, `Route` = `/api/v1/registrations`; no record of category `Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware` has level `Error`.
  - `Register_Returns500WithoutExceptionDetails_WhenClientAcceptsOnlyHtml`: request with `Accept: text/html`; status `500`; body text does not contain `Sentinel`.

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~UnhandledExceptionTests"`
Expected: FAIL. Without a handler, `TestServer` rethrows `InvalidOperationException` to the client.

- [ ] **Step 3: Implement `UnhandledExceptionHandler.TryHandleAsync`**

  - Trace ID: `Activity.Current?.Id ?? httpContext.TraceIdentifier` (the same source the framework's problem details use), computed once and used for both log and body.
  - Route: `(httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint as RouteEndpoint)?.RoutePattern.RawText`.
  - Log: `_logger.LogError(exception, "Unhandled exception in {Method} {Route}, trace {TraceId}", method, route, traceId)`.
  - Body: set `Response.StatusCode = 500`, then `await _problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = new ProblemDetails { Status = 500, Extensions = { ["traceId"] = traceId } } })`. Do not pass `Exception` to the context. Return `true` whether or not the writer wrote (an `Accept` mismatch leaves an empty `500`).
  - Register with `services.AddExceptionHandler<UnhandledExceptionHandler>()` next to `services.AddProblemDetails()`.

- [ ] **Step 4: Run tests to verify they pass**

Run: the Step 2 command.
Expected: PASS, all five test cases. If the single-error assertion fails because of an `ExceptionHandlerMiddleware` error record, stop and report: the suppression default did not behave as documented.

### Task 2: Client disconnect is not an error

**Files:**
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/ErrorHandling/UnhandledExceptionTests.cs`
- Modify only if Step 2 fails: `src/server/host/GameOver.Host/ErrorHandling/UnhandledExceptionHandler.cs`

**Interfaces:**
- Consumes: `ThrowingMediator.CreateFactory` and `UnhandledExceptionHandler` from Task 1.

- [ ] **Step 1: Write the test** `Register_LogsNoError_WhenClientDisconnects`. The fake `Send` signals a `TaskCompletionSource` that it started, then awaits `Task.Delay(Timeout.Infinite, cancellationToken)` with the token passed to `Send` (the endpoint passes the request's token). The client sends with a `CancellationTokenSource`, waits for the signal, cancels, and expects `OperationCanceledException` (or `TaskCanceledException`) from the client call. The test then waits (20 s timeout, 20 ms polling) until `FakeLogCollector` holds a record of category `Microsoft.AspNetCore.Hosting.Diagnostics` whose message starts with `Request finished`, so the server pipeline has completed. Assert: no record has `Level >= LogLevel.Error`.

- [ ] **Step 2: Run the test**

Run: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~Register_LogsNoError_WhenClientDisconnects"`
Expected: PASS if `ExceptionHandlerMiddleware` already treats an aborted request before calling handlers (unverified). If it FAILS because our handler logged an error, do Step 3; otherwise skip Step 3 (no code for a case the framework covers).

- [ ] **Step 3 (only if Step 2 failed): Add the guard** at the top of `TryHandleAsync`: when `exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested`, log `_logger.LogDebug("Request aborted by the client in {Method} {Route}, trace {TraceId}", ...)` and return `true` without writing a body. Re-run Step 2: PASS. Record in the story notes which branch applied.

### Task 3: Registration tests without the workaround, plus Production

**Files:**
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/RegistrationDatabase.cs:79-93`
- Modify: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/RegistrationLoggingTests.cs`

**Interfaces:**
- Consumes: `GameOverFactory(string? connectionString, Action<IServiceCollection>? configureServices, IReadOnlyDictionary<string, string?>? settings, string environmentName)`.

- [ ] **Step 1: Remove the workaround.** `StatusOf` becomes a plain `using var response = await post; return response.StatusCode;` (drop the comment, the `DbUpdateException` catch, and now-unused usings). The race now gets a real `500` from the handler.

- [ ] **Step 2: Add the Production variant.** Turn `Register_LogsNeitherEmailNorPassword_WhenRequestsSucceedAndFail` into a `[TestCase("Testing")]` / `[TestCase("Production")]` test taking `string environmentName`, and pass it through `CreateFactory` to `GameOverFactory`. Keep every existing assertion, including `raced.ShouldContain(HttpStatusCode.InternalServerError)`.

- [ ] **Step 3: Run the Identity tests**

Run: `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~GameOver.Host.IntegrationTests.Identity"`
Expected: PASS, both environment cases.

### Task 4: Docs and gates

**Files:**
- Modify: `docs/backlog/epics/E01-platform.md` (E01-F01-S06: `Status: Done`, notes)
- Modify: `docs/backlog/epics/E02-identity.md` (the "Gap, now story E01-F01-S06" note: append that the handler now answers the race with a `500` problem response)

- [ ] **Step 1: Story notes.** Add `Notes:` lines to E01-F01-S06: plan link; handler location and log template; that `ExceptionHandlerMiddleware` suppresses its own record by default (source: `ExceptionHandlerOptions.SuppressDiagnosticsCallback` docs); which Task 2 branch applied; the `Accept: text/html` behavior (empty `500`); EF Core error records out of scope (owner decision); `traceId` in the body (owner decision). Keep the existing found-in note.

- [ ] **Step 2: Format, build, and test**

Run, from `src/`: `dotnet csharpier format .`, then `dotnet csharpier check .`, `dotnet build server.slnf`, `dotnet test --solution server.slnf`, `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`.
Expected: no formatting changes on check, no warnings, all tests pass. `git status` shows no change to `server/host/openapi/gameover-api-v1.json`.

- [ ] **Step 3: Inspection gate**

Run: `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`
Expected: PASS with no warnings or errors.
