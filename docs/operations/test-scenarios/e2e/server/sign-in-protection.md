# Sign-in protection (server)

The parent identity provider of the dev compose is Zitadel with Login V2 ([ADR-0024](../../../../architecture/decisions/0024-external-identity-provider.md)). Source story: [E02-F02-S03](../../../../backlog/epics/E02-identity.md). Format: [catalog README](../README.md). Setup: [local development](../../../server-development.md#identity-provider).

Use fresh, unique emails. Pace password steps at least 10 seconds apart except where a scenario says otherwise.

### SRV-SIG-01 Wrong password and unknown email show the same page

Status: Automated: `SRV_SIG_01_SubmitPassword_ShowsSamePage_WhenPasswordIsWrongOrEmailIsUnknown`
Source: E02-F02-S03

Preconditions:
- A verified parent exists, and the unknown email has no account.

Steps:
- When a sign-in for the verified parent submits a wrong password
- And a sign-in for the unknown email reaches the password page and submits a password
- Then the resulting page paths, excluding query values, visible error text, inputs, and buttons are equal

Observation: Login V2 paths and visible page content.

### SRV-SIG-02 Registration with an existing email

Status: Automated: `SRV_SIG_02_Register_ShowsRefusal_WhenEmailAlreadyExists`
Source: E02-F02-S03

Preconditions:
- A verified parent exists.

Steps:
- When registration is attempted with the existing email
- Then the registration password page shows an error without a code input or authorization redirect, and no new email arrives
- And the owner's original password still signs in
- A fresh email reaches the verification page in `SRV-IDP-01`

Observation: Login V2 reveals that the email has an account. The automated test does not prove that no second account exists. A one-time read of Zitadel v4.22.0 `projections.users14` on 2026-12-17 found exactly one user for the email.

### SRV-SIG-03 An unverified account cannot finish a later sign-in

Status: Automated: `SRV_SIG_03_SubmitPassword_AsksForCode_WhenEmailIsUnverified`
Source: E02-F02-S03

Steps:
- Given a newly registered parent whose emailed code has not been entered
- When a fresh browser context starts an authorization and submits the email and correct password
- Then the verification code page appears again and no redirect with an authorization code follows

Observation: Login V2 page and browser redirects.

### SRV-SIG-04 No password lockout

Status: Automated: `SRV_SIG_04_SubmitPassword_ContinuesSignIn_WhenTenWrongPasswordsPreceded`
Source: E02-F02-S03

Preconditions:
- A verified parent exists.

Steps:
- When ten wrong passwords are submitted with the required pacing
- And the correct password is submitted
- Then sign-in continues

Observation: Login V2 responses and browser redirects. The run takes about two minutes with Zitadel's delay after the ninth failure.

### SRV-SIG-05 Registration before the email owner

Status: Automated: `SRV_SIG_05_ResetPassword_RecoversEmail_WhenStrangerRegisteredItFirst`
Source: E02-F02-S03

Steps:
- Given a stranger registers the owner's email with first name `Squatter` and password `Stranger9pass`, and stops at the verification page
- When the owner requests a password reset and sets `Maple7tree` with the emailed code
- Then a fresh sign-in asks for an email verification code, which completes sign-in
- And userinfo reports `email_verified` as true and `given_name` as `Squatter`
- And the stranger's password is refused in a fresh context

Observation: Mailpit messages, Login V2 pages, redirects, and userinfo.

### SRV-SIG-06 Sign-out ends the provider session

Status: Automated: `SRV_SIG_06_SignIn_AsksForPassword_WhenProviderSessionEnded`
Source: E02-F02-S03

Steps:
- Given a signed-in parent and the returned `id_token`
- When a second authorization starts in the same context
- Then it redirects with an authorization code without asking for the password
- When the browser follows the provider's end-session endpoint with `id_token_hint` and the registered post-logout redirect URI
- And a third authorization starts in the same context
- Then Login V2 shows the account list and no authorization code is returned
- And choosing the account opens the password page without returning an authorization code

Observation: Login V2 pages and browser redirects.
