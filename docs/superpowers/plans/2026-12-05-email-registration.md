# Register with email and password (E02-F01-S01) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `POST /api/v1/registrations` creates an unverified parent account with ASP.NET Core Identity, with the agreed password policy and no account enumeration through content or timing.

**Architecture:** A Mediator command in `Identity.Application` (slice `Registration/RegisterParent/`) uses a pure `PasswordPolicy` and an account port `IParentAccounts`; `Identity.Infrastructure` implements the port over `UserManager<ParentUser>` with the user store's auto-save off, so `TransactionBehavior` commits. A minimal API endpoint in `Identity.Api` validates shape with built-in minimal API validation, enforces a minimum response time on `202`, and maps the union to HTTP.

**Tech Stack:** .NET 11 / C# 15, ASP.NET Core minimal APIs with `AddValidation()`, ASP.NET Core Identity (`Microsoft.AspNetCore.Identity.EntityFrameworkCore` 11.0.0, MIT), EF Core 11 + Npgsql, Mediator 3, NUnit 5, Shouldly, NSubstitute, Testcontainers.

**Spec:** [docs/superpowers/specs/2026-12-05-email-registration-design.md](../specs/2026-12-05-email-registration-design.md)

## Global Constraints

- Read before writing C#: `AGENTS.md`, `.agents/rules/backend.md`, `csharp.md`, `csharp-style.md`, `.editorconfig`. Format touched files with CSharpier (`dotnet csharpier format <paths>`).
- No commits (owner rule). Branch: `feature/e02-f01-s01-email-registration`.
- No em-dashes anywhere; no hard-wrapped Markdown paragraphs.
- Route `POST /api/v1/registrations`, body `{ email, password }`, anonymous.
- `202 Accepted`, empty body, identical for new and existing emails. `400` validation problem otherwise.
- Edge caps: `email` required, `[EmailAddress]`, max 254; `password` required, max 1024.
- Password policy: 8 to 128 Unicode scalar values; below 15 must contain a letter (`Rune.IsLetter`) and a decimal digit (`Rune.IsDigit`); not equal to the normalized email (case-insensitive, password trimmed for this comparison only); not on the common-password list (case-insensitive). All failing codes returned together.
- Error codes (contract, exact strings): `PasswordTooShort`, `PasswordTooLong`, `PasswordNeedsLetterAndDigit`, `PasswordEqualsEmail`, `PasswordTooCommon`. Tests assert literals, not the constants.
- Email normalization: `Trim()` then `ToLowerInvariant()`; stored as `Email` and `UserName`.
- Minimum response time: option `Identity:Registration:MinimumResponseTime` (env `Identity__Registration__MinimumResponseTime`), default `00:00:00.250`, must be greater than zero and at most 5 seconds; applies to `202` only.
- Never log the email. Npgsql `Include Error Detail` and `Log Parameters` stay off.
- New package versions only in `Directory.Packages.props`; licenses on the ADR-0011 allowlist.
- Architecture tests and the inspection gate must pass unchanged.

## Review Focus

- Malformed JSON, wrong content type, or empty body: expect `400`, never `500`. Test in Task 5.
- Plus-addressed or upper-case emails (`Parent+Kids@Example.COM `): accepted, stored as `parent+kids@example.com`. Test in Task 5.
- Password with leading or trailing spaces: accepted and stored as typed (only the email comparison trims); `CheckPasswordAsync` with the exact string succeeds. Test in Task 5.
- Email of 255 characters: `400`, no row. Test in Task 5.
- Emoji and other non-BMP characters in passwords count once each. Test in Task 3.

---

### Task 1: Request contract, endpoint skeleton, and edge validation across assemblies

Resolves spec risk 1 before anything else depends on it.

**Files:**
- Create: `src/Shared/Contracts/GameOver.Shared.Contracts/Identity/Registration/RegisterParentRequest.cs`
- Create: `src/Server/Modules/Identity/GameOver.Identity.Api/Registration/RegistrationEndpoints.cs`
- Modify: `src/Server/Modules/Identity/GameOver.Identity.Api/Bootstrap/IdentityModuleBootstrap.cs`
- Modify: `src/Server/Host/GameOver.Host/Bootstrap/HostBootstrap.cs` (`AddValidation()`, and `AddProblemDetails()` if the validation response needs it)
- Test: `tests/Server/Host/GameOver.Host.IntegrationTests/Identity/RegistrationValidationTests.cs`

**Interfaces:**
- Produces: `public sealed record RegisterParentRequest([property: Required, EmailAddress, MaxLength(254)] string Email, [property: Required, MaxLength(1024)] string Password);` in namespace `GameOver.Shared.Contracts.Identity.Registration` (use whichever attribute target the validation generator reads; confirm in Step 4).
- Produces: `internal static class RegistrationEndpoints` with an `extension(RouteGroupBuilder group)` member `MapRegistrationEndpoints()` mapping `POST /registrations`; `MapIdentityEndpoints()` creates the `/api/v1` group and calls it. For this task the handler returns `TypedResults.Accepted((string?)null)` without sending anything.

- [ ] **Step 1: Write the failing tests** in `RegistrationValidationTests` (use `GameOverFactory(PostgresFixture.ConnectionString)`, `client.PostAsJsonAsync("/api/v1/registrations", ...)`):
  - `Register_Returns400_WhenEmailIsMissing`: body `{ "password": "abcdefgh1" }` → `400`, problem `errors` has key `Email` or `email` (assert case-insensitively).
  - `Register_Returns400_WhenEmailIsMalformed`: `{ "email": "not-an-email", "password": "abcdefgh1" }` → `400`.
  - `Register_Returns400_WhenPasswordExceeds1024Characters`: `new string('a', 1025)` → `400`.
  - `Register_Returns202_WhenShapeIsValid`: `{ "email": "a@example.com", "password": "abcdefgh1" }` → `202`.
- [ ] **Step 2: Run** `dotnet test --project tests/Server/Host/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~RegistrationValidationTests"` (Docker running). Expected: FAIL (404).
- [ ] **Step 3: Implement** the record, the endpoint, the group, and `services.AddValidation()` in `AddGameOverHost`.
- [ ] **Step 4: Run the tests.** Expected: PASS. If the `400` tests get `202`, the generator did not see the module endpoint or the DTO. Try in this order: `[ValidatableType]` on the record; `services.AddValidation()` in `AddIdentityModule()` instead of the host. If neither works, stop and report to the owner with what you tried (spec, Risks 1). Record which variant worked; Task 7 writes it into ADR-0014 and `backend.md`.

### Task 2: Identity persistence: `ParentUser`, Identity Core, unique email index

**Files:**
- Modify: `Directory.Packages.props` (`Microsoft.AspNetCore.Identity.EntityFrameworkCore` 11.0.0)
- Modify: `src/Server/Modules/Identity/GameOver.Identity.Infrastructure/GameOver.Identity.Infrastructure.csproj`
- Create: `src/Server/Modules/Identity/GameOver.Identity.Infrastructure/Accounts/ParentUser.cs`
- Modify: `src/Server/Modules/Identity/GameOver.Identity.Infrastructure/Persistence/IdentityDbContext.cs`
- Modify: `src/Server/Modules/Identity/GameOver.Identity.Infrastructure/Bootstrap/IdentityInfrastructureBootstrap.cs`
- Create: migration `AddParentUsers` in `.../Persistence/Migrations/` (`dotnet ef migrations add AddParentUsers --project src/Server/Modules/Identity/GameOver.Identity.Infrastructure --startup-project src/Server/Host/GameOver.Host --context IdentityDbContext`, with `Database__ConnectionString` set as in `docs/operations/local-development.md`)
- Test: `tests/Server/Host/GameOver.Host.IntegrationTests/Identity/IdentitySchemaTests.cs`

**Interfaces:**
- Produces: `public sealed class ParentUser : IdentityUser<Guid>` whose constructor sets `Id = Guid.CreateVersion7()`.
- Produces: `IdentityDbContext : IdentityUserContext<ParentUser, Guid>` (fully qualify the base type; the class name clashes with Microsoft's `IdentityDbContext`), schema `identity`, unique index on `NormalizedEmail` (replace Identity's non-unique `EmailIndex`).
- Produces in `AddIdentityInfrastructure()`: `AddIdentityCore<ParentUser>` with `Password.RequireDigit/RequireLowercase/RequireUppercase/RequireNonAlphanumeric = false`, `RequiredLength = 0`, `RequiredUniqueChars = 1`, `User.RequireUniqueEmail = true`, `User.AllowedUserNameCharacters = ""`; `.AddEntityFrameworkStores<IdentityDbContext>()`; the user store registered so that `AutoSaveChanges = false`.

- [ ] **Step 1: Write the failing tests** in `IdentitySchemaTests` (fresh database via `DatabaseInspector.CreateDatabase`, then run every `IModuleMigrator` from a scope of `factory.Services`):
  - `Migrate_CreatesUsersTable_WhenIdentityModuleMigrates`: table `identity."AspNetUsers"` exists.
  - `Migrate_CreatesUniqueNormalizedEmailIndex_WhenIdentityModuleMigrates`: `pg_indexes` row for `AspNetUsers` whose definition contains `UNIQUE` and `"NormalizedEmail"`.
  - `CreateAsync_DoesNotPersist_UntilUnitOfWorkSaves`: in a scope, `UserManager<ParentUser>.CreateAsync(new ParentUser { Email = "x@example.com", UserName = "x@example.com" }, "abcdefgh1")` succeeds; a second connection counts 0 rows; after `GetRequiredKeyedService<IUnitOfWork>(IdentityModule.Key).SaveChanges(...)`, 1 row (spec Risk 3). Expose `UserManager` to the test through `factory.Services`; `ParentUser` is public.
- [ ] **Step 2: Run** the filter `IdentitySchemaTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the package reference, entity, context, registration, and migration. Check the generated migration is additive only (creates tables and indexes, drops nothing).
- [ ] **Step 4: Run** the filter, then the whole `GameOver.Host.IntegrationTests` project (migration tests list every module schema). Expected: PASS.
- [ ] **Step 5: Run** `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: PASS.

### Task 3: Password policy and common-password list

**Files:**
- Create: `src/Server/Modules/Identity/GameOver.Identity.Application/Accounts/Passwords/PasswordPolicy.cs`
- Create: `.../Accounts/Passwords/PasswordErrorCodes.cs`
- Create: `.../Accounts/Passwords/CommonPasswords.cs`
- Create: `.../Accounts/Passwords/common-passwords.txt` (embedded resource)
- Modify: `src/Server/Modules/Identity/GameOver.Identity.Application/GameOver.Identity.Application.csproj` (`EmbeddedResource`, `InternalsVisibleTo GameOver.Identity.UnitTests`)
- Create: `src/Server/Modules/Identity/GameOver.Identity.Infrastructure/Accounts/PolicyPasswordValidator.cs`
- Modify: `IdentityInfrastructureBootstrap.cs` (`.AddPasswordValidator<PolicyPasswordValidator>()`)
- Test: `tests/Server/Modules/Identity/GameOver.Identity.UnitTests/Accounts/Passwords/PasswordPolicyTests.cs`

**Interfaces:**
- Produces: `public static class PasswordErrorCodes` with the five `const string` codes (Global Constraints).
- Produces: `public static class PasswordPolicy` with `public const int MinLength = 8, MaxLength = 128, CompositionFreeLength = 15;` and `public static IReadOnlyList<string> Check(string password, string normalizedEmail)` returning all failing codes, empty when valid. The rules are independent: every failing rule adds its code.
- Produces: `internal static class CommonPasswords` with `public static bool Contains(string password)`, backed by a `FrozenSet<string>` with `StringComparer.OrdinalIgnoreCase`, loaded once from the embedded resource; lines starting with `#` are comments.
- Produces: `internal sealed class PolicyPasswordValidator : IPasswordValidator<ParentUser>` mapping each code to `IdentityError { Code = code }`, using `user.Email ?? ""` as the normalized email.

- [ ] **Step 1: Prepare the list.** Take a published list under an allowlisted license (SecLists, MIT, a "most common passwords" file). Keep entries with at least 8 scalar values, lower-case them, de-duplicate, keep at most 10,000 (most common first). First lines: `# Source: <URL>` and `# License: MIT, <copyright line>`. Confirm the list contains `password`, `12345678`, `qwerty123`.
- [ ] **Step 2: Write the failing tests** (`PasswordPolicyTests`, `TestCase` rows; email `parent@example.com`):
  - `Check_ReturnsTooShort_WhenSevenScalarValues`: `"abcdef1"` contains `"PasswordTooShort"`.
  - `Check_ReturnsEmpty_WhenEightScalarValuesWithLetterAndDigit`: `"zqxwvu7k"`.
  - `Check_ReturnsEmpty_When128ScalarValues` and `Check_ReturnsTooLong_When129ScalarValues` (letters plus one digit).
  - `Check_CountsScalarValues_WhenPasswordHasSurrogatePairs`: seven emoji plus `"a1"` is 9 scalar values, so not too short; `"😀😀😀1a"` is 5 and too short.
  - `Check_ReturnsNeedsLetterAndDigit_WhenFourteenLettersOnly`, `..._WhenFourteenDigitsOnly`.
  - `Check_ReturnsEmpty_WhenFourteenWithCyrillicLetterAndDigit`: `"парольдача2024"` (14 scalar values).
  - `Check_ReturnsEmpty_WhenFifteenLettersOnly`: `"correcthorsebat"`.
  - `Check_ReturnsEqualsEmail_WhenPasswordIsEmailInOtherCase`: `" Parent@Example.com "` contains `"PasswordEqualsEmail"`.
  - `Check_ReturnsTooCommon_WhenListedInAnyCase`: `"PASSWORD123"` (or another listed entry with a letter and digit) contains `"PasswordTooCommon"`.
  - `Check_ReturnsAllCodes_WhenSeveralRulesFail`: `"password"` with email `"password"` contains `PasswordNeedsLetterAndDigit`, `PasswordEqualsEmail`, `PasswordTooCommon`.
- [ ] **Step 3: Run** `dotnet test --project tests/Server/Modules/Identity/GameOver.Identity.UnitTests/GameOver.Identity.UnitTests.csproj`. Expected: FAIL (types missing).
- [ ] **Step 4: Implement** the policy, the list loader, the codes, and the Identity adapter; register the adapter. Iterate over `password.EnumerateRunes()` once for count, letter, and digit.
- [ ] **Step 5: Run** the unit tests. Expected: PASS.

### Task 4: Registration command and handler

**Files:**
- Create in `src/Server/Modules/Identity/GameOver.Identity.Application/`:
  - `Accounts/IParentAccounts.cs`
  - `Accounts/EmailNormalizer.cs`
  - `Registration/RegisterParent/RegisterParentCommand.cs`, `RegisterParentResult.cs`, `RegistrationAccepted.cs`, `PasswordRejectedError.cs`, `RegisterParentHandler.cs`
- Test: `tests/Server/Modules/Identity/GameOver.Identity.UnitTests/Registration/RegisterParentHandlerTests.cs`, `.../Accounts/EmailNormalizerTests.cs`

**Interfaces:**
- Consumes: `PasswordPolicy.Check` (Task 3).
- Produces: `public interface IParentAccounts { Task<bool> Exists(string normalizedEmail, CancellationToken cancellationToken); Task Create(string normalizedEmail, string password, CancellationToken cancellationToken); void HashAndDiscard(string password); }`
- Produces: `internal static class EmailNormalizer { public static string Normalize(string email); }`
- Produces: `public sealed record RegisterParentCommand(string Email, string Password) : ICommand<RegisterParentResult>;`, `public sealed record RegistrationAccepted;`, `public sealed record PasswordRejectedError(IReadOnlyList<string> Codes) : IError;`, `public union RegisterParentResult(RegistrationAccepted, PasswordRejectedError);`, `public sealed class RegisterParentHandler : ICommandHandler<RegisterParentCommand, RegisterParentResult>` with a constructor taking `IParentAccounts`.

- [ ] **Step 1: Write the failing tests** (NSubstitute for `IParentAccounts`):
  - `Normalize_TrimsAndLowercases_WhenEmailHasSpacesAndCapitals`: `" Parent+Kids@Example.COM "` → `"parent+kids@example.com"`.
  - `Handle_CreatesAccount_WhenEmailIsNew`: `Exists` false → result `RegistrationAccepted`; `Create("parent@example.com", "abcdefgh1", _)` received once; `HashAndDiscard` not received.
  - `Handle_HashesAndDoesNotCreate_WhenEmailExists`: `Exists` true → `RegistrationAccepted`; `HashAndDiscard("abcdefgh1")` received once; `Create` not received.
  - `Handle_ReturnsPasswordRejected_BeforeExistenceCheck_WhenPasswordViolatesPolicy`: password `"short"` → `PasswordRejectedError` with `"PasswordTooShort"`; `Exists` not received.
- [ ] **Step 2: Run** the unit tests. Expected: FAIL.
- [ ] **Step 3: Implement.** Handler order: normalize, policy check (early return on codes), exists, then `HashAndDiscard` or `Create`.
- [ ] **Step 4: Run** the unit tests. Expected: PASS.

### Task 5: Account adapter, endpoint wiring, minimum response time, end-to-end tests

**Files:**
- Create: `src/Server/Modules/Identity/GameOver.Identity.Infrastructure/Accounts/ParentAccounts.cs`
- Modify: `IdentityInfrastructureBootstrap.cs` (scoped `IParentAccounts`)
- Create: `src/Server/Modules/Identity/GameOver.Identity.Api/Registration/RegistrationOptions.cs`
- Modify: `RegistrationEndpoints.cs`, `IdentityModuleBootstrap.cs` (options binding and validation)
- Modify: `tests/Server/Host/GameOver.Host.IntegrationTests/GameOverFactory.cs` (optional extra settings)
- Modify: `src/Server/Host/openapi/gameover-api-v1.json` (regenerated by the host build)
- Test: `tests/Server/Host/GameOver.Host.IntegrationTests/Identity/RegistrationTests.cs`, `.../Identity/RegistrationLoggingTests.cs`, `.../Identity/RegistrationDatabase.cs` (helper: fresh database, migrations, row queries)

**Interfaces:**
- Consumes: Tasks 1 to 4.
- Produces: `internal sealed class ParentAccounts : IParentAccounts` over `UserManager<ParentUser>` (`FindByEmailAsync` for `Exists`; `CreateAsync(user, password)` with `Email = UserName = normalizedEmail`, `EmailConfirmed = false`; on failure throw `InvalidOperationException` listing only `IdentityError.Code` values) and `IPasswordHasher<ParentUser>` (`HashAndDiscard` hashes for a throwaway `ParentUser`).
- Produces: `public sealed class RegistrationOptions { public const string SectionName = "Identity:Registration"; public TimeSpan MinimumResponseTime { get; set; } = TimeSpan.FromMilliseconds(250); }`, bound with `BindConfiguration`, validated (`> 0` and `<= 5 s`) with `ValidateOnStart`.
- Produces: endpoint `Register(RegisterParentRequest request, IMediator mediator, TimeProvider timeProvider, IOptions<RegistrationOptions> options, CancellationToken cancellationToken)` returning `Task<Results<Accepted, ValidationProblem>>`: start timestamp, `Send`, exhaustive `switch` (`RegistrationAccepted` waits for the remainder of the floor then `TypedResults.Accepted((string?)null)`; `PasswordRejectedError` → `TypedResults.ValidationProblem` with key `password` and the codes; `null` → `UnreachableException`).
- Produces: `GameOverFactory(string? connectionString, Action<IServiceCollection>? configureServices = null, IReadOnlyDictionary<string, string?>? settings = null)`.

- [ ] **Step 1: Write the failing tests** in `RegistrationTests` (each test class gets a fresh migrated database):
  - `Register_Returns202AndStoresUnverifiedAccount_WhenEmailIsNew`: `202`, empty body; row with `Email = "parent+kids@example.com"` for input `" Parent+Kids@Example.COM "`, `EmailConfirmed = false`; `UserManager.CheckPasswordAsync` with `" abcdefgh1 "` (spaces kept) is true.
  - `Register_ReturnsIdenticalResponse_WhenEmailAlreadyExists`: register `parent@example.com`, then `" PARENT@example.com "`; status, `Content-Type`, `Content-Length`, and body bytes equal; one row.
  - `Register_Returns400WithCode_WhenPasswordViolatesPolicy` (`TestCase`: `"abcdef1"` → `PasswordTooShort`; `"abcdefghijklmn"` → `PasswordNeedsLetterAndDigit`; `"password123"` → `PasswordTooCommon`; the email itself → `PasswordEqualsEmail`), also with the email pre-registered; `errors["password"]` contains the code.
  - `Register_Returns400_WhenBodyIsMalformed` (`"{"`, `text/plain` content, empty body): `400`, no row.
  - `Register_Returns400_WhenEmailHas255Characters`: no row.
  - `Register_LeavesOneRow_WhenSameNewEmailRegistersConcurrently`: 5 parallel posts; exactly one row; every response is `202` or `500`.
  - `Register_TakesAtLeastMinimumResponseTime_WhenAccepted`: settings `Identity:Registration:MinimumResponseTime = 00:00:01`; new and duplicate both take `>= 1 s` (`Stopwatch`); a policy `400` takes `< 1 s`.
- [ ] **Step 2: Write the failing log test** in `RegistrationLoggingTests`: `configureServices` adds `AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddFakeLogging())`; run a new registration, a duplicate, a policy `400`, and the concurrent case; for every record in `FakeLogCollector.GetSnapshot()`, the message, every structured state value, and `Exception?.ToString()` do not contain `parent@example.com` or `PARENT@EXAMPLE.COM` (ordinal ignore case). Use a distinctive address such as `log-probe+x@example.com`.
- [ ] **Step 3: Run** the filter `Registration`. Expected: FAIL.
- [ ] **Step 4: Implement** the adapter, options, endpoint, and factory change.
- [ ] **Step 5: Run** the `Registration` tests, then all of `GameOver.Host.IntegrationTests`, including `OpenApiTests` after `dotnet build src/Server/Host/GameOver.Host` regenerates `gameover-api-v1.json`. Check the document shows the request schema with `maxLength` and the `202` and `400` responses. Expected: PASS.

### Task 6: Measure the new-registration path at production CPU

- [ ] **Step 1:** Build the API image (`docker build -f deploy/docker/api.Dockerfile -t gameover-api:measure .`), start dev PostgreSQL per `docs/operations/local-development.md`, run `migrate` with the image, then run the API with `--cpus=0.25 --memory=512m`, `Identity__Registration__MinimumResponseTime=00:00:00.001`.
- [ ] **Step 2:** Send 20 registrations with distinct new emails and 20 with an existing email; record `curl -w "%{time_total}"` per request after 3 warm-up requests.
- [ ] **Step 3:** Report median and maximum for both paths. If the new-path maximum is above 200 ms, stop and give the owner the numbers before changing the 250 ms default (spec, Minimum response time). Otherwise record the numbers for the story notes.

### Task 7: Documentation and gates

**Files:**
- Modify: `docs/backlog/epics/E02-identity.md` (E02-F01-S01: acceptance criterion "Password rules: length 8 to 128; below 15 characters at least one letter and one digit; not equal to the email; not on the common-password list" with a note that the owner changed it; status `Done`; notes with route, response time floor and Task 6 numbers, validation variant from Task 1, global exception handler gap)
- Modify: `.agents/rules/backend.md` (endpoint bullet: "Endpoints: minimal APIs under `/api/v1`"; edge validation with built-in minimal API validation and where `AddValidation()` is called)
- Modify: `docs/architecture/decisions/0014-clean-architecture-modules.md` (new "Open points resolved in E02-F01-S01": Identity port pattern with `ParentUser` in Infrastructure, `AutoSaveChanges = false`, validation mechanism)
- Modify: `docs/architecture/decisions/0008-identity-openiddict.md` (gap 8 resolved)
- Modify: `docs/architecture/security-and-privacy.md` section 4 (password policy, both NIST deviations with mitigations, enumeration protection: same response, hash on both paths, minimum response time, residual risk when the path exceeds the floor)
- Modify: `docs/operations/local-development.md` (`Identity__Registration__MinimumResponseTime`; keep `Include Error Detail` and `Log Parameters` off)
- Modify: the spec's "Decided during implementation" section if anything changed

- [ ] **Step 1:** Make the edits above.
- [ ] **Step 2:** Run `dotnet csharpier check .`. Expected: no differences.
- [ ] **Step 3:** Run `dotnet test --solution server.slnf`. Expected: PASS.
- [ ] **Step 4:** Run `dotnet test --project tests/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj`. Expected: PASS.
- [ ] **Step 5:** Run `dotnet test --project tests/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: no warnings or errors.
- [ ] **Step 6:** Run the license check as CI does (see `.github/workflows` license job) for the new package. Expected: pass.
