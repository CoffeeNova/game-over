# Parent login copy: design

Story: [E02-F01-S08](../../backlog/epics/E02-identity.md#e02-f01-s08-keep-a-copy-of-the-parent-login). Architecture: [ADR-0024](../../architecture/decisions/0024-external-identity-provider.md), [security-and-privacy](../../architecture/security-and-privacy.md) sections 4 and 7.

## Intent

Family members are shown in the panel by a login, never by ID (E03-F01-S01). The product keeps a copy of the login next to the verified email copy, so it survives a move to another identity provider. Until registration asks for a login (E02-F01-S07), the login is the parent's first name from the provider.

## Goals

- `identity.parents.login` (nullable) holds the login. `POST /api/v1/parents` writes it on creation and replaces it when it changed.
- `GET /api/v1/parents/me` returns the stored login (additive response field).
- Identity `Contracts` expose login and verified email by parent ID for other modules (first caller: Families in E03-F01-S01).

## Non-goals

- Registration with a login field and without first and last name (E02-F01-S07).
- Any provider call made only for the login.
- Configuring the provider to put profile claims into access tokens (Zitadel Actions).
- The panel's sign-in (E09-F11-S01); it only gets a note that it must request the `profile` scope.

## Anti-goals

- A token that can inject a login through an internal claim.
- The login in any log line.
- Keeping the raw access token after authentication.

## Facts

- Zitadel never puts `given_name`, `email`, or `email_verified` into a JWT access token; they come from userinfo when the scope is requested ([claims](https://zitadel.com/docs/apis/openidoauth/claims), v4.22). Parent authentication therefore already calls userinfo once per new token and caches the answer.

## Decisions (owner, 2026-12-13)

- Login = the standard OIDC claim `given_name` only, no family name.
- The login comes only from data authentication already has: the token's `given_name` when present, otherwise the `given_name` of the userinfo answer when authentication fetched one. No extra provider call and no stored token. A missing login keeps the last copy; registration will make the login required (E02-F01-S07).
- No Zitadel Action to put profile claims into access tokens (provider-specific, against ADR-0024's provider neutrality).

## Approaches

| Option | Summary | Trade-off |
|---|---|---|
| 1. Same path as the email, with its own userinfo call | `IdentifyParent` reads `given_name` and calls userinfo when the token lacks it | A userinfo call per new token even when the token answers the email alone |
| 2. Read in `POST /api/v1/parents` with its own userinfo call | The create handler calls userinfo with the raw token | Needs the raw token kept after authentication (`SaveToken`); rejected by the owner |
| **3. Reuse what authentication already has (chosen)** | `IdentifyParent` takes `given_name` from the token or from the userinfo answer it already fetched and adds the internal claim `gameover_given_name`; `POST` stores it | No extra call, no stored token; with a provider whose token answers the email alone and lacks `given_name`, no login is copied |

## Design

- `IdentifyParent`: the token's `given_name` (a string claim) wins; otherwise, when the handler called userinfo, its `given_name`. `ParentIdentity` gets `string? GivenName`. `UserInfo` gets `GivenName`; a non-string JSON value counts as missing.
- `ParentTokenEvents` adds `gameover_given_name` to the parent identity when present. `ParentClaims.GivenName` joins `ParentClaims.All`, so a token's own copy is removed before validation completes, like the email. `ParentPrincipalExtensions.GivenName` reads it.
- `POST /api/v1/parents` passes `principal.GivenName` in `CreateParentCommand`. Normalization in the domain: trimmed; empty means missing; longer than 200 characters is cut to 200 (architect's call, the column limit). Update rule like the email: missing keeps the last copy; different replaces it. The log line for a change carries only the parent ID.
- Migration: add nullable `login` (`varchar(200)`). Expand only.
- Contracts: `IParentProfiles.List(IReadOnlyCollection<Guid> parentIds, cancellationToken)` returns `ParentProfileModel(ParentId, Login, Email)` for the IDs that exist; unknown IDs are left out.
- `ParentResponse` gets `string? Login`. `GET /api/v1/parents/me` reads it from the database; `POST` returns the stored value.
- Bruno's `sign-in-parent` request adds the `profile` scope. E09-F11-S01 gets a note that the panel requests `openid profile email` plus the project audience scope.

## Tests (acceptance checks)

| Check | Kind |
|---|---|
| `POST` stores `given_name` from userinfo; from the token when it has one; replaces a changed login; keeps the copy when none is known; a non-string value is missing | Integration (`Host.IntegrationTests`, test issuer) |
| No extra userinfo call: a token that answers the email alone and has no `given_name` stores no login and makes no call | Integration |
| A token carrying `gameover_given_name` cannot set the login | Integration |
| `GET /me` returns the login, `null` before one is known | Integration |
| `IParentProfiles.List` returns login and email for known IDs and leaves out unknown IDs | Integration |
| The login never appears in logs | Integration with `LogCapture` |
| `Parent.UpdateLogin` and normalization rules | Unit |

## Docs to update

- Security and privacy section 7 (the copy now holds the first name; deletion of the parent deletes it), section 4 (the internal claim), ADR-0024 (update of 2026-12-13), OpenAPI and Bruno, the parents e2e scenarios (`SRV-PAR-05`), backlog status and notes, E09-F11-S01 note.
- No new package, setting, or cost. The login is parent data, not child data.
