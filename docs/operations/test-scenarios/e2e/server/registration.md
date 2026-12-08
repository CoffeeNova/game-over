# Registration (server)

Endpoint: `POST /api/v1/registrations`, anonymous, JSON body `{ "email": "...", "password": "...", "locale": "..." }` (`locale` is optional and ignored when unsupported). Source story: [E02-F01-S01](../../../../backlog/epics/E02-identity.md); the email flow is in [E02-F01-S02](../../../../backlog/epics/E02-identity.md). Format: [catalog README](../README.md). Verification scenarios: [email-verification.md](email-verification.md).

Each scenario uses a fresh, unique email (for example `e2e-<random>@example.com`) so runs do not depend on each other.

### SRV-REG-01 New parent registers

Status: Planned: E15-F02-S01
Source: E02-F01-S01

Preconditions:
- No account exists for the email.

Steps:
- Given a new email and the password `maple7tree`
- When the client posts the registration
- Then the response is `202 Accepted` with an empty body
- And one unverified account exists for the email
- And Mailpit holds one message to the email with a verification link (see SRV-VER-01)

Observation: the verification email in Mailpit shows that the registration created a pending account (E02-F01-S02). Whether exactly one account exists and its email is not confirmed cannot be seen through the API yet, so a read-only database query checks it, until sign-in exists (E02-F02-S01: signing in before verification is refused).

### SRV-REG-02 Existing email gets the same response

Status: Planned: E15-F02-S01
Source: E02-F01-S01

Preconditions:
- An account was registered for the email with the password `maple7tree`.

Steps:
- Given the same email and a different password `birch4leaf`
- When the client posts the registration
- Then the response is `202 Accepted` with an empty body
- And status, headers (except `Date`), and body equal those of the first registration
- And the account still uses the first password if it was verified; if it was not verified yet, the second password is stored as its own pending registration, and each link activates only its own password

Observation: response comparison through the API, and Mailpit: a verified account gets the "account already exists" notice (SRV-VER-03), an unverified one gets a second verification link (SRV-VER-05). The kept password becomes observable when sign-in exists (E02-F02-S01: signing in with `maple7tree` works, with `birch4leaf` fails); until then it is not checked end to end; the nearest check is the unit test `RegisterParentHandlerTests.Handle_HashesAndDoesNotCreate_WhenEmailExists` (no account is created or changed for an existing email).

### SRV-REG-03 Password policy rejects weak passwords

Status: Planned: E15-F02-S01
Source: E02-F01-S01

Preconditions:
- The email is `parent-<random>@example.com` and no account exists for it.

Steps:
- When the client posts the registration with each password below
- Then the response is `400` with `application/problem+json`, and `errors.password` contains exactly the listed code

| Password | Code |
|---|---|
| `abc1234` (7 characters) | `PasswordTooShort` |
| 129 times `a` | `PasswordTooLong` |
| `mapletrees` (10 letters, no digit) | `PasswordNeedsLetterAndDigit` |
| the email in upper case, for example `PARENT-<random>@EXAMPLE.COM` | `PasswordEqualsEmail` |
| `password1` (on the common-password list) | `PasswordTooCommon` |

- And no account exists for the email after these requests
- When the client posts the registration with `mapletreebranch` (15 letters, no digit)
- Then the response is `202 Accepted`: the letter and digit rule applies only below 15 characters

Observation: responses through the API. "No account exists" uses the same read-only database query as SRV-REG-01, for the same reason.

### SRV-REG-04 Malformed requests are rejected

Status: Planned: E15-F02-S01
Source: E02-F01-S01

Steps:
- When the client posts each body below as JSON
- Then the response is `400` with `application/problem+json`, and `errors` has an entry for the listed field

| Body | Field |
|---|---|
| `{ "password": "maple7tree" }` | `email` |
| `{ "email": "not-an-email", "password": "maple7tree" }` | `email` |
| email of 255 characters ending in `@example.com` | `email` |
| `{ "email": "<new email>" }` | `password` |

- When the client posts a valid body with `Content-Type: text/plain`
- Then the response is `415 Unsupported Media Type`

Observation: status codes and field names only, field names compared case-insensitively (the framework's edge validation decides their casing); the message texts come from the framework and are not part of the contract.

### SRV-REG-05 Email is normalized

Status: Planned: E15-F02-S01
Source: E02-F01-S01

Steps:
- Given a new email written as `  Parent-<random>@Example.COM  ` (surrounding spaces, mixed case)
- When the client posts the registration with `maple7tree`
- Then the response is `202 Accepted`
- When the client posts the registration with `parent-<random>@example.com` and `birch4leaf`
- Then the response is `202 Accepted`
- And exactly one account exists, stored as `parent-<random>@example.com`

Observation: same read-only database query as SRV-REG-01, for the same reason.
