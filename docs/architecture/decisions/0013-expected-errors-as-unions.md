# ADR-0013: Expected errors as union return values

Status: Accepted

## Context

Every module returns expected failures: a pairing code expired, a family is full, a device is not found, a request is invalid. Throwing exceptions for them hides the possible outcomes from the method signature, makes control flow depend on catch blocks higher up. The owner's earlier projects returned `OneOf<T, Error>` from services and translated the error to an HTTP status only at the edge. C# 15 ([ADR-0012](0012-dotnet-11-csharp-15.md)) adds `union` types with exhaustive `switch` checking, which covers this need without a library ([union types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/union)).

## Decision

- Operations that can fail in an expected way return a `union` of the success type and the exact error types they can produce, for example `union PairDeviceResult(DeviceModel, NotFoundError, CodeExpiredError, FamilyFullError)`.
- Operations with no success value return a union too, with a small `sealed record` naming the outcome as the success type, for example `union ReportClientOutcome(ClientVersionsReplaced, ValidationError)`. They never return `TError?` with `null` meaning success: the outcome stays explicit, and adding an error later keeps exhaustive `switch` checking.
- Shared error records (`NotFoundError`, `ValidationError`, `ConflictError`, `ForbiddenError`) live in `GameOver.BuildingBlocks.Contracts` (namespace `GameOver.BuildingBlocks.Contracts.Errors`) and implement the `IError` marker interface, so module `Contracts` interfaces can return them too ([ADR-0014](0014-clean-architecture-modules.md), update of 2026-12-12); operation-specific errors are records next to the operation and implement `IError` too. Error type names end with `Error`. The error records of the panel host (`GameOver.Web.Host`) do not implement `IError`: it lives in a server project, which the host must not reference ([ADR-0016](0016-web-panel-bff.md)).
- Endpoints translate results to HTTP responses with an exhaustive `switch` expression. No other layer knows about HTTP status codes.
- Exceptions remain for programmer errors, broken invariants, and infrastructure failures, handled by the global exception handler.
- Rules for agents: [`.agents/rules/csharp-style.md`](../../../.agents/rules/csharp-style.md).

## Alternatives

- Exceptions for expected errors: outcomes are invisible in signatures; the compiler cannot check that callers handle them.
- `OneOf` library: same model as before, but adds a dependency and lacks language-level exhaustiveness and conversions now built into C# 15.
- One generic `Result<T>` with an error severity enum (the owner's earlier `ErrorKeg`): simpler signatures, but callers cannot see which errors are possible, and mapping to HTTP depends on a severity value instead of the error type.

## Consequences

- Every service signature documents its failure modes; adding a new error case produces compiler warnings at every unhandled `switch`.
- A default (empty) union value has null contents; endpoint switches include a `null` arm.
- More small types (one union per operation, error records).
