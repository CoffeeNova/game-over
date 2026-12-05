# Register with email and password (E02-F01-S01) design

## Intent

A parent creates an account with email and password. This is the first step of the M1 walking skeleton: email verification (E02-F01-S02), the OAuth server (E02-F05-S02), the sign-in pages (E02-F02-S01), and family creation (E03-F01-S01) build on the account created here.

It is also the first real endpoint of the backend. It sets the conventions that later endpoints follow: endpoint layout in a module `Api` project, input validation at the edge, translation of union results to HTTP, and how the Identity module reaches ASP.NET Core Identity through ports ([ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), Identity module).

## Goals

- `POST /api/v1/registrations` with `{ email, password }` creates an unverified parent account with ASP.NET Core Identity in the `identity` schema.
- Password rules (owner decision, changed from the story's "10 to 128, no composition rules"): length 8 to 128; a password shorter than 15 characters must contain at least one letter and one digit, from 15 characters on any combination is allowed (as GitHub does); not equal to the email; not on a list of common passwords.
- A duplicate email gets the same response as a new one, in content and in response time (no account enumeration), tested.
- The email is stored normalized and never written to logs (log assertion test).

## Non-goals

- Verification email and the verified flag flow (E02-F01-S02). The account is only created with `EmailConfirmed = false`.
- Breached-password check against an online source (M2, E02-F01). The local common-password list is a smaller, offline step.
- Rate limiting on registration (E02-F02-S02, M2), lockout (E02-F02-S01).
- Server-rendered registration page (E02-F02-S01), OpenIddict (E02-F05-S02).
- Invite codes (E14-F01) and privacy notice acceptance (E13-F01). Both will add optional request fields later, which is an additive change.
- Notifying the owner of an existing account that someone tried to register with their email. Candidate for E02-F01-S02, which introduces email sending.
- A global exception handler (see Logging).

## Anti-goals

- A response, status code, header, body, or response time that differs between a new and an existing email.
- The email (or any part of it) in a log record, including framework logs.
- Password rules that only the endpoint enforces: later flows (password reset, server-rendered pages) must get the same rules from the same place.

## Constraints

- [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md): `Application` must not use `Microsoft.AspNetCore.*` namespaces (architecture test). `UserManager`, `IdentityUser`, and `IPasswordValidator` live in `Microsoft.AspNetCore.Identity`, so they stay in `Infrastructure` behind interfaces defined in `Application`.
- [ADR-0017](../../architecture/decisions/0017-independent-web-panel.md): the endpoint is under `/api/v1`, so it is part of the committed OpenAPI document and can only change additively from now on.
- [ADR-0013](../../architecture/decisions/0013-expected-errors-as-unions.md): expected failures are union cases, translated to HTTP only in the endpoint.
- [backend.md](../../../.agents/rules/backend.md): validate input at the edge; configuration only through options from environment variables; inject `TimeProvider`; migrations are expand/contract; no personal data in logs.
- [ADR-0011](../../architecture/decisions/0011-license-agpl.md): everything shipped in an artifact must be on the license allowlist, including the common-password list. `Microsoft.AspNetCore.Identity.EntityFrameworkCore` is MIT.

## Approaches

Endpoint shape:

| Option | Trade-off | Outcome |
|---|---|---|
| A. JSON `POST /api/v1/registrations`, in OpenAPI | Testable now, usable by any client; permanent unauthenticated contract, while the planned registration UI is a server-rendered page on the API (ADR-0017) | Chosen by the owner: no form post when a JSON option is available |
| B. Form post outside `/api/v1`, used by the E02-F02-S01 page | No public contract; needs antiforgery and redirects, form-only | Rejected |
| C. Both | Two entry points to keep equivalent | Rejected |

Identity provider:

| Option | Trade-off | Outcome |
|---|---|---|
| ASP.NET Core Identity and OpenIddict ([ADR-0008](../../architecture/decisions/0008-identity-openiddict.md)) | We own password storage and security code; portable; spike confirmed all flows including a device as its own token subject | Kept by the owner |
| Microsoft Entra External ID | Less security code; Azure lock-in, passwords cannot be exported, device authorization is listed as not supported in external tenants ([supported features](https://learn.microsoft.com/en-us/entra/external-id/customers/concept-supported-features-customers), preview page; a [device code sample](https://learn.microsoft.com/en-us/samples/azure-samples/ms-identity-ciam-javascript-tutorial/ms-identity-ciam-javascript-tutorial-4-sign-in-device-code) contradicts it) | Rejected again |

Endpoint style:

| Option | Trade-off | Outcome |
|---|---|---|
| Minimal APIs | Recommended by Microsoft for new projects ([APIs overview](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/apis)); one endpoint per vertical slice; explicit registration without assembly scanning; `TypedResults` give OpenAPI response metadata; built-in validation targets them | Chosen; already stated in ADR-0014 |
| Controllers | Model binder and validator extensibility, application parts, OData: none needed; discovered by assembly scanning | Rejected; `backend.md` drops "or controllers" |

Edge validation:

| Option | Trade-off | Outcome |
|---|---|---|
| A. Built-in minimal API validation (`AddValidation()`, source generated, DataAnnotations on request records) | No new dependency; limits appear in OpenAPI; attributes on wire DTOs, cross-field rules need `IValidatableObject`; cross-assembly discovery not confirmed (see Risks) | Chosen by the owner |
| B. FluentValidation with an own endpoint filter | Clean DTOs, rich rules; new dependency, reflection or manual registration, limits not in OpenAPI | Rejected |
| C. Validation only in the handler | Simplest; invalid input reaches Mediator, against "validate at the edge" | Rejected |

Response time parity (OWASP: no "quick exit", approximately equal processing, plus throttling against enumeration at scale; [Authentication Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html#authentication-responses)):

| Option | Trade-off | Outcome |
|---|---|---|
| A. Hash on both paths only | Removes the large gap (one PBKDF2 hash); a new account still does an INSERT and commit, about one database round trip more | Rejected |
| B. Create the account in the background, answer `202` at once | Full parity; needs a queue with retries, which the project does not have | Rejected: disproportionate |
| C. Random delay | Adds noise, does not remove the difference; an attacker averages it away over more requests | Rejected |
| D. Hash on both paths plus a minimum response time | Both paths answer no earlier than a fixed floor, so the residual database difference is hidden while the work fits under the floor; the hash keeps the gap small when it does not | Chosen by the owner; floor configurable, disabled by default since 2026-12-06 until measured on Azure (E02-F01-S03) |

Password composition (compared: Google no composition, Apple letters and digits, GitHub letter and digit below 15 characters, Microsoft Entra ID three of four classes; none requires a special character):

| Option | Trade-off | Outcome |
|---|---|---|
| A. Letters, digits, and a special character always | No major provider does it; Microsoft notes such rules lead to predictable passwords (`Password1!`); unclear for Unicode | Rejected |
| B. Letter and digit below 15 characters, anything from 15 on (GitHub) | Stronger short passwords, passphrases still pass; a NIST deviation | Chosen by the owner |
| C. No composition rules (Google, NIST, OWASP) | Simplest, follows NIST; short all-letter passwords allowed | Rejected |

Implementation of the rules:

| Option | Trade-off | Outcome |
|---|---|---|
| Own `IPasswordValidator<ParentUser>` in C# | About thirty lines on Identity's extension point; counts code points; returns our codes; one place for every flow | Chosen |
| Regular expression | Counts UTF-16 units, cannot express the email and list checks, ReDoS risk on user input | Rejected |
| Third-party library | Dependency for a few rules; known libraries solve other problems (zxcvbn scores strength, Pwned Passwords is the M2 breached check) | Rejected |

## Design

### Request flow

1. Edge validation (built-in) checks shape only: `email` and `password` required, `email` has an email format (`[EmailAddress]`) and at most 254 characters, `password` at most 1024 characters (a payload cap, not the policy). Failure: `400` validation problem; the command is never sent.
2. The endpoint notes the start time from `TimeProvider` and sends `RegisterParentCommand(Email, Password)` through Mediator.
3. The handler (`Identity.Application`, slice `Registration/RegisterParent/`):
   1. Normalizes the email (see Normalization).
   2. Validates the password through the account port, which runs only Identity's password validators (never the user validators: Identity's `UserValidator` reports `DuplicateEmail` and `DuplicateUserName`, which would reveal an existing account). This runs for every request, before the existence check, so a weak password gets the same `400` whether or not the email exists. The email format is checked only at the edge.
   3. Checks whether an account with this normalized email exists.
   4. Existing account: computes a password hash and discards it, then returns `RegistrationAccepted`.
   5. New account: creates the user through the port (hash, `EmailConfirmed = false`), returns `RegistrationAccepted`.
4. `TransactionBehavior` commits the Identity unit of work for the success case (nothing to commit for a duplicate).
5. For `RegistrationAccepted`, the endpoint waits until the minimum response time has passed since the start (`Task.Delay` with the injected `TimeProvider`, no wait when already past it). The floor sits in the endpoint so that it covers the commit in `TransactionBehavior`. A `400` does not wait: it does not depend on whether the account exists.
6. The endpoint translates the result with an exhaustive `switch`:
   - `RegistrationAccepted` → `202 Accepted`, empty body, for both new and existing emails.
   - `PasswordRejectedError(IReadOnlyList<string> Codes)` → `400` validation problem with the codes under `password`.
   - `null` → `UnreachableException`.

`union RegisterParentResult(RegistrationAccepted, PasswordRejectedError);`

When `UserManager.CreateAsync` still fails (Identity's user validation after the edge check, or a race), the adapter throws `InvalidOperationException` with the Identity error codes only, never the email: it is not an expected error, and a dedicated `400` case would either be unreachable or reveal an existing account.

Error codes are part of the API contract and listed as constants (`csharp-style.md`, Constants): `PasswordTooShort`, `PasswordTooLong`, `PasswordNeedsLetterAndDigit`, `PasswordEqualsEmail`, `PasswordTooCommon`. Clients localize them; the API returns no human text for these errors. The built-in edge validation returns its own messages for shape errors; that is accepted, since a correct client never triggers them.

### Minimum response time

- Options class in `Identity.Api`, bound from environment variables (`Identity__Registration__MinimumResponseTime`), `MinimumResponseTime` default 0 (disabled), validated on start to be from 0 to 5 s.
- A useful floor must exceed the slowest normal new-registration path (hash, INSERT, commit) in the API image with its production CPU size. The local measurement did not support the planned 250 ms (see Decided during implementation); E02-F01-S03 measures the value on Azure.
- The wait is asynchronous and holds no thread.

### Password policy

- One `IPasswordValidator<ParentUser>` in `Identity.Infrastructure`, registered with Identity, so every later flow that sets a password (reset, server-rendered pages) gets the same rules.
- Length 8 to 128 counted in Unicode scalar values (`Rune`). No normalization of the password itself.
- Composition only for short passwords (owner decision, after comparing Google, Apple, GitHub, and Microsoft): fewer than 15 scalar values requires at least one letter (`Rune.IsLetter`, any script, so Cyrillic counts) and at least one decimal digit (`Rune.IsDigit`). From 15 on, no composition rule, so passphrases pass. No special-character requirement. The threshold 15 matches NIST's single-factor minimum and GitHub's rule ([GitHub Docs](https://docs.github.com/en/enterprise-cloud@latest/authentication/keeping-your-account-and-data-secure/creating-a-strong-password)).
- Not equal to the email: compared case-insensitively after trimming the password, against the normalized email.
- Not on the common-password list: a list of the most common passwords that are at least 8 characters long, shipped as an embedded resource of `Identity.Application` (see Decided during planning), loaded once into a case-insensitive `FrozenSet<string>`. Source: a published list under an ADR-0011 license (for example SecLists, MIT); the file keeps its source and license in a header line or a `NOTICE` entry. Size around 10,000 entries after filtering (builder's call, keep memory small).
- Identity's built-in rules are switched off: `RequireDigit`, `RequireLowercase`, `RequireUppercase`, `RequireNonAlphanumeric` false, `RequiredLength` 0 (our validator owns length), `RequiredUniqueChars` 1. This closes ADR-0008 gap 8.
- Deviations from NIST SP 800-63B-4 ([SP 800-63B-4](https://pages.nist.gov/800-63-4/sp800-63b.html#passwordver)), owner decisions for the closed beta, where MFA is optional: NIST treats single-factor passwords shorter than 15 characters as weak and allows 8 only with MFA; NIST also rules out composition requirements, while we require a letter and a digit below 15 characters. Mitigations: common-password list now, lockout (E02-F02-S01), breached-password check (M2), MFA required for public launch (E02-F08). Recorded in `security-and-privacy.md`.

### Normalization

- Email: trim, then lowercase with the invariant culture. Stored in `Email` and `UserName`. Identity's `NormalizedEmail` and `NormalizedUserName` keep their default upper-case normalization for lookups.
- `User.RequireUniqueEmail = true`; `User.AllowedUserNameCharacters` empty, so the user name accepts every character an email may contain.
- A unique index on `NormalizedEmail` (Identity's default index is not unique). Two concurrent registrations of the same new email: one gets a `500` from the unique violation. Accepted: it reveals nothing about existing accounts, which always take the duplicate path.

### Identity module structure

- `Identity.Infrastructure`:
  - `ParentUser : IdentityUser<Guid>`, ID from `Guid.CreateVersion7()`. Framework entity, not a domain aggregate (ADR-0014, Identity module).
  - `IdentityDbContext` derives from `IdentityUserContext<ParentUser, Guid>` (users, claims, logins, tokens; no roles, since roles are family-scoped and live in Families). Schema `identity` as today. OpenIddict adds its entities to the same context in E02-F05-S02.
  - `AddIdentityCore<ParentUser>()` with the options above and `AddEntityFrameworkStores<IdentityDbContext>()`; the user store has `AutoSaveChanges = false`, so the module's unit of work commits through `TransactionBehavior` like every other command.
  - Adapter implementing the `Application` port over `UserManager<ParentUser>` and `IPasswordHasher<ParentUser>`.
  - Password validator adapting `PasswordPolicy` from `Identity.Application` to Identity.
  - Migration `AddParentUsers`: Identity user tables and the unique email index. Additive only.
- `Identity.Application`: the slice (command, handler, result union, errors, models), the port interface, the email normalizer, error code constants.
- `Identity.Api`: the endpoint in `Registration/` mapped by `MapIdentityEndpoints()` under a `/api/v1` route group, anonymous; the minimum response time options.
- `Identity.Domain`: unchanged (empty).
- `GameOver.Shared.Contracts`: `RegisterParentRequest(string Email, string Password)` with DataAnnotations.
- Host: `AddValidation()`, `AddProblemDetails()` if needed for the validation problem shape, regenerated OpenAPI document committed.

### Logging

- No log call in this slice writes the email. `LoggingBehavior` logs only the request type name (confirmed by the builder check).
- The concurrent-duplicate `500` is logged by ASP.NET Core's default unhandled-exception logging; the host has no global exception handler yet, and adding one is not part of this story. The `PostgresException` does not carry the conflicting key value because Npgsql's `Include Error Detail` and `Log Parameters` default to `false` ([connection string parameters](https://www.npgsql.org/doc/connection-string-parameters.html)); the connection string must not enable them (documented in `docs/operations/local-development.md` next to the connection string).
- Integration test: a `FakeLogger` provider captures every record (all categories, all levels down to `Trace`) during a new registration, a duplicate, an invalid request, and the concurrent-duplicate race, and asserts that neither the email nor its normalized forms appear in any message, template argument, scope, or exception text.

### Docs

- Backlog: story acceptance criteria updated to the new password rules (owner decision), status, notes with decisions.
- [backend.md](../../../.agents/rules/backend.md): "minimal APIs under `/api/v1`" (drop "or controllers"); edge validation uses built-in minimal API validation.
- [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md): "Open points resolved in E02-F01-S01" with the Identity port pattern and the validation mechanism; Building blocks table if the validation filter ends up elsewhere than described.
- [ADR-0008](../../architecture/decisions/0008-identity-openiddict.md): gap 8 resolved.
- [security-and-privacy.md](../../architecture/security-and-privacy.md) section 4: password policy (8 to 128, letter and digit below 15, common-password list, the NIST deviations and their mitigations); enumeration protection on registration (same response, hash on both paths, minimum response time).
- [local-development.md](../../operations/local-development.md): the minimum response time variable; `Include Error Detail` and `Log Parameters` stay off.

## Verification

Unit tests (`GameOver.Identity.UnitTests`, port substituted):

- Handler returns `RegistrationAccepted` and creates the account when the email is new.
- Handler returns `RegistrationAccepted`, does not create, and hashes once when the email exists.
- Handler returns `PasswordRejectedError` before checking existence when the password is rejected (existence check not called).
- Password validator: 7 code points rejected, 8 accepted, 128 accepted, 129 rejected; a password of multi-unit characters counted by code points; 14 code points without a digit rejected, 14 with a letter and a digit accepted (Latin and Cyrillic letters), 15 letters only accepted, 15 digits only accepted unless listed; password equal to the email in another case rejected; a listed common password rejected in any letter case.
- Email normalizer: trims and lowercases.
- Minimum response time (`FakeTimeProvider`): a fast success completes only after the floor; a success slower than the floor does not wait; a `400` does not wait.

Integration tests (PostgreSQL in Testcontainers, the host through `WebApplicationFactory`):

- New email: `202`, empty body; the row exists with `EmailConfirmed = false`, `Email` normalized, a password hash that `UserManager.CheckPasswordAsync` accepts.
- Duplicate email (different case and surrounding spaces): status, headers relevant to clients (`Content-Type`, `Content-Length`), and body identical to the first registration; still one row.
- Short, long, letter-or-digit-missing, common, and equal-to-email passwords: `400` with the expected code under `password`, also when the email already exists.
- Missing fields, malformed email: `400`, no row.
- Log assertion test (see Logging).
- Concurrent duplicate registrations leave exactly one row.
- OpenAPI document test (existing) passes with the regenerated document.

Response time itself is not asserted in integration tests (flaky); the floor is covered by the unit test, and the first plan task records the measured path time.

Gates: architecture tests, inspection gate, CSharpier, license check.

## Risks for the builder to check first

1. **Built-in validation across assemblies.** The validation source generator runs in the compilation that calls `AddValidation()` and discovers endpoint parameter types there. Our endpoints are mapped in `GameOver.Identity.Api` and the DTO lives in `GameOver.Shared.Contracts`, while the host would call `AddValidation()`. Whether validation then runs is not confirmed (no official statement found). First task: a test that posts an invalid body and expects `400`. Hypothesis for a fix: call `AddValidation()` in each module `Api` bootstrap, or mark the DTO `[ValidatableType]`. If neither works, stop and bring options to the owner; do not switch libraries on your own.
2. **Path time against the 250 ms floor.** Measure the new-registration path in the API image (see Minimum response time).
3. **`AutoSaveChanges = false` with `UserManager.CreateAsync`.** Confirm the user is persisted only by the unit of work and that `CreateAsync` does not depend on a saved row.
4. **Equal responses.** Confirm `TypedResults.Accepted` without a location emits identical headers on both paths.

## Calls made by the agent

- Common-password list added to this story as the mitigation for the 8-character minimum (proposed with the 8-character option; the owner chose 8).
- Route `/api/v1/registrations`, `202 Accepted` with an empty body.
- Error codes instead of messages for policy errors; field-scoped validation problem.
- Shape caps: email 254 (RFC 5321 path limit), password 1024.
- `IdentityUserContext` without roles.
- `500` on the concurrent-duplicate race instead of special handling; no global exception handler in this story (the gap between `csharp-style.md`, which assumes one, and the host is noted in the story notes for a separate story).
- No email error case in the union: email format is an edge check only; Identity user validators never run before the existence check.
- User name equals the normalized email.
- The floor applies only to `202`, not to `400`.
- "Letter" means any Unicode letter, not only lower-case Latin as at GitHub, so Russian-speaking parents are not forced into Latin.
- Check order inside the validator and whether several codes are returned at once: all failing codes are returned together, so a client can show every problem in one round.

## Decided during planning

- The password rules live in `Identity.Application` as a pure `PasswordPolicy` (with the common-password list as its embedded resource), so they are unit-tested without Infrastructure. The `IPasswordValidator<ParentUser>` in `Identity.Infrastructure` only adapts it to Identity, so every Identity flow still applies the same rules. The handler calls the policy directly; the account port has no validation method.
- The path-time measurement needs the working endpoint, so it runs right after the endpoint task, before the docs task, not first. The API runs with 0.25 vCPU in Azure (cost model), which may stretch one PBKDF2 hash close to or above 250 ms; the measurement uses `docker run --cpus=0.25`.
- Endpoint and logging integration tests live in `GameOver.Host.IntegrationTests` (it already has `WebApplicationFactory`, the PostgreSQL fixture, and `Microsoft.Extensions.Diagnostics.Testing`). The floor is checked there as a lower bound (deterministic), not with `FakeTimeProvider`.

## Left to the builder

- Exact names of the port and its methods, and of the options section.
- Which common-password list and its exact size, within the license and memory constraints above.
- Whether `AddProblemDetails()` is needed for the validation problem shape.
- Test fixture layout in `GameOver.Identity.IntegrationTests` (it needs a reference to the host for `WebApplicationFactory`, or the tests live in `GameOver.Host.IntegrationTests`).

## Decided during implementation

Where this section differs from the text above, this section wins.

- **Minimum response time: default 0 (disabled), range 0 to 5 s** (owner decision, 2026-12-06). Local measurement, floor at 1 ms, 20 requests per path, median / p90 / maximum on WSL2 with an Intel i7-10610U (not Azure hardware): with `docker run --cpus=0.25` new email 532 / 789 / 820 ms, existing email 494 / 963 / 1277 ms; without a CPU limit 72 / 91 / 109 ms and 63 / 70 / 92 ms. The value is chosen by spike E02-F01-S03.
- **Residual risk:** until then response time can reveal whether an account exists. The hash on both paths narrows the gap but does not close it; no rate limiting exists today; E02-F02-S02 (M2) adds it to limit enumeration at scale. The goal and anti-goal about equal response time are therefore not met by default.
- **Edge validation:** `services.AddValidation()` in `AddIdentityModule()`, not in the host: the source generator covers only the assembly that calls it ([validation across assemblies](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/validation#register-validation-across-assemblies)). `[ValidatableType]` on the record in `GameOver.Shared.Contracts` failed with ASP0038. Every module that maps endpoints calls `AddValidation()` in its own bootstrap. The host calls `AddProblemDetails()` for `application/problem+json`.
- A `text/plain` body gets `415`, decided by the framework before binding ([parameter binding](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/parameter-binding)), independent of whether an account exists.
- `RegisterParentCommand` and `RegisterParentRequest` override `ToString()`, so neither password nor email is printed.
- `GameOver.Shared.Contracts` needed a per-file `#pragma warning disable CA1716` (`Shared` is a [Visual Basic keyword](https://learn.microsoft.com/en-us/dotnet/visual-basic/language-reference/keywords/), see [CA1716](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1716)). Owner decision: the rule is off for `src/Shared/**.cs` in `.editorconfig`; the pragma was removed.
- The Identity user store has `AutoSaveChanges = false` (`UnitOfWorkUserStore`), so every `UserManager` write is committed by the module's unit of work. Later flows, such as the sign-in lockout counters of E02-F02-S01, must save through it.
- The host has no global exception handler, although `csharp-style.md` assumes one. The concurrent-duplicate race returns `500` with default logging. A gap for a separate story.
- Common-password list: 10,000 entries from SecLists [`xato-net-10-million-passwords-100000.txt`](https://github.com/danielmiessler/SecLists/blob/66fffe1c4a2cd5318d6dd33259762717e9e2a09a/Passwords/Common-Credentials/xato-net-10-million-passwords-100000.txt) ([MIT](https://github.com/danielmiessler/SecLists/blob/66fffe1c4a2cd5318d6dd33259762717e9e2a09a/LICENSE)), recorded in [ADR-0011](../../architecture/decisions/0011-license-agpl.md).
