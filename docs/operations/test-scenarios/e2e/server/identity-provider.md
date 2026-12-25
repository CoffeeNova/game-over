# Identity provider (server)

The parent identity provider of the dev compose: Zitadel with Login V2 behind the Traefik proxy at `http://localhost:8080` ([ADR-0024](../../../../architecture/decisions/0024-external-identity-provider.md)). The flows run through the provider's OAuth endpoints and Login V2 pages, as a browser would; emails are read from Mailpit (HTTP API on port 8025). Source story: [E02-F05-S02](../../../../backlog/epics/E02-identity.md). Format: [catalog README](../README.md). Setup: [local development](../../../server-development.md#identity-provider).

Each scenario uses a fresh, unique email (for example `e2e-<random>@example.com`) so runs do not depend on each other. Wait at least 10 seconds between two password steps from the same machine unless the scenario says otherwise: the proxy allows one per 10 seconds per client IP.

### SRV-IDP-01 Sign-in after registration needs the emailed code

Status: Automated: SRV_IDP_01_SignIn_AsksForEmailedCode_WhenAccountIsNew
Source: E02-F05-S02

Preconditions:
- The dev compose runs and the bootstrap was applied.
- No account exists for the email.

Steps:
- Given an authorization request of the `web-panel` client (`response_type=code`, `scope=openid email`, `code_challenge_method=S256`, a redirect URI from the bootstrap)
- When the browser follows it to Login V2 and registers with the email, a first and last name, and the password `Maple7tree`
- Then Login V2 shows the page that asks for the verification code, not the redirect back to the client
- And Mailpit holds one message to the email with a verification code
- When the browser enters a wrong code
- Then Login V2 refuses it and still asks for the code
- When the browser enters the code from the email
- Then Login V2 redirects to the client's redirect URI with an authorization `code`

Observation: the browser's pages and redirects and the Mailpit message. This guards the undocumented `EMAIL_VERIFICATION=true` switch of the login container: without it, the redirect with a `code` follows the password step directly.

### SRV-IDP-02 A second password attempt within 10 seconds gets 429

Status: Automated: SRV_IDP_02_SubmitPassword_ReturnsTooManyRequests_WhenSecondAttemptIsWithinTenSeconds
Source: E02-F05-S02

Preconditions:
- A verified parent account exists for the email.

Steps:
- Given the Login V2 password page of a sign-in for the email
- When the browser submits a wrong password
- Then Login V2 answers with its normal "wrong password" result
- When the browser submits another password within 10 seconds from the same IP
- Then the proxy answers `429 Too Many Requests`
- When the browser submits the correct password more than 10 seconds after the last attempt
- Then the sign-in continues

Observation: status codes seen by the browser. The same limit applies to the Session API (`/v2/sessions`, `/zitadel.session.v2.SessionService/`): two `POST /v2/sessions` requests within 10 seconds from one IP get `401` or `400` for the first and `429` for the second, without a valid token.

### SRV-IDP-03 Login V1 is closed

Status: Automated: SRV_IDP_03_GetLoginV1_ReturnsForbidden_WhenProxyIsConfigured
Source: E02-F05-S02

Steps:
- When a client sends `GET http://localhost:8080/ui/login/login`
- Then the proxy answers `403 Forbidden`

Observation: the status code.

### SRV-IDP-04 The bootstrap is idempotent

Status: Automated: SRV_IDP_04_Apply_ChangesNothing_WhenBootstrapWasApplied
Source: E02-F05-S02

Preconditions:
- The bootstrap was applied once.

Steps:
- When the bootstrap is applied again
- Then it exits with code 0 and reports every object as unchanged
- And the instance has one project `GameOver`, one application `web-panel`, one machine user `gameover-api` with one key, and one SMTP provider `Mailpit`
- And the User Secrets keep the same client ID, client secret, and service account key
- And `IdentityProvider:ParentClientId` in the API's User Secrets matches `Oidc:ClientId` in the panel host's User Secrets

Observation: the bootstrap's output, the Zitadel console, and `dotnet user-secrets list --id gameover-host` and `--id gameover-web-host`.
