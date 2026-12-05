---
paths: "src/**/*.cs, src/**/*.razor, tests/**/*.cs"
---

# C# style rules

The owner's house style. Applies together with `csharp.md` (language features); when both cover a topic, the newer language feature wins unless this file says otherwise.

## Expected errors are values ([ADR-0013](../../docs/architecture/decisions/0013-expected-errors-as-unions.md))

- Model an expected failure (not found, invalid input, conflict, forbidden, expired) as a return value. Never throw and catch exceptions for it. Do not use `OneOf` or other result libraries: use `union`.
- Shared error records live in `GameOver.BuildingBlocks.Domain` (`src/Server/BuildingBlocks`): `NotFoundError`, `ValidationError(IReadOnlyList<string> Errors)`, `ConflictError`, `ForbiddenError`. Add operation-specific errors as `sealed record` next to the operation. Every error type implements the `IError` marker interface and ends with `Error`, which also avoids clashes with `Microsoft.AspNetCore.Http.HttpResults.NotFound` and `Conflict`.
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

## Structure

- Implementations are `internal` and sit in the same folder as their interface. The interface has the same accessibility as the implementation; it is `public` only when it is part of the module's public surface (`Contracts`, see `backend.md`) or used by another layer of the same module (ADR-0014). Exception: Mediator handlers are `public sealed` (ADR-0014).
- Folders and namespaces follow the domain (`Devices/Pairing`), not the technical layer. DTOs go into a `Models` subfolder.
- Each project registers its services explicitly in `Bootstrap/<Project>Bootstrap.cs` through one entry point declared in an `extension(IServiceCollection services)` block, for example `services.AddDevices()`. No assembly scanning.
- No reflection (`MakeGenericType`, `MakeGenericMethod`, `Activator.CreateInstance`, `GetMethod`/`GetProperty` plus `Invoke`, `dynamic`, runtime type scanning) when a typed alternative exists: generics, a typed registration helper (for example `services.AddDomainEventHandler<TEvent, THandler>()`), keyed services, or a source generator. Framework internals (DI, EF Core, ASP.NET Core) are exempt. If reflection is unavoidable, keep it in one place and state the reason in a comment.

## Types and members

- Data (DTOs, models, errors, events): `record`, positional when short.
- Services: explicit `private readonly` fields assigned in a constructor. Do not use primary constructors for services or other classes with dependencies.
- Member order: fields, constants, constructor, public members, private members.

## Naming

- Private fields `_camelCase`; constants PascalCase.
- DTO suffixes: `Model` (service layer), `Request` and `Response` (API).
- No `Async` suffix on methods returning `Task` or `ValueTask` (`GetCustomers`, not `GetCustomersAsync`). Keep the suffix only when overriding or implementing a framework member that has it (`ExecuteAsync`).
- `CancellationToken cancellationToken` is the last parameter of every asynchronous method and is passed to every call that accepts it.

## Logging

- Structured templates with named placeholders: `_logger.LogError(ex, "{OperationName} operation failed.", nameof(PairDevice));`. Never interpolate values into the message. Never log personal data.
- Call the `ILogger` extension methods (`LogInformation`, `LogError`, ...) directly. Do not hand-write `[LoggerMessage]` partial methods, and do not make a class `partial` for logging (owner decision).
- Every project that logs references `stbychkov.AutoLoggerMessage` with `PrivateAssets="all"`. At compile time it turns each call into a `LoggerMessage` method through interceptors (no allocation when the level is off) and fails the build when placeholders and arguments do not match (SYSLIB1014). A missing reference shows up as CA1848 / CA1873 errors; add the reference, never suppress those rules. More than six arguments or generic arguments fall back to the plain call. Generated event IDs and names contain the call's line number, so do not filter logs by `EventId`. The generated types sit in foreign namespaces; the architecture tests exempt exactly them (ADR-0014, Enforcement).
- Exit if the generator breaks on a .NET upgrade or is abandoned: remove the package, then set CA1848 to `none` and CA1873 to `suggestion` in `.editorconfig` and drop the architecture test exemption (with an ADR-0014 update); call sites stay unchanged.

## Mapping

- Mapperly source-generated mappers (`[Mapper] internal static partial class DeviceMapper`). No AutoMapper or Mapster. Hand-written mapping only where Mapperly cannot express it.

## Tests

- NUnit, Shouldly for assertions, NSubstitute for test doubles, AutoFixture with `AutoNSubstituteCustomization` for test data. Testcontainers for integration tests against PostgreSQL.
- Test name: `Method_Outcome_WhenCondition`, for example `PairDevice_ReturnsNotFound_WhenCodeIsUnknown`.
- Body sections marked with `// Arrange`, `// Act`, `// Assert` comments.
- Assert union results by case type: `result.Value.ShouldBeOfType<NotFoundError>();`.
- Snapshot tests compare generated text with a committed expected file byte for byte; `UPDATE_SNAPSHOTS=1` rewrites the files, then review the diff. No snapshot library ([ADR-0009](../../docs/architecture/decisions/0009-design-tokens-theming.md)). Mark snapshot files `eol=lf` in `.gitattributes`.

## Inspections

- ReSharper inspections run through `tests/GameOver.QualityTests` ([ADR-0015](../../docs/architecture/decisions/0015-code-inspection.md)); warning and above fail it. Write code that does not trigger them instead of suppressing: namespace matches the folder, no `record class` (use `record`), no braces around a single-line body (`csharp_prefer_braces = when_multiline`), no `else if` chain that needs braces on one branch only (split into separate `if` statements), no unused accessors, ordinal comparers for string ordering.
- A justified exception is a single `// ReSharper disable once <Rule> : <reason>` comment. Do not add `resharper_*` or `dotnet_diagnostic` entries to `.editorconfig` to silence a finding without owner approval.

## Formatting

- CSharpier with `printWidth: 120` formats all C# files; never hand-format against it.
- Before finishing, format the files you changed. If `csharpier --version` works, use the global install: `csharpier format <paths>`. Otherwise run `dotnet tool restore` (installs the version pinned in `.config/dotnet-tools.json`) and use `dotnet csharpier format <paths>`.
