# Email verification (E02-F01-S02) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A registration sends a verification email (or an "account already exists" notice); a single-use link opens a server-rendered confirm page that activates the password of the registration that sent it; unverified accounts are deleted after 7 days by a scheduled job.

**Architecture:** Identity keeps one pending registration per registration (password hash, locale, token hash) and a send log; product rules live in `Identity.Domain` and `Identity.Application`. Emails are triggered by domain events after the commit and handed to the Notifications module through its `Contracts` interface, which queues them in memory and sends them over SMTP (MailKit) from a hosted worker. The confirm page is a Razor component rendered by a minimal API endpoint. The `cleanup` host command runs as a scheduled container job.

**Tech Stack:** .NET 11 / C# 15, ASP.NET Core minimal APIs, `RazorComponentResult`, EF Core + Npgsql, ASP.NET Core Identity, Mediator, MailKit, NUnit, Shouldly, NSubstitute, Testcontainers (PostgreSQL, Mailpit).

**Spec:** [docs/superpowers/specs/2026-12-07-email-verification-design.md](../specs/2026-12-07-email-verification-design.md)

## Global Constraints

- Read `AGENTS.md`, `.agents/rules/backend.md`, `csharp.md`, `csharp-style.md` before the first task; `.editorconfig` wins over neighboring code.
- Run every `dotnet` command from `src/`. Format changed files with `dotnet csharpier format <paths>`.
- No commits unless the owner asks (owner instruction for this story).
- Locales, exactly: `en-US` (default), `ru-RU`, `es-ES`, `pt-BR`, `zh-Hans`, `it-IT`, `fr-FR`. `zh-TW`, `zh-HK`, `zh-Hant` fall back to `en-US`.
- Link lifetime 24 hours; token at least 128 bits (use 32 bytes), URL-safe Base64 without padding; only SHA-256 hex stored.
- Per-account limit: 3 emails per rolling 10 minutes. Global caps: 50 per hour, 200 per day (configurable).
- Unverified account lifetime: 7 days after `created_at`, and only when no unexpired pending registration exists. Send-log rows kept 1 day.
- Confirm page headers: `Content-Security-Policy: default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Cache-Control: no-store`.
- Never log an email address, a token, a verification link, or a MailKit exception message. Log IDs, template kind, SMTP status code.
- `ToString()` of every new record that carries an email, token, link, or password returns only the type name.
- New packages only from the ADR-0011 allowlist; check with the CI license command before adding.
- Every email and page string: English first, run through the `humanizer` skill, then translated in the same plain tone. Never em-dashes in any language.

## Review Focus

- Registration racing a confirm of the same account: the registration must not leave a pending password on a verified account (Task 6 test `Register_AddsNoPendingRegistration_WhenConfirmRacesRegistration`).
- A browser sending `Accept-Language: zh-TW,zh;q=0.9`: `zh` with lower quality must win over nothing, but `zh-TW` itself must not map to Simplified (Task 2 test `FromRequest_UsesNextAcceptableTag_WhenFirstIsTraditionalChinese`).
- Mailpit or the SMTP server down at registration time: the request still answers `202` quickly, the worker retries, then logs without the address (Task 4 test `Worker_LogsKindAndStatusOnly_WhenAllRetriesFail`).
- Token pasted with surrounding whitespace or URL-encoded by a mail client: confirm trims and decodes before hashing (Task 7 test `Confirm_Verifies_WhenTokenHasSurroundingWhitespace`).
- Cleanup running on a database that still has E02-F01-S01 rows (unverified, password hash, no pending registration): deleted only after 7 days from the migration default (Task 8 test `Cleanup_DeletesLegacyUnverifiedAccount_WhenOlderThanLifetime`).

---

### Task 1: Unit of work commits an explicit transaction

**Files:**
- Modify: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Persistence/UnitOfWork.cs`
- Test: `src/tests/integration/GameOver.BuildingBlocks.IntegrationTests/Persistence/UnitOfWorkTransactionTests.cs`

**Interfaces:**
- Produces: `UnitOfWork<TContext>.SaveChanges` commits `context.Database.CurrentTransaction` when one is open, after `SaveChangesAsync` and before dispatching domain events. A transaction left open by a command that returns an error is rolled back when the scope disposes the context (existing EF behavior).

- [ ] **Step 1: Write failing tests** in the existing integration test style of that project (PostgreSQL fixture):
  - `SaveChanges_CommitsOpenTransaction_WhenOneWasBegun`: begin a transaction on the test context, add an aggregate, `SaveChanges`; a second context sees the row.
  - `SaveChanges_DispatchesEventsAfterCommit_WhenTransactionWasBegun`: a handler that reads through a second context sees the row.
  - `Dispose_RollsBack_WhenSaveChangesWasNotCalled`: begin, add, dispose scope; row absent.
- [ ] **Step 2: Run** `dotnet test --project tests/integration/GameOver.BuildingBlocks.IntegrationTests/GameOver.BuildingBlocks.IntegrationTests.csproj`. Expected: first two FAIL.
- [ ] **Step 3: Implement** in `UnitOfWork.SaveChanges`: after `SaveChangesAsync`, `if (_context.Database.CurrentTransaction is { } transaction) await transaction.CommitAsync(cancellationToken);`.
- [ ] **Step 4: Run** the same command. Expected: PASS. Update the class XML summary to mention the explicit transaction.

### Task 2: Supported locales

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Contracts/Localization/Locale.cs`
- Test: `src/tests/unit/GameOver.BuildingBlocks.UnitTests/Localization/LocaleTests.cs`

**Interfaces:**
- Produces (namespace `GameOver.BuildingBlocks.Contracts.Localization`):
  - `public sealed record Locale` with `string Tag`; `static Locale Default` (`en-US`); `static IReadOnlyList<Locale> All` (the seven, in Global Constraints order); `static Locale? Match(string? tag)`; `static Locale FromRequest(string? explicitTag, string? acceptLanguage)`; `public const int MaxAcceptLanguageLength = 256`.
  - Lives in `BuildingBlocks.Contracts` because the Identity and Notifications contracts both use it (ADR-0014: types that module `Contracts` projects share). No packages.

- [ ] **Step 1: Write failing tests** (`[TestCase]` tables):
  - `Match_ReturnsLocale_WhenTagIsSupportedInAnyCase`: `"ru-ru"` → `ru-RU`, `"ZH-hans"` → `zh-Hans`.
  - `Match_MapsPartialTag`: `en`→`en-US`, `pt`→`pt-BR`, `es`→`es-ES`, `ru`→`ru-RU`, `it`→`it-IT`, `fr`→`fr-FR`, `zh`→`zh-Hans`, `zh-CN`→`zh-Hans`, `zh-SG`→`zh-Hans`, `pt-PT`→`pt-BR`, `en-GB`→`en-US`, `es-MX`→`es-ES`.
  - `Match_ReturnsNull_WhenTraditionalChineseOrUnsupportedOrHostile`: `zh-TW`, `zh-HK`, `zh-Hant`, `de-DE`, `../en-US`, `en-US\r\n`, `""`, `null`, 300-character string.
  - `FromRequest_PrefersExplicitTag`: (`"fr"`, `"ru"`) → `fr-FR`.
  - `FromRequest_UsesAcceptLanguageByQuality`: (`null`, `"de;q=1, ru;q=0.8, en;q=0.9"`) → `en-US`.
  - `FromRequest_UsesNextAcceptableTag_WhenFirstIsTraditionalChinese`: (`null`, `"zh-TW,zh;q=0.9"`) → `zh-Hans`.
  - `FromRequest_IgnoresUnsupportedExplicitTag`: (`"xx"`, `"it"`) → `it-IT`.
  - `FromRequest_ReturnsDefault_WhenHeaderIsTooLongOrMalformed`: header of 257 characters; `";;q=abc"`.
  - `ToString_ReturnsTag`.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.BuildingBlocks.UnitTests/GameOver.BuildingBlocks.UnitTests.csproj`. Expected: FAIL (type missing).
- [ ] **Step 3: Implement** `Locale`. Header parsing: ignore the header when longer than `MaxAcceptLanguageLength`; split on `,`, parse `;q=` with `double.TryParse(..., CultureInfo.InvariantCulture)`, default quality 1, stable sort by quality descending, first `Match` wins. `Match` compares case-insensitively with ordinal comparers and uses a fixed lookup table, never `CultureInfo`.
- [ ] **Step 4: Run** the same command. Expected: PASS.

### Task 3: Notifications contract and email templates

**Files:**
- Create: `src/server/modules/notifications/GameOver.Notifications.Contracts/Email/IEmailNotifications.cs`, `VerificationEmail.cs`, `AccountExistsNotice.cs`
- Create: `src/server/modules/notifications/GameOver.Notifications.Application/Email/EmailKind.cs`, `RenderedEmail.cs`, `EmailRenderer.cs`, `Templates/EmailText.resx` plus `EmailText.ru-RU.resx`, `.es-ES.resx`, `.pt-BR.resx`, `.zh-Hans.resx`, `.it-IT.resx`, `.fr-FR.resx`, `Templates/layout.html`, `Templates/layout.txt`
- Test: `src/tests/unit/GameOver.Notifications.UnitTests/Email/EmailRendererTests.cs`

**Interfaces:**
- Consumes: `Locale` (Task 2).
- Produces:
  - `public interface IEmailNotifications { void QueueVerificationEmail(VerificationEmail email); void QueueAccountExistsNotice(AccountExistsNotice notice); }` (synchronous: queuing never waits).
  - `public sealed record VerificationEmail(string To, Locale Locale, Uri Link)`; `public sealed record AccountExistsNotice(string To, Locale Locale)`. Both override `ToString()`.
  - `internal enum EmailKind { Verification, AccountExists }`; `internal sealed record RenderedEmail(string Subject, string TextBody, string HtmlBody)`; `internal static class EmailRenderer { RenderedEmail Render(EmailKind kind, Locale locale, Uri? link) }`.
- Notifications.Contracts gets a project reference to `GameOver.BuildingBlocks.Contracts` only (architecture rule).

- [ ] **Step 1: Write the English copy** for both kinds (subject, greeting, body, the action line, "If you did not sign up, you can ignore this email.", sign-off "Game Over"). The notice says someone tried to create an account with this address and that, if it was the reader, they can sign in instead. Run the copy through the `humanizer` skill; keep the result as the neutral `EmailText.resx`.
- [ ] **Step 2: Translate** into the six other `.resx` files with the same tone and keys. List in the story notes which translations a native speaker checked (owner task).
- [ ] **Step 3: Write failing tests:**
  - `Render_ProducesSubjectAndBothBodies_ForEveryKindAndLocale` (`[TestCaseSource]` over `EmailKind` × `Locale.All`): non-empty subject without line breaks; no `{` placeholder left in either body.
  - `Render_PutsLinkInHrefAndText_WhenVerification`: HTML contains `href="https://example.test/verify-email?token=a&amp;b"` for link `https://example.test/verify-email?token=a&b`; text body contains the raw link.
  - `Render_DoesNotExpandPlaceholderInsideValue`: a link whose query contains `{link}` renders that text literally once.
  - `Render_UsesLocaleText`: `ru-RU` subject differs from `en-US` subject.
- [ ] **Step 4: Run** `dotnet test --project tests/unit/GameOver.Notifications.UnitTests/GameOver.Notifications.UnitTests.csproj`. Expected: FAIL.
- [ ] **Step 5: Implement** `EmailRenderer`: strings via the generated resource class's `ResourceManager.GetString(key, CultureInfo.GetCultureInfo(locale.Tag))` (explicit culture, never the ambient one); layouts as embedded resources; one-pass substitution with a single `Regex.Replace` over `{name}` tokens and a lookup; HTML values through `HtmlEncoder.Default`.
- [ ] **Step 6: Run** the same command. Expected: PASS.

### Task 4: Email queue, worker, and SMTP sender

**Files:**
- Create in `src/server/modules/notifications/GameOver.Notifications.Application/Email/`: `EmailQueue.cs`, `QueuedEmail.cs`, `IEmailTransport.cs`, `EmailSenderWorker.cs`
- Create in `src/server/modules/notifications/GameOver.Notifications.Infrastructure/Email/`: `SmtpOptions.cs`, `MailKitEmailTransport.cs`
- Modify: both Notifications bootstraps, `GameOver.Notifications.Application.csproj` (`InternalsVisibleTo` for unit tests), `src/Directory.Packages.props` (MailKit), `src/server/host/GameOver.Host/Properties/launchSettings.json`
- Test: `src/tests/unit/GameOver.Notifications.UnitTests/Email/EmailQueueTests.cs`, `EmailSenderWorkerTests.cs`; `src/tests/integration/GameOver.Notifications.IntegrationTests/Email/MailKitEmailTransportTests.cs`

**Interfaces:**
- Consumes: `IEmailNotifications`, `EmailRenderer` (Task 3).
- Produces:
  - `internal sealed class EmailQueue : IEmailNotifications`, singleton, bounded `Channel<QueuedEmail>` (capacity 1000, `BoundedChannelFullMode.DropWrite`); a dropped message logs a warning `"Email queue is full; dropped a {EmailKind} email."`.
  - `internal sealed record QueuedEmail(EmailKind Kind, string To, RenderedEmail Content)` with `ToString()` override.
  - `public interface IEmailTransport { Task Send(string to, RenderedEmail content, CancellationToken cancellationToken); }` throwing `EmailTransportException(int? StatusCode)` on failure. (`public` because Infrastructure implements it; ADR-0014.)
  - `internal sealed class EmailSenderWorker : BackgroundService`: reads the channel; 3 attempts with 1 s, 5 s backoff through `TimeProvider`; on final failure logs `"Sending a {EmailKind} email failed with SMTP status {StatusCode}."`. On stop, keeps reading until the channel is empty or the host's shutdown token fires.
  - `SmtpOptions` section `Notifications:Smtp`: `Host` (required), `Port` (1025 default), `Security` (`None`, `StartTls`, `SslOnConnect`; default `StartTls`), `UserName`, `Password`, `SenderAddress` (required), `SenderName` (default `Game Over`); validated on start.
- `MailKitEmailTransport`: builds a `multipart/alternative` `MimeMessage`, connects, authenticates when `UserName` is set, sends, disconnects. Catches `SmtpCommandException` and `SmtpProtocolException`/`IOException` only to rethrow as `EmailTransportException` with the status code and no message text. No protocol logger.

- [ ] **Step 1: License check** MailKit and MimeKit with the CI's license command against `build/license-allowlist.json` (see `docs/architecture/decisions/0011-license-agpl.md`, License check). Stop and ask the owner if either is not allowed.
- [ ] **Step 2: Write failing unit tests:**
  - `Queue_ReturnsImmediately_WhenChannelIsFull` and `Queue_LogsWarningWithoutAddress_WhenDropping` (`FakeLogger`).
  - `Worker_SendsQueuedEmail`; `Worker_RetriesThenSucceeds_WhenFirstAttemptFails` (`FakeTimeProvider`); `Worker_LogsKindAndStatusOnly_WhenAllRetriesFail` (logged text contains neither the address nor the exception message `"550 <probe@example.com> rejected"`); `Worker_DrainsQueue_WhenStopping`.
- [ ] **Step 3: Write failing integration tests** with a Mailpit container (`axllent/mailpit:v1.34.1` pinned as in `deploy/compose/docker-compose.dev.yml`, generic Testcontainers `ContainerBuilder`):
  - `Send_DeliversMultipartMessage`: Mailpit API `GET /api/v1/messages` lists one message to the recipient with the subject; `GET /api/v1/message/{id}` has both `Text` and `HTML`.
  - `Send_ThrowsTransportExceptionWithoutAddress_WhenServerRejectsRecipient`: start Mailpit with `--smtp-allowed-recipients` set to a different address (option name to be confirmed in the Mailpit docs; if absent, use a fake SMTP listener in the test that replies `550 <probe@example.com>: Recipient address rejected`); exception message does not contain `probe@`.
- [ ] **Step 4: Run** both test projects. Expected: FAIL.
- [ ] **Step 5: Implement** the types above; register `EmailQueue` as singleton for both itself and `IEmailNotifications`, the worker with `AddHostedService`, the transport as singleton, options with `BindConfiguration` + `ValidateOnStart`. Add `Notifications__Smtp__Host=localhost`, `Notifications__Smtp__Port=1025`, `Notifications__Smtp__Security=None`, `Notifications__Smtp__SenderAddress=no-reply@gameover.local` to the default `launchSettings.json` profile.
- [ ] **Step 6: Run** both test projects and the host integration tests (startup validation). Expected: PASS. If host tests fail on missing SMTP settings, add test settings in `GameOverFactory` defaults rather than relaxing validation.

### Task 5: Identity domain and persistence

**Files:**
- Create in `src/server/modules/identity/GameOver.Identity.Domain/Verification/`: `VerificationToken.cs`, `PendingRegistration.cs`, `SentEmail.cs`, `SentEmailKind.cs`, `VerificationEmailRequested.cs`, `AccountExistsNoticeRequested.cs`
- Modify: `GameOver.Identity.Infrastructure/Accounts/ParentUser.cs`, `Persistence/IdentityDbContext.cs`; add `Persistence/Configurations/PendingRegistrationConfiguration.cs`, `SentEmailConfiguration.cs`; new migration `AddEmailVerification`
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Verification/PendingRegistrationTests.cs`, `VerificationTokenTests.cs`, `SentEmailTests.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Identity/IdentitySchemaTests.cs` (extend)

**Interfaces:**
- Produces (namespace `GameOver.Identity.Domain.Verification`):
  - `public sealed record VerificationToken(string Value, string Hash)`; `static VerificationToken New()`; `static string HashOf(string value)` (SHA-256, lower-case hex). `ToString()` returns the type name.
  - `public sealed class PendingRegistration : AggregateRoot`: `Guid UserId`, `string TokenHash`, `string PasswordHash`, `string Locale`, `DateTimeOffset CreatedAt`, `DateTimeOffset ExpiresAt`; `static readonly TimeSpan LinkLifetime = 24h`; `static PendingRegistration Start(Guid userId, string passwordHash, string locale, string tokenHash, DateTimeOffset now)`; `bool IsValidAt(DateTimeOffset now)` (`now < ExpiresAt`).
  - `public sealed class SentEmail : AggregateRoot`: `Guid UserId`, `SentEmailKind Kind`, `DateTimeOffset SentAt`; `static SentEmail Verification(Guid userId, string email, string locale, VerificationToken token, DateTimeOffset now)` raises `VerificationEmailRequested`; `static SentEmail AccountExists(Guid userId, string email, string locale, DateTimeOffset now)` raises `AccountExistsNoticeRequested`.
  - `public sealed record VerificationEmailRequested(string Email, string Locale, string Token) : IDomainEvent`; `public sealed record AccountExistsNoticeRequested(string Email, string Locale) : IDomainEvent`; both override `ToString()`.
  - `ParentUser`: `string? Locale`, `DateTimeOffset CreatedAt`.
  - Repositories: no module registers them yet. Register `IRepository<T>` and `IReadRepository<T>` for `PendingRegistration` and `SentEmail` in `IdentityInfrastructureBootstrap` with `EfRepository<T, IdentityDbContext>` and `EfReadRepository<T, IdentityDbContext>` (scoped).
- Tables: `identity.pending_registrations` (unique index on `token_hash`, index on `user_id`, FK to `users` with cascade delete), `identity.sent_emails` (indexes on `(user_id, sent_at)` and `sent_at`, no FK so the log outlives a deleted account until its own cleanup). `users.locale` nullable `varchar(16)`; `users.created_at` not null with `defaultValue` = a fixed `DateTimeOffset` literal written into the migration at generation time (spec: no database function).

- [ ] **Step 1: Write failing unit tests:** `New_ReturnsUrlSafe43CharacterValue`; `HashOf_IsStableLowerHex64`; `New_ReturnsDifferentValues`; `IsValidAt_IsTrueBeforeAndFalseAtExpiry` (24 h boundary); `Start_SetsExpiryFromLifetime`; `Verification_RaisesEventWithEmailLocaleAndToken`; `AccountExists_RaisesNotice`; `ToString_HidesEmailAndToken` for both events and the token.
- [ ] **Step 2: Run** `dotnet test --project tests/unit/GameOver.Identity.UnitTests/GameOver.Identity.UnitTests.csproj`. Expected: FAIL.
- [ ] **Step 3: Implement** the domain types, `ParentUser` properties (`CreatedAt` set by the account port, Task 6), EF configurations, and generate the migration: `dotnet ef migrations add AddEmailVerification --project server/modules/identity/GameOver.Identity.Infrastructure --startup-project server/host/GameOver.Host` (follow the existing migration's command in `docs/operations/local-development.md` if it differs). Review that the migration is additive only.
- [ ] **Step 4: Extend `IdentitySchemaTests`**: `Schema_HasPendingRegistrationsAndSentEmails` and `Users_CreatedAtHasDefault_ForExistingRows` (insert a row without `created_at` through raw SQL before the new migration is applied, migrate, read the default).
- [ ] **Step 5: Run** unit tests and `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj`. Expected: PASS.

### Task 6: Registration with pending registrations, limits, and email events

**Files:**
- Modify: `GameOver.Identity.Application/Accounts/IParentAccounts.cs`, `Registration/RegisterParent/RegisterParentCommand.cs`, `RegisterParentHandler.cs`; `GameOver.Identity.Infrastructure/Accounts/ParentAccounts.cs`, `Bootstrap/IdentityInfrastructureBootstrap.cs`; `GameOver.Identity.Api/Registration/RegistrationEndpoints.cs`, `Bootstrap/IdentityModuleBootstrap.cs`; `src/shared/contracts/GameOver.Shared.Contracts/Identity/Registration/RegisterParentRequest.cs`; `GameOver.Identity.Application.csproj` (reference `GameOver.Notifications.Contracts`)
- Create: `GameOver.Identity.Application/Accounts/ParentAccount.cs`, `Accounts/IAccountLock.cs`, `Verification/EmailVerificationOptions.cs`, `Verification/EmailLimits.cs`, `Verification/Specifications/SentEmailsSince.cs`, `Verification/VerificationEmailRequestedHandler.cs`, `Verification/AccountExistsNoticeRequestedHandler.cs`, `Verification/VerificationLink.cs`; `GameOver.Identity.Infrastructure/Accounts/AdvisoryAccountLock.cs`
- Modify: `src/server/host/openapi/gameover-api-v1.json` (regenerated), `bruno/Registration/register-parent.yml`, `launchSettings.json`
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Registration/RegisterParentHandlerTests.cs` (rewrite), `Verification/EmailLimitsTests.cs`, `Verification/VerificationLinkTests.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Identity/RegistrationTests.cs` (extend), `EmailVerificationTestHost.cs` (new helper: factory with a capturing `IEmailNotifications` substitute and `FakeTimeProvider`)

**Interfaces:**
- Consumes: Task 1 commit behavior, `Locale`, `IEmailNotifications` + records, Task 5 domain types.
- Produces:
  - `public sealed record ParentAccount(Guid Id, string Email, bool EmailConfirmed, string? Locale)` (`Email` is the normalized email; `ToString()` hides it).
  - `IParentAccounts`: `Task<ParentAccount?> Find(string normalizedEmail, CancellationToken)`; `Task<ParentAccount?> FindById(Guid id, CancellationToken)`; `Task<Guid> CreateUnverified(string normalizedEmail, DateTimeOffset createdAt, CancellationToken)` (no password); `string HashPassword(string password)` (replaces `HashAndDiscard`); `Task Activate(Guid userId, string passwordHash, string locale, CancellationToken)` (sets hash, `EmailConfirmed = true`, locale, new security stamp; used by Task 7).
  - `public interface IAccountLock { Task Acquire(string normalizedEmail, CancellationToken cancellationToken); }`. Infrastructure: begins a transaction on `IdentityDbContext` if none is open, then `SELECT pg_advisory_xact_lock(hashtextextended({0}, 0))`.
  - `RegisterParentCommand(string Email, string Password, Locale Locale)`.
  - `public sealed class EmailVerificationOptions` section `Identity:EmailVerification`: `Uri PublicBaseUrl` (required), `int GlobalHourlyCap = 50`, `int GlobalDailyCap = 200`. Validation on start: absolute; `https` unless the environment is Development or Testing; no query, no fragment; caps ≥ 0.
  - `internal sealed class EmailLimits` (scoped): `Task<bool> Allows(Guid? userId, DateTimeOffset now, CancellationToken)`: false when the account has 3 `SentEmail` rows since `now - 10 min`, or the environment has `GlobalHourlyCap` since `now - 1 h`, or `GlobalDailyCap` since `now - 24 h`. Logs `"Global email cap reached."` (warning, no values) when a cap blocks. Constants `PerAccount = 3`, `PerAccountWindow = 10 min`.
  - `internal static class VerificationLink { Uri For(Uri publicBaseUrl, string token) }` → `{base}/verify-email?token={Uri.EscapeDataString(token)}` preserving a base path.
  - `RegisterParentRequest` gains `[property: MaxLength(35)] string? Locale = null` (last parameter, optional).
- Handler order (keep it; the lock is held for the shortest time): normalize email → password policy → `HashPassword` (always exactly once) → `IAccountLock.Acquire` → `Find` → `EmailLimits.Allows` (false: return `RegistrationAccepted`, store nothing) → new: `CreateUnverified` + `PendingRegistration.Start` + `SentEmail.Verification`; unverified: `PendingRegistration.Start` + `SentEmail.Verification`; verified: `SentEmail.AccountExists` with `account.Locale ?? Locale.Default.Tag`.
- Event handlers build the link and call `IEmailNotifications`; registered with `services.AddDomainEventHandler<TEvent, THandler>()` in `AddIdentityApplication()`.
- Endpoint: resolves `Locale.FromRequest(request.Locale, accept-language header)` and passes it in the command; the minimum response time logic stays unchanged.

- [ ] **Step 1: Write failing unit tests** (`RegisterParentHandlerTests`, port and limits substituted):
  - `Handle_CreatesAccountPendingRegistrationAndVerificationEmail_WhenEmailIsNew`
  - `Handle_AddsPendingRegistration_WhenAccountIsUnverified` (no `CreateUnverified` call)
  - `Handle_RaisesAccountExistsNoticeInStoredLocale_WhenAccountIsVerified` (no pending registration; locale falls back to `en-US` when stored locale is null)
  - `Handle_StoresNothing_WhenLimitBlocks` (hash called once, no repository `Add`)
  - `Handle_HashesExactlyOnce_OnEveryPath`
  - `Handle_ReturnsPasswordRejected_BeforeLocking` (`IAccountLock` not called)
  - `EmailLimitsTests`: `Allows_IsFalse_WhenThreeEmailsInLastTenMinutes`, `Allows_IsTrue_WhenOldestIsExactlyTenMinutesOld`, `Allows_IsFalse_WhenGlobalHourlyCapReached`, `Allows_IsFalse_WhenGlobalDailyCapReached` (counts substituted through `IReadRepository<SentEmail>.Count`).
  - `VerificationLinkTests`: `For_EscapesToken`, `For_KeepsBasePath` (`https://x.test/app/` → `https://x.test/app/verify-email?token=...`).
- [ ] **Step 2: Run** the Identity unit tests. Expected: FAIL.
- [ ] **Step 3: Implement** the interfaces above. Register `IAccountLock`, `EmailLimits`, options in the bootstraps. Add `Identity__EmailVerification__PublicBaseUrl=http://localhost:5080` to the default `launchSettings.json` profile and to `GameOverFactory` test defaults (`http://localhost`).
- [ ] **Step 4: Run** unit tests. Expected: PASS.
- [ ] **Step 5: Write failing integration tests** in `RegistrationTests` (real database, captured `IEmailNotifications`):
  - `Register_SendsVerificationEmailInRequestedLocale` (`locale: "pt"` → `pt-BR`; link starts with the configured base URL).
  - `Register_UsesAcceptLanguage_WhenLocaleIsMissing` (`Accept-Language: fr-CA` → `fr-FR`).
  - `Register_SendsNoticeAndKeepsAccount_WhenAccountIsVerified` (verify through `Activate` in arrange).
  - `Register_SendsFourthEmailOnlyAfterWindow` (3 accepted and sent; 4th `202`, nothing captured, no new pending row; advance `FakeTimeProvider` 10 min; 5th sent).
  - `Register_NeverExceedsLimit_WhenConcurrent` (10 parallel registrations of one email; at most 3 pending rows and 3 captured emails).
  - `Register_StoresNothing_WhenGlobalCapReached` (cap 2 via settings; third new email creates no account).
  - `Startup_Fails_WhenPublicBaseUrlIsInvalid` (`[TestCase]`: relative `"/x"`, `"http://x.test"` in `Production`, `"https://x.test/?a=1"`, `"https://x.test/#f"`, missing); `Startup_Succeeds_WhenPublicBaseUrlIsHttpInTesting`.
  - `Register_AddsNoPendingRegistration_WhenConfirmRacesRegistration` (run a confirm of an existing link and a registration in parallel 20 times on fresh accounts; afterwards no verified account has pending rows). Write it now, expect it to fail to compile until Task 7, and enable it there.
  - Keep the E02-F01-S01 tests; update the ones that read `PasswordHash` on a new account (it is now null; the hash sits on the pending registration).
- [ ] **Step 6: Run** the host integration tests. Expected: new tests FAIL, then implement fixes until PASS.
- [ ] **Step 7: Build the host** (`dotnet build server.slnf`) and check that `src/server/host/openapi/gameover-api-v1.json` gained only the optional `locale` property. Add `locale` to the Bruno request body.

### Task 7: Confirm command and the confirm page

**Files:**
- Create: `GameOver.Identity.Application/Verification/ConfirmEmail/ConfirmEmailCommand.cs`, `ConfirmEmailHandler.cs`, `ConfirmEmailResult.cs`, `EmailConfirmed.cs`, `VerificationLinkInvalidError.cs`, `Verification/Specifications/PendingRegistrationByTokenHash.cs`, `PendingRegistrationsOfUser.cs`
- Create in `GameOver.Identity.Api/Verification/`: `VerifyEmailEndpoints.cs`, `VerifyEmailPage.razor`, `PageLayout.razor`, `SecurityHeaders.cs`, `PageLocalization.cs`, `Resources/VerifyEmailText.resx` + six culture files, `_Imports.razor`
- Modify: `GameOver.Identity.Api.csproj` (SDK `Microsoft.NET.Sdk.Razor`, theming reference and import with `GenerateThemeCss=true` as in `GameOver.Web.Panel.csproj`), `Bootstrap/IdentityModuleBootstrap.cs`, `src/server/host/GameOver.Host/Program.cs` (static assets, page localization), `src/server/host/GameOver.Host/Bootstrap/HostBootstrap.cs` (`AddRazorComponents()`, `AddLocalization()`)
- Test: `src/tests/unit/GameOver.Identity.UnitTests/Verification/ConfirmEmailHandlerTests.cs`; `src/tests/integration/GameOver.Host.IntegrationTests/Identity/VerifyEmailPageTests.cs`, `ConfirmEmailConcurrencyTests.cs`

**Interfaces:**
- Consumes: `IAccountLock`, `IParentAccounts.FindById` and `Activate`, Task 5 types.
- Produces:
  - `public sealed record ConfirmEmailCommand(string Token) : ICommand<ConfirmEmailResult>` (`ToString()` hides the token); `public union ConfirmEmailResult(EmailConfirmed, VerificationLinkInvalidError)`; `public sealed record EmailConfirmed`; `public sealed record VerificationLinkInvalidError : IError`.
  - Handler: trim token; empty → invalid; `HashOf`; read pending registration without tracking (`IReadRepository`); null or expired → invalid; `FindById` → null or already confirmed → invalid; `IAccountLock.Acquire(account.Email)`; re-read tracked (`IRepository.FirstOrDefault`); null or expired → invalid; `Activate(userId, pending.PasswordHash, pending.Locale)`; remove all `PendingRegistrationsOfUser`; return `EmailConfirmed`.
  - Endpoints (outside `/api/v1`, `ExcludeFromDescription()`): `GET /verify-email` → `RazorComponentResult<VerifyEmailPage>` in state `Confirm` with the token; `POST /verify-email` with `[FromForm] string token`, `.DisableAntiforgery()` with the spec's reason as a comment, sends the command, renders state `Verified` or `Invalid` (`200` both; the page is for people). Both through the `SecurityHeaders` endpoint filter (exact values in Global Constraints).
  - Localization: `IStringLocalizer<VerifyEmailText>` in the component. The culture is set by request localization middleware that the host applies only to `/verify-email` (`app.UseWhen(...)`, exposed as `app.UseIdentityPages()` from `IdentityModuleBootstrap`) with one `CustomRequestCultureProvider` that calls `Locale.FromRequest(null, Accept-Language)`. Do not set the culture in the endpoint or a filter: `CurrentUICulture` is async-local and does not flow back to the result execution.
  - Page markup: `<link rel="stylesheet" href="/_content/GameOver.Identity.Api/themes/light.css">` (verify the path the static web assets manifest produces), heading, one paragraph, a form with `method="post" action="verify-email"` (relative) and a hidden `token` input, one submit button. Styles only through theme CSS variables; no inline `style` (CSP).
- [ ] **Step 1: Write the English page copy** (title, confirm text, button, verified text, invalid text "This link has expired or was already used. Sign up again to get a new link."), run it through `humanizer`, then translate into the six cultures.
- [ ] **Step 2: Write failing unit tests:** `Handle_ActivatesPasswordOfThisRegistration`; `Handle_RemovesAllPendingRegistrations`; `Handle_ReturnsInvalid_WhenTokenUnknown`; `Handle_ReturnsInvalid_WhenExpired`; `Handle_ReturnsInvalid_WhenAccountAlreadyConfirmed`; `Handle_ReturnsInvalid_WhenRegistrationVanishesUnderLock`; `Handle_TrimsToken`.
- [ ] **Step 3: Run** Identity unit tests. Expected: FAIL. **Implement** the command and handler. Run again. Expected: PASS.
- [ ] **Step 4: Write failing integration tests** (`VerifyEmailPageTests`, registration through the API, link from the captured email):
  - `Get_ShowsConfirmForm_AndDoesNotConsumeToken` (GET twice, then POST succeeds).
  - `Post_VerifiesAccountWithRegistrationPasswordAndLocale` (`UserManager.CheckPasswordAsync` with that registration's password; `Locale` stored).
  - `Post_ActivatesOwnPassword_WhenStrangerRegisteredBeforeAndAfter` (three registrations A, B, A2; confirming B's link activates B's password; A's and A2's links then show the invalid state).
  - `Post_ShowsInvalid_WhenReused`; `Post_ShowsInvalid_WhenExpired` (advance `FakeTimeProvider` 24 h).
  - `Post_Verifies_WithoutAntiforgeryToken`.
  - `Confirm_Verifies_WhenTokenHasSurroundingWhitespace`.
  - `Page_SendsSecurityHeaders` (GET and POST, exact header values).
  - `Page_UsesAcceptLanguage` (`ru` → Russian button text from the resource; `zh-TW` → English).
  - `Page_StylesheetIsServed` (GET the linked CSS path → `200`, `text/css`).
  - `ConfirmEmailConcurrencyTests`: `Confirm_SucceedsOnce_WhenSameTokenPostedConcurrently` (10 parallel POSTs, exactly one `Verified`); `Confirm_SucceedsOnce_WhenTwoLinksPostedConcurrently`; enable `Register_AddsNoPendingRegistration_WhenConfirmRacesRegistration` from Task 6.
- [ ] **Step 5: Run** host integration tests. Expected: FAIL. **Implement** the endpoints, components, middleware hookup, `MapStaticAssets()` in `Program.cs`. Run again. Expected: PASS.

### Task 8: Cleanup job and `cleanup` host command

**Files:**
- Create: `src/server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Jobs/ICleanupJob.cs`; `src/server/modules/identity/GameOver.Identity.Infrastructure/Verification/IdentityCleanupJob.cs`; `src/server/host/GameOver.Host/Jobs/CleanupCommand.cs`
- Create: `GameOver.Identity.Application/Verification/AccountLifetime.cs` (`public static class AccountLifetime { public static readonly TimeSpan Unverified = TimeSpan.FromDays(7); public static readonly TimeSpan SendLog = TimeSpan.FromDays(1); }`)
- Modify: `Program.cs` (known commands: `migrate`, `cleanup`; error text lists both), `IdentityInfrastructureBootstrap.cs`, `launchSettings.json` (new `cleanup` profile mirroring `migrate`)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Jobs/CleanupCommandTests.cs`, `Identity/IdentityCleanupJobTests.cs`

**Interfaces:**
- Produces:
  - `public interface ICleanupJob { string Name { get; } Task Run(CancellationToken cancellationToken); }` (host-facing, like `IModuleMigrator`; justification in its XML summary).
  - `IdentityCleanupJob` (`internal sealed`, scoped): three `ExecuteDeleteAsync` calls with `now` from `TimeProvider`: users where `!EmailConfirmed && CreatedAt < now - AccountLifetime.Unverified && !pending.Any(p => p.UserId == u.Id && p.ExpiresAt > now)`; pending registrations where `ExpiresAt <= now`; sent emails where `SentAt < now - AccountLifetime.SendLog`. Logs counts only: `"Cleanup {JobName} deleted {Accounts} accounts, {PendingRegistrations} pending registrations, {SentEmails} send-log rows."`.
  - `CleanupCommand.Name = "cleanup"`; `IServiceProvider.RunCleanupJobs(CancellationToken)`: validate options like `MigrateModules`, run every `ICleanupJob` in one scope each, return; any exception fails the process (non-zero exit).
- [ ] **Step 1: Write failing tests** (`IdentityCleanupJobTests`, real database, `FakeTimeProvider`):
  - `Cleanup_DeletesUnverifiedAccount_WhenOlderThanLifetimeAndNoValidLink`
  - `Cleanup_KeepsUnverifiedAccount_WhenLinkStillValid` (created 6.9 days ago, registration 0.5 days ago, run at 7.1 days)
  - `Cleanup_KeepsVerifiedAccount_WhenOld`
  - `Cleanup_DeletesExpiredPendingRegistrations_AndOldSendLogRows`
  - `Cleanup_DeletesLegacyUnverifiedAccount_WhenOlderThanLifetime` (row with a password hash and no pending registration, `created_at` from the migration default)
  - `Cleanup_DeletesNothing_WhenRunTwice`
  - `Confirm_EitherVerifiesOrFindsNothing_WhenCleanupRunsConcurrently` (expired account with an expired link: confirm shows invalid; with a valid link: cleanup keeps it).
  - `CleanupCommandTests`: `Program_RunsCleanupAndExitsZero` (start the host entry with `cleanup` against the test database, following `Migrations/` tests); `Program_RejectsUnknownCommand_ListingBothCommands`.
- [ ] **Step 2: Run** host integration tests. Expected: FAIL. **Implement.** Run again. Expected: PASS.

### Task 9: Logging guarantees

**Files:**
- Modify: `src/server/host/GameOver.Host/Bootstrap/HostBootstrap.cs` (`builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning)` in all environments, with a comment naming the token in the query string)
- Modify/Create: `src/tests/integration/GameOver.Host.IntegrationTests/Identity/RegistrationLoggingTests.cs` (extend), `EmailVerificationLoggingTests.cs` (new)

- [ ] **Step 1: Write failing test** `EmailVerification_LogsNoEmailTokenOrLink` (`[TestCase("Testing")]`, `[TestCase("Production")]`, `FakeLogger` at `Trace` for all categories; the test-level minimum must not override the Hosting filter, so assert the filter is applied after test logging configuration, or configure the test like production does): register (new, unverified again, verified, over limit), GET and POST the confirm page with the real token, run the cleanup job; captured texts contain none of: the email fragment, the token value, its URL-encoded form, `verify-email?token`.
- [ ] **Step 2: Run** it. Expected: FAIL on the hosting request line. **Implement** the filter. Run again. Expected: PASS. Run all host integration tests.

### Task 10: Documentation and backlog

**Files:**
- Create: `docs/architecture/decisions/0022-scheduled-jobs-as-container-jobs.md`, `0023-identity-pages-on-api.md`; `docs/operations/test-scenarios/e2e/server/email-verification.md`
- Modify: `docs/architecture/decisions/README.md`, `0018-azure-container-apps-shared-vm-postgresql.md` (job list), `docs/architecture/deployment.md`, `docs/architecture/cost-model.md`, `docs/architecture/security-and-privacy.md`, `docs/architecture/overview.md`, `docs/operations/local-development.md`, `.agents/rules/backend.md`, `docs/operations/test-scenarios/e2e/server/registration.md` (`SRV-REG-01`, `SRV-REG-02`), `docs/backlog/epics/E02-identity.md` (status `Done`, notes)

- [ ] **Step 1: ADR-0022** (Accepted): context (dev `api` min 0, several instances, budget, portability), decision (scheduled work = host command in the API image run by a container job: Container Apps job with cron in Azure, CronJob elsewhere; idempotent; PostgreSQL advisory lock when a job needs exclusivity; `ICleanupJob` contract), alternatives from the spec, consequences (E01-F05 Bicep, E13-F04 retention jobs use the same mechanism). Index entry.
- [ ] **Step 2: ADR-0023** (Accepted): identity pages rendered by the Identity module on the API with Razor components through `RazorComponentResult`, static SSR, `.resx` + `IStringLocalizer`, theme CSS shared with the panel; clients never collect passwords; pages move with Identity on extraction; no anti-forgery where no ambient credential exists (reason), anti-forgery with persisted keys for cookie-backed forms (E02-F02-S01). Index entry.
- [ ] **Step 3: `backend.md`:** one bullet each for scheduled jobs (ADR-0022) and identity pages (ADR-0023); mention that `UnitOfWork` commits an explicit transaction opened in the scope (used by advisory locks).
- [ ] **Step 4: `security-and-privacy.md` section 4:** replace the pre-hijacking paragraph with: pending registrations; token hash storage and 24-hour lifetime; link base URL; per-account limit and global caps; residual risk 1 (competing registrations, link to E02-F01-S04); residual risk 2 (limit lockout, fix in E02-F02-S02, release gate); ingress URL logging check (hypothesis, check in dev after E01-F05). Data inventory and retention: `pending_registrations` (until confirmed or 24 h plus cleanup), `sent_emails` (1 day), unverified accounts (7 days), recipient addresses are held only in memory while queued.
- [ ] **Step 5: `deployment.md`, ADR-0018, `cost-model.md`:** add the `cleanup` job (hourly cron, both environments) next to `migrate`; cost line "Jobs (`migrate`, `backup`, `cleanup`)". Check the Container Apps job price with the Azure pricing tool before writing a number; if it cannot be checked, mark it "not verified" as the file does elsewhere.
- [ ] **Step 6: `overview.md`:** Notifications owns email (queue, SMTP); scheduled jobs; identity pages on the API.
- [ ] **Step 7: `local-development.md`:** settings table rows for `Identity__EmailVerification__PublicBaseUrl`, `Identity__EmailVerification__GlobalHourlyCap`, `...GlobalDailyCap`, `Notifications__Smtp__*` (password in User Secrets; Key Vault in Azure); the `cleanup` command and profile; reading verification mail in Mailpit.
- [ ] **Step 8: E2E scenarios:** `email-verification.md` with `SRV-VER-01` (register, link in Mailpit, confirm), `SRV-VER-02` (reused link), `SRV-VER-03` (verified account gets the notice), `SRV-VER-04` (fourth email within 10 minutes is not sent), `SRV-VER-05` (two registrations, each link activates its own password; observable after E02-F02-S01), in the catalog format; update `SRV-REG-01`/`SRV-REG-02` observations.
- [ ] **Step 9: Backlog:** story status `Done`; notes with decisions made during implementation, translation spot-check status, and links to both ADRs.
- [ ] **Step 10:** Check every changed Markdown file for em-dashes and hard wraps.

### Task 11: Gates

- [ ] **Step 1:** `dotnet csharpier check .` → no changes needed.
- [ ] **Step 2:** `dotnet build GameOver.slnx` (Windows) → 0 warnings, 0 errors.
- [ ] **Step 3:** `dotnet test --solution server.slnf` → all pass (Docker running).
- [ ] **Step 4:** `dotnet test --project tests/fitness/GameOver.ArchitectureTests/GameOver.ArchitectureTests.csproj` → pass. If a rule fails, fix the code, never the test.
- [ ] **Step 5:** `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj` → no warnings or errors.
- [ ] **Step 6:** License check for the new packages, as CI runs it.
- [ ] **Step 7:** Manual run: dev stack up, `dotnet run --project server/host/GameOver.Host`, register through Bruno with `locale: "ru"`, open the link from Mailpit in a browser, confirm, check the database row. Record the result in the story notes.
