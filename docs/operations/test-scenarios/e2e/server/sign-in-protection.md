# Sign-in protection (server)

The parent identity provider of the dev compose is Zitadel with Login V2 ([ADR-0024](../../../../architecture/decisions/0024-external-identity-provider.md)). Source story: [E02-F02-S03](../../../../backlog/epics/E02-identity.md). Format: [catalog README](../README.md). Setup: [local development](../../../local-development.md#identity-provider).

Use fresh, unique emails. Pace password steps at least 10 seconds apart except where a scenario says otherwise.

### SRV-SIG-01 Wrong password and unknown email show the same page

Status: Planned: E02-F02-S03
Source: E02-F02-S03

Preconditions:
- A verified parent exists, and the unknown email has no account.

Steps:
- When a sign-in for the verified parent submits a wrong password
- And a sign-in for the unknown email reaches the password page and submits a password
- Then the resulting page paths, excluding query values, visible error text, inputs, and buttons are equal

Observation: Login V2 paths and visible page content.

### SRV-SIG-02 Registration with an existing email

Status: Planned: E02-F02-S03
Source: E02-F02-S03

Preconditions:
- A verified parent and a fresh email exist.

Steps:
- When registration is attempted with the existing email and separately with the fresh email
- Then record and assert the resulting pages and messages for both attempts
- And the owner's original password still signs in
- If a second account is created, stop and ask the owner

Observation: Login V2 pages and sign-in. A registration error revealing the existing account is a hypothesis for Zitadel v4.22.0, not yet verified.

### SRV-SIG-03 An unverified account cannot finish a later sign-in

Status: Planned: E02-F02-S03
Source: E02-F02-S03

Steps:
- Given a newly registered parent whose emailed code has not been entered
- When a fresh browser context starts an authorization and submits the email and correct password
- Then the verification code page appears again and no redirect with an authorization code follows

Observation: Login V2 page and browser redirects.

### SRV-SIG-04 No password lockout

Status: Planned: E02-F02-S03
Source: E02-F02-S03

Preconditions:
- A verified parent exists.

Steps:
- When ten wrong passwords are submitted with the required pacing
- And the correct password is submitted
- Then sign-in continues

Observation: Login V2 responses and browser redirects. The run takes about two minutes with Zitadel's delay after the ninth failure.

### SRV-SIG-05 Registration before the email owner

Status: Planned: E02-F02-S03
Source: E02-F02-S03

Steps:
- Given a stranger registers the owner's email with first name `Squatter` and password `Stranger9pass`, and stops at the verification page
- When the owner requests a password reset
- If a reset email arrives, the owner sets `Maple7tree`, the stranger's password is refused, and the owner completes sign-in, entering a verification code if asked
- And record whether the reset verifies the email and the owner's userinfo `given_name`, expected to be `Squatter`
- If no reset email arrives, assert that outcome and that the stranger's password still works, then ask the owner about the residual risk

Observation: Mailpit messages, Login V2 pages, redirects, and userinfo.

### SRV-SIG-06 Sign-out ends the provider session

Status: Planned: E02-F02-S03
Source: E02-F02-S03

Steps:
- Given a signed-in parent and the returned `id_token`
- When a second authorization starts in the same context
- Then it redirects with an authorization code without asking for the password
- When the browser follows the provider's end-session endpoint with `id_token_hint` and the registered post-logout redirect URI
- And a third authorization starts in the same context
- Then Login V2 appears and no authorization code is returned until the password is entered

Observation: Login V2 pages and browser redirects.
