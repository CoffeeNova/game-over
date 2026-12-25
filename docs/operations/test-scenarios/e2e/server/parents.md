# Parent accounts (server)

Endpoints: `POST /api/v1/parents` and `GET /api/v1/parents/me`. Source: [E02-F05-S06](../../../../backlog/epics/E02-identity.md). Format: [catalog README](../README.md). Setup: [local development](../../../server-development.md#identity-provider).

Run the API on the host or as the compose `api` container (after the bootstrap's `apply` wrote its settings into `deploy/compose/.env`). Obtain a `web-panel` access token using authorization code with PKCE and scopes `openid profile email urn:zitadel:iam:org:project:id:<project ID>:aud`; exchange the code with the client secret from User Secrets. Do not commit or share the token, client secret, or authorization code.

### SRV-PAR-01 Create and read a parent account

Status: Automated: SRV_PAR_01_GetParentsMe_ReturnsNotFound_WhenParentHasNoAccount, SRV_PAR_01_PostParents_ReturnsCreated_WhenAccountIsNew
Source: E02-F05-S06

Preconditions:
- The dev compose is running, the bootstrap is applied, and the API is running on the host or as the compose `api` container.
- A verified provider user with no Game Over parent account has a `web-panel` access token.

Steps:
- When the client sends `GET /api/v1/parents/me` with the access token
- Then the response is `404 Not Found`
- When the client sends `POST /api/v1/parents` with the same access token
- Then the response is `201 Created`, `Location` is `/api/v1/parents/me`, and the body contains `parentId` and `emailVerified: true`
- When the client sends `GET /api/v1/parents/me` with the same access token
- Then the response is `200 OK` with the same parent ID and `emailVerified: true`

Observation: HTTP responses from the API.

### SRV-PAR-02 Creating twice returns the same account

Status: Automated: SRV_PAR_02_PostParents_ReturnsSameAccount_WhenAccountExists
Source: E02-F05-S06

Preconditions:
- SRV-PAR-01 created an account and its access token is still valid.

Steps:
- When the client sends `POST /api/v1/parents` again with the same access token
- Then the response is `200 OK` with the parent ID returned by the first request

Observation: HTTP responses from the API.

### SRV-PAR-03 A token issued to another client is rejected

Status: Automated: SRV_PAR_03_PostParents_ReturnsUnauthorized_WhenTokenIsOfOtherClient, SRV_PAR_03_GetParentsMe_ReturnsUnauthorized_WhenTokenIsOfOtherClient
Source: E02-F05-S06

Preconditions:
- The dev provider has another client in the same project that can obtain a JWT access token with the project audience.
- The API is running on the host or as the compose `api` container, with `web-panel` as its configured parent client.

Steps:
- Given a token issued to the other client with the project audience
- When the client sends `POST /api/v1/parents` and `GET /api/v1/parents/me` with that token
- Then each response is `401 Unauthorized`

Observation: HTTP responses from the API.

### SRV-PAR-04 The parent's verified email is copied

Status: Automated: SRV_PAR_04_PostParents_CopiesEmail_WhenAccountIsNew, SRV_PAR_04_PostParents_CopiesNewEmail_WhenEmailChanged
Source: E02-F01-S06

Preconditions:
- The dev compose is running and the bootstrap is applied.
- A provider user whose email is verified has a `web-panel` access token and no Game Over parent account.

Steps:
- When the client sends `POST /api/v1/parents` with the access token
- Then the response is `201 Created`
- When the parent creates a family and the client sends `GET /api/v1/families/{familyId}`
- Then the parent's entry in `members` holds the user's email
- When the email of the user is changed and verified again in the provider, a new access token is obtained, and the client sends `POST /api/v1/parents` with it
- Then the response is `200 OK` with the same parent ID
- And `GET /api/v1/families/{familyId}` shows the new email

Observation: HTTP responses from the API.

### SRV-PAR-05 The parent's login is copied

Status: Automated: SRV_PAR_05_PostParents_CopiesFirstName_WhenTokenHasProfileScope, SRV_PAR_05_PostParents_UpdatesLogin_WhenFirstNameChanged, SRV_PAR_05_PostParents_KeepsLogin_WhenTokenHasNoProfileScope
Source: E02-F01-S08

Preconditions:
- The dev compose is running and the bootstrap is applied.
- A provider user with first name `Pat` and no Game Over parent account has a `web-panel` access token obtained with the `profile` scope.

Steps:
- When the client sends `POST /api/v1/parents` with the access token
- Then the response is `201 Created` and the body contains `login: "Pat"`
- When the client sends `GET /api/v1/parents/me` with the same access token
- Then the response is `200 OK` with `login: "Pat"`
- When the user's first name is changed to `Sam` in the provider, a new access token is obtained, and the client sends `POST /api/v1/parents` with it
- Then the response is `200 OK` with the same parent ID and `login: "Sam"`
- When a new access token is obtained without the `profile` scope and the client sends `POST /api/v1/parents` with it
- Then the response is `200 OK` with `login: "Sam"` (the copy is kept)

Observation: HTTP responses from the API. Zitadel documents that `given_name` is never in its access tokens ([claims](https://zitadel.com/docs/apis/openidoauth/claims)), so the API reads it from userinfo; decoding the access token shows no `given_name`.
