---
paths: "src/**/*.cs, src/**/*.razor"
globs:
  - "src/**/*.cs"
  - "src/**/*.razor"
---

# C# style rules

The owner's house style. Applies together with `csharp.md` (language features); when both cover a topic, the newer language feature wins unless this file says otherwise.

## Expected errors are values ([ADR-0013](../../docs/architecture/decisions/0013-expected-errors-as-unions.md))

- Model an expected failure (not found, invalid input, conflict, forbidden, expired) as a return value. Never throw and catch exceptions for it. Do not use `OneOf` or other result libraries: use `union`.
- Shared error records live in `GameOver.BuildingBlocks.Contracts`, namespace `GameOver.BuildingBlocks.Contracts.Errors` (`src/server/building-blocks`), so module `Contracts` interfaces can return them: `NotFoundError`, `ValidationError(IReadOnlyList<string> Errors)`, `ConflictError`, `ForbiddenError`. Add operation-specific errors as `sealed record` next to the operation. Every error type implements the `IError` marker interface and ends with `Error`, which also avoids clashes with `Microsoft.AspNetCore.Http.HttpResults.NotFound` and `Conflict`.
- Exception: error records of the panel host (`GameOver.Web.Host`) do not implement `IError`, because the host references no server project (ADR-0013, ADR-0016). They still end with `Error` and are listed in a union.
- One `union` per operation, listing exactly the success type and the errors it can return. The union has the same accessibility as the interface that returns it:
  ```csharp
  public union PairDeviceResult(DeviceModel, NotFoundError, CodeExpiredError, FamilyFullError);

  public async Task<PairDeviceResult> PairDevice(PairDeviceRequest request, CancellationToken cancellationToken)
  {
      var code = await _pairingCodes.Find(request.Code, cancellationToken);
      if (code is null)
          return new NotFoundError();
      ...
  }
  ```
- An operation with no success value still returns a union: add a small `sealed record` that names the outcome (`ClientVersionsReplaced`) and list it with the errors (`union ReportClientOutcome(ClientVersionsReplaced, ValidationError)`). Never return `TError?` with `null` meaning success. Exception: a `private` validation helper may return `TError?` with `null` meaning valid, when its only caller returns the error at once. Every other operation that can fail returns a union.
- Propagate with an early return, not with nested `switch`: `if (familyResult is NotFoundError notFound) return notFound;`.
- Translate errors to HTTP only in the endpoint, with an exhaustive `switch` expression. Add a `null` arm for the default (empty) union value, never `_`:
  ```csharp
  return result switch
  {
      DeviceModel device => TypedResults.Ok(DeviceMapper.ToResponse(device)),
      NotFoundError => TypedResults.NotFound(),
      CodeExpiredError or FamilyFullError => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict),
      null => throw new UnreachableException(),
  };
  ```
- Exceptions are for programmer errors (`ArgumentNullException.ThrowIfNull`), broken invariants, and infrastructure failures. Services do not `catch (Exception)`; the global exception handler logs and returns 500. Catch a specific exception only to turn it into an expected error (for example a unique-key violation into `ConflictError`).
- Never swallow an exception silently. A `catch` that neither rethrows nor logs is allowed only for an expected exception narrowed by type and a `when` filter (for example `catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)` on shutdown), with a comment saying why nothing is lost. Otherwise log it.

## Structure

- Implementations are `internal` and sit in the same folder as their interface. The interface has the same accessibility as the implementation; it is `public` only when it is part of the module's public surface (`Contracts`, see `backend.md`) or used by another layer of the same module (ADR-0014). Exception: Mediator handlers are `public sealed` (ADR-0014).
- Every non-static class resolved from DI that is not a data type (model, DTO, record, options class) implements an interface: its own, or a framework interface it exists to fulfil (`IValidateOptions<T>`, `IHttpClientLogger`, a Mediator handler interface). Register it as that interface (`services.AddSingleton<IZitadelClient, ZitadelClient>()`, also for keyed services) and inject the interface, never the implementation: a constructor parameter, `[FromKeyedServices]` parameter, or `GetRequiredService<T>` call never names a concrete service class (owner decision). Exception: types a framework resolves by their concrete type (`DbContext`, a `DelegatingHandler` for `AddHttpMessageHandler<T>`, a `JwtBearerEvents` subclass set through `EventsType`, an `IHttpClientLogger` for `AddLogger<T>`, an EF Core interceptor passed to `AddInterceptors`); only `Bootstrap` code may name them.
- Never create an object with behavior with `new` inside another class (owner decision). Inject it through its interface. When it needs run-time values or one instance per item, inject a factory whose method returns the interface (`ISessionAgentFactory.Create(sessionId)` returns `ISessionAgent`). Only `Bootstrap` code, a factory, and an adapter whose port method hands out the object (`IAgentProcesses.Start` gives an `IAgentProcess`) call the constructor. `new` stays normal for data types (models, DTOs, records, options, errors), exceptions, .NET types (`CancellationTokenSource`), and in tests.
- Never make a type or member more visible only for tests. Give the test project access with `<InternalsVisibleTo Include="<TestAssembly>" />` in the production project file (owner decision).
- Folders and namespaces follow the domain (`Devices/Pairing`), not the technical layer. DTOs go into a `Models` subfolder.
- Each project registers its services explicitly in `Bootstrap/<Project>Bootstrap.cs` through one entry point declared in an `extension(IServiceCollection services)` block, for example `services.AddDevices()`. No assembly scanning.
- No direct infrastructure calls ([ADR-0014](../../docs/architecture/decisions/0014-clean-architecture-modules.md), Infrastructure calls): file system, registry, processes, network, environment, clock, data protection, Windows identity, P/Invoke. Define a narrow port in `Application`, implement it with an adapter in `Infrastructure`, and keep decisions out of the adapter. Register the adapter in the DI container and take the port through the constructor; a static factory such as `StartupAdapters` is only for code that runs before the container exists. Every P/Invoke needs a port, even a single call that no test replaces: name the port after the capability and declare the native function `private` inside the adapter, never in a shared `NativeMethods` class. Never put `File`, `Directory`, `Environment`, or similar static calls into logic. Only C# scripts outside `src/` and tests may call them directly.
- No reflection (`MakeGenericType`, `MakeGenericMethod`, `Activator.CreateInstance`, `GetMethod`/`GetProperty` plus `Invoke`, `dynamic`, runtime type scanning) when a typed alternative exists: generics, a typed registration helper (for example `services.AddDomainEventHandler<TEvent, THandler>()`), keyed services, or a source generator. Framework internals (DI, EF Core, ASP.NET Core) are exempt. If reflection is unavoidable, keep it in one place and state the reason in a comment.

## Types and members

- Data (DTOs, models, errors, events): `record`, positional when short.
- A property that must be set on creation, with a `set` or `init` as visible as its type, is `required`. Never give it a placeholder default (`= string.Empty`, `= null!`, `= default!`): the compiler then cannot report a missing value. A meaningful default (`Port = 1025`) stays a default. The rule does not apply when the setter is less visible than the type: `required` does not compile there (CS9032). Configuration binding and reflection ignore `required`, so options still validate the value at startup.
- Services: explicit `private readonly` fields assigned in a constructor. Do not use primary constructors for services or other classes with dependencies.
- Member order: constants, then every field (`static readonly` included), constructors, public members, private members (private properties included), nested types. This also applies to test classes.
- In this order, "public" means every member that is not `private`: `internal`, `protected`, explicit interface implementations, finalizers, and `extension` blocks too, in any order among themselves. Events without accessors (`public event EventHandler? Changed;`) are fields. The members inside an `extension` block follow the same order.
- The architecture test `MemberOrderViolations` checks the order in `.cs` files (ADR-0014, Enforcement); check `@code` blocks in `.razor` files yourself. Never mark the groups with comments or `#region` (owner decision).
- Before moving a field with an initializer above a property, check that the initializer does not read that property: initializers run in source order, so it would read `null`.
- P/Invoke declarations are private members: place them after the other private methods and before nested types, native structs included.

## Methods

- Size: aim for 10 lines between the braces of a method (after CSharpier), usually no more than 15. A small overrun (a few lines, rarely more) is acceptable when splitting would hurt readability (owner decision). Applies to tests too; move long test data into builders. Exceptions, each with a reason in review: a `switch` expression that is a lookup table or one-line-per-case type dispatch, and a test with a long Arrange that a builder cannot shorten.
- Bootstrap methods and test helpers count too: once one passes 15 lines, move each group of registrations or settings into a private method named after the feature.
- Nesting: at most two nested `if` levels. Use guard clauses with early `return` or `continue`, and move an inner branch into a named helper.
- Split a long method by steps (find, validate, create, report), each a private method named after what it does. A method that reads as a list of steps is the goal; splitting at an arbitrary line is not.
- Long messages and error objects come from small factory methods (`UnknownToken(name)`, `ValueProblem.WrongType(expected)`), so the flow method stays one line per step. This also keeps CSharpier from wrapping a single-line `if` body into a multiline one that needs braces.
- In a method with `try`/`catch`, a log call that spans several lines goes into its own `Log<What>` method, so the `catch` block stays one or two lines.
- A helper returns its result instead of filling a collection passed in. When it can fail, return a `union` of the value and the problem (`union TokenValueResult(TokenValue, ValueProblem)`); only the top-level method collects problems.
- Never return a placeholder (always `null`, always `false`) only to fit a `switch` expression arm or an expression body. If a branch produces nothing, use `if (result is SomeError error) { ...; return; }` or a statement. This does not apply to branching over every case of a `union` or `closed` hierarchy: there the `switch` expression picks an `Action` (see `csharp.md`, C# 15), so the compiler still checks that every case is handled.
- No Boolean parameters that select behavior (`Refusal(pair: true, deactivate: false)`); use an enum or separate methods.
- Performance wins over these limits only when the cost of splitting is measurable: do not allocate in a hot loop or add an extra pass over data just to shorten a method.

## Asynchronous calls

- I/O or waiting (file, network, database, process, stream, delay): call the asynchronous API when one exists (`File.ReadAllTextAsync`, `SaveChangesAsync`, `ToListAsync` on an `IQueryable`, `Task.Delay`, `Process.WaitForExitAsync`) and pass the `CancellationToken`. Not the synchronous counterpart.
- Never block on a task: no `.Result`, `.Wait()`, or `GetAwaiter().GetResult()`.
- Exception: code that cannot be asynchronous (constructors, `Dispose`, synchronous framework callbacks such as EF model configuration or options validation). Keep the synchronous call there.
- Tests and test helpers follow these rules too, architecture tests included.
- Do not wrap an `await` in parentheses to use a member of its result (`(await GetUser()).Name`, `(await Register()).Dispose()`). Assign the result to a local and use the local on the next line; for a disposable result use `using var`. This includes access through a cast or `!` (`(await Find())!.Id`); a cast or `!` alone with no member after it (`return (await Find())!;`) stays as it is.

## Comments

- Code says what it does; a comment never repeats it. Readers (people and AI agents) read the code.
- Write a comment only to say what the code cannot: why this solution was chosen when changing it would cause a bug (`// \z, not $: in .NET, $ also matches before a final newline.`), a contract or invariant set outside the code (public error codes, output order that snapshots depend on), or what a block does when that is hard to see from the code on one screen.
- No XML documentation on `private` or `internal` members and types. Document a `public` member only when its name and signature leave its behavior unclear (units, null meaning, side effects, thrown exceptions). Most do not need it.
- A "why" comment on a type or member is a plain `//` comment, not `/// <summary>`.
- A comment on a specification never lists its filter or sort order. It says only why a condition is needed or what the database does that the query does not show.
- A comment on an interface or its members never describes what an implementation does (what it throws, how it stores, how long it takes). Implementations differ; say it on the implementation, or nowhere.
- Before keeping a comment, delete it and reread the code: if the member name, the signature, or a linked ADR already tell the reader the same, leave it deleted.
- Before finishing, list every comment line the change adds (`git diff origin/main` filtered for added `//`, `#`, and `<!--`, plus new untracked files). Delete each one that restates a name, a signature, or an ADR.
- When a change adds or updates an ADR, compare every comment the change adds with that ADR and delete what the ADR already says. An interface added by the change has no comment unless it states something every implementation must do.
- A comment that moves with its code counts as added: compare it with the ADRs of that area and delete it when an ADR already says the same.
- A comment never names a backlog story or a planned change (`E03-F01-S01 may move it`). Put it in the story's notes in `docs/backlog/`.
- `// Arrange`, `// Act`, `// Assert` in tests stay (see Tests).
- The same applies to comments in MSBuild, YAML, and other configuration files.

## Naming

- Private fields `_camelCase`; constants PascalCase.
- DTO suffixes: `Model` (service layer), `Request` and `Response` (API).
- No `Async` suffix on methods returning `Task` or `ValueTask` (`GetCustomers`, not `GetCustomersAsync`). Keep the suffix only when overriding or implementing a framework member that has it (`ExecuteAsync`).
- `CancellationToken cancellationToken` is the last parameter of every asynchronous method and is passed to every call that accepts it.

## Constants

- Name a literal with a `const` (or a `static readonly` member for values that cannot be `const`, such as sets) when it is used in more than one place, or when it is part of a contract: file format property names, error codes, CLI options, configuration keys, header or claim names, limits that are both checked and reported.
- Place the constant at the narrowest level that covers every use: `private const` when one class uses it; on the type it describes when it is a property of that type (`FontWeightValue.Min`); an `internal static class` named after the concept (`ThemeFile`, `ShadowProperties`, `ThemeErrorCodes`) in the folder of the code that owns it when several classes of the project use it. `public` only when it is part of the public surface (see Structure).
- Group related constants in one static class. When code checks membership, expose the group as a read-only collection next to the constants (`GenericFontFamilies.All`), not as a copy in the consumer.
- Build derived text (usage strings, error messages, references) from the constants with interpolation, so it cannot drift from the values.
- Empty string: `string.Empty`, not `""`. Keep `""` only where a constant is required and `string.Empty` does not compile: attribute arguments (`[TestCase("")]`), `const` values, default parameter values, and patterns.
- A message fragment passed to an exception or factory (failure reasons, error texts) counts as a literal: when the same text appears twice in a class, it is a `private const`.
- Keep a literal when it is used once and its meaning is obvious at the call site: well-known vocabulary written by a single serializer (JSON Schema keywords, XAML element names), lookup tables in a `switch` expression, format strings, log message templates.
- Tests assert contract values (error codes, generated output, CLI arguments) with literals, not with the production constants, so a wrong constant fails a test.

## Logging

- Structured templates with named placeholders: `_logger.LogError(ex, "{OperationName} operation failed.", nameof(PairDevice));`. Never interpolate values into the message. Never log personal data.
- Call the `ILogger` extension methods (`LogInformation`, `LogError`, ...) directly. Do not hand-write `[LoggerMessage]` partial methods, and do not make a class `partial` for logging (owner decision).
- Every project that logs references `stbychkov.AutoLoggerMessage` with `PrivateAssets="analyzers;build;compile;contentfiles;native"`, never `all`: the package also contains a DLL that the generated code can need at run time, and `dotnet publish` leaves out packages with `all`. At compile time it turns each call into a `LoggerMessage` method through interceptors (no allocation when the level is off) and fails the build when placeholders and arguments do not match (SYSLIB1014). A missing reference shows up as CA1848 / CA1873 errors; add the reference, never suppress those rules. More than six arguments or generic arguments fall back to the plain call. Generated event IDs and names contain the call's line number, so do not filter logs by `EventId`. The generated types sit in foreign namespaces; the architecture tests exempt exactly them (ADR-0014, Enforcement).
- Exit if the generator breaks on a .NET upgrade or is abandoned: remove the package, then set CA1848 to `none` and CA1873 to `suggestion` in `.editorconfig` and drop the architecture test exemption (with an ADR-0014 update); call sites stay unchanged.

## Mapping

- Mapperly source-generated mappers (`[Mapper] internal static partial class DeviceMapper`). No AutoMapper or Mapster. Hand-written mapping only where Mapperly cannot express it.

## Tests

- NUnit, Shouldly for assertions, NSubstitute for test doubles, AutoFixture with `AutoNSubstituteCustomization` for test data. Testcontainers for integration tests against PostgreSQL.
- Test name: `Method_Outcome_WhenCondition`, all three parts required, for example `PairDevice_ReturnsNotFound_WhenCodeIsUnknown`. `Method` is the exact name of the tested member, or the action for endpoint tests (`PostParents`). Without a special condition, name the normal one (`WhenRequestIsValid`).
- For a test that checks a side effect of a call (logs, events, identical responses), `Method` is still the call (`PostParents_LogsNoLogin_...`), never the side effect (`Logs_...`, `Events_...`).
- Body sections marked with `// Arrange`, `// Act`, `// Assert` comments.
- One test has one act. The Assert section only reads state: a call that changes state after the first assertion belongs in a second test.
- When one call both acts and asserts (`Should.Throw`, the `CrossFamily` helpers), mark it `// Act and Assert`. Every other test keeps separate markers.
- `Should.Throw` and `Should.ThrowAsync` always stand under `// Act and Assert`, also when the returned exception is kept. Further assertions on the exception follow in the same section, without a second marker.
- Assert union results by case type: `result.Value.ShouldBeOfType<NotFoundError>();`.
- A value format that a fake or test issuer produces (subjects, IDs, claim shapes) is exposed by the fake as a member; tests never rebuild it.
- An integration fixture whose cases use fresh random IDs shares one host and database (`[OneTimeSetUp]`); create a database per test only when the test needs empty tables. A test that needs a different host goes into its own fixture.
- The same holds for a host without a database (`PanelTestHost`): share it with `[OneTimeSetUp]` unless a test changes the fake provider or API, or counts their requests.
- A test does not need empty tables when it can read its own rows by a fresh ID or subject: write the test helper to filter by them instead of asserting a single row in the table.
- Snapshot tests compare generated text with a committed expected file byte for byte; `UPDATE_SNAPSHOTS=1` rewrites the files, then review the diff. No snapshot library ([ADR-0009](../../docs/architecture/decisions/0009-design-tokens-theming.md)). Mark snapshot files `eol=lf` in `.gitattributes`.

## Inspections

- ReSharper inspections run through `src/tests/fitness/GameOver.QualityTests` ([ADR-0015](../../docs/architecture/decisions/0015-code-inspection.md)); warning and above fail it. Write code that does not trigger them instead of suppressing: namespace matches the folder, no `record class` (use `record`), no braces around a single-line body (`csharp_prefer_braces = when_multiline`), no `else if` chain that needs braces on one branch only (split into separate `if` statements), no unused accessors, ordinal comparers for string ordering.
- A justified exception is a single `// ReSharper disable once <Rule> : <reason>` comment. Do not add `resharper_*` or `dotnet_diagnostic` entries to `.editorconfig` to silence a finding without owner approval.

## Formatting

- CSharpier with `printWidth: 120` formats all C# files; never hand-format against it.
- Before finishing, format the files you changed. If `csharpier --version` works, use the global install: `csharpier format <paths>`. Otherwise run `dotnet tool restore` in `src/` (installs the version pinned in `src/.config/dotnet-tools.json`) and use `dotnet csharpier format <paths>`.
