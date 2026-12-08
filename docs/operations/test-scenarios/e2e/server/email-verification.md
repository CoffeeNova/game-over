# Email verification (server)

Endpoints: `POST /api/v1/registrations`, `GET /verify-email?token=<token>&locale=<locale>`, `POST /verify-email?locale=<locale>` (form field `token`), all anonymous. Emails are read from Mailpit (HTTP API on port 8025). Source story: [E02-F01-S02](../../../../backlog/epics/E02-identity.md). Format: [catalog README](../README.md). Registration scenarios: [registration.md](registration.md).

Each scenario uses a fresh, unique email (for example `e2e-<random>@example.com`) so runs do not depend on each other. The verification link is the first URL on the `verify-email` path in the message's text body; the token is its `token` query value, and its `locale` query value is the registration's language. The Confirm button of the page posts that token as the form field `token` to the form's `action`, which carries the page's `locale`.

### SRV-VER-01 Register, open the link, confirm

Status: Planned: E15-F02-S01
Source: E02-F01-S02

Preconditions:
- No account exists for the email.

Steps:
- Given a new email and the password `maple7tree`
- When the client posts the registration with `locale` `en-US`
- Then the response is `202 Accepted` with an empty body
- And Mailpit holds exactly one message to the email, with a subject, a plain-text body, an HTML body, and a link to `<PublicBaseUrl>/verify-email?token=<token>&locale=en-US`
- When the client opens the link with `GET`
- Then the response is `200` with an HTML page that has a Confirm form, and the headers `Content-Security-Policy`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, and `Cache-Control: no-store`
- When the client opens the link with `GET` a second time
- Then the page is the same: opening it did not use the token up
- When the client posts the token as a form to the `action` of the page's form (`/verify-email?locale=en-US`)
- Then the response is `200` with the success page and the same headers

Observation: responses and the Mailpit message. The account state (email verified, the registration's password and locale applied) cannot be seen through the API yet. Until sign-in exists (E02-F02-S01: signing in with `maple7tree` works), a read-only database query checks that the account's email is confirmed and has a password hash, and that no pending registration remains.

### SRV-VER-02 A reused link is rejected

Status: Planned: E15-F02-S01
Source: E02-F01-S02

Preconditions:
- SRV-VER-01 has run: the link was confirmed once.

Steps:
- When the client posts the same token to `POST /verify-email` again
- Then the response is `200` with the invalid-link page, not the success page
- When the client posts a token that was never issued (43 characters of URL-safe Base64)
- Then the response is the same invalid-link page
- When the client posts an empty `token`
- Then the response is the same invalid-link page

Observation: responses only. The page text comes from the localized resources; compare it with the page of the first confirm, not with a literal string in the contract. Expired links (24 hours) are covered by integration tests with a controlled clock, not here: an automated run cannot wait for them.

### SRV-VER-03 A verified account gets the notice, not a link

Status: Planned: E15-F02-S01
Source: E02-F01-S02

Preconditions:
- An account for the email is verified through SRV-VER-01 with the password `maple7tree`.

Steps:
- Given the same email and a different password `birch4leaf`
- When the client posts the registration
- Then the response is `202 Accepted` with an empty body, equal in status, headers (except `Date`), and body to the first registration
- And Mailpit holds one new message to the email: the "account already exists" notice, which contains no `verify-email` link
- And the account still uses the password `maple7tree`

Observation: responses and Mailpit. The kept password becomes observable when sign-in exists (E02-F02-S01: `maple7tree` works, `birch4leaf` fails). Until then no end-to-end check exists; the nearest checks are the integration tests of the registration flow.

### SRV-VER-04 The fourth email within 10 minutes is not sent

Status: Planned: E15-F02-S01
Source: E02-F01-S02

Preconditions:
- No account exists for the email. Mailpit holds no message to it.

Steps:
- When the client posts four registrations for the email within 10 minutes, each with a different valid password
- Then every response is `202 Accepted` with an empty body, with equal status, headers (except `Date`), and body
- And Mailpit holds exactly three messages to the email, each with its own link

Observation: responses and Mailpit. Wait a few seconds after the last request before counting, because the API sends from a queue. The limit window is 10 minutes, so the four requests must finish inside it. The global caps (50 per hour, 200 per day by default) are not tested here: they are shared by every scenario of a run and are covered by integration tests.

### SRV-VER-05 Two registrations, each link activates its own password

Status: Planned: E15-F02-S01 (observable after E02-F02-S01)
Source: E02-F01-S02

Preconditions:
- No account exists for the email.

Steps:
- Given a new email
- When the client posts the registration with `maple7tree`, then with `birch4leaf`
- Then both responses are `202 Accepted`, and Mailpit holds two messages with different tokens
- When the client confirms the token of the second message (`birch4leaf`)
- Then the response is the success page
- When the client confirms the token of the first message (`maple7tree`)
- Then the response is the invalid-link page: confirming one link deletes all other pending registrations of the account
- And signing in with `birch4leaf` works and signing in with `maple7tree` fails

Observation: the last step needs sign-in (E02-F02-S01). Until then the scenario stops after the two confirm responses, and a read-only database query can check that the account has a password hash and no pending registration. This scenario shows the accepted M1 residual risk: the owner may confirm a stranger's link ([security](../../../../architecture/security-and-privacy.md) section 4, closed by E02-F01-S04).

### SRV-VER-06 The pages use the registration's language

Status: Planned: E15-F02-S01
Source: E02-F01-S02

Preconditions:
- No account exists for the email.

Steps:
- Given a new email and the password `maple7tree`
- When the client posts the registration with `locale` `ru-RU`
- Then Mailpit holds one message in Russian, with a link that ends in `&locale=ru-RU`
- When the client opens the link with `GET` and the header `Accept-Language: en-US`
- Then the page has `<html lang="ru-RU">` and its form `action` is `/verify-email?locale=ru-RU`
- When the client posts the token as a form to that `action` with `Accept-Language: en-US`
- Then the success page has `<html lang="ru-RU">`
- When the client opens `GET /verify-email?token=<token>&locale=xx` with `Accept-Language: fr-FR`
- Then the page has `<html lang="fr-FR">`: an unsupported `locale` falls back to the browser language

Observation: responses and Mailpit. Compare the `lang` attribute, not page text, so the scenario does not depend on translations.
