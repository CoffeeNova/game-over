# ADR-0008: ASP.NET Core Identity and OpenIddict

Status: Proposed

## Context

Everything server-side must run in containers and be portable, so a cloud identity service is not preferred. We need parent login for the web panel now and for mobile apps later, and a pairing flow for PCs where the PC shows a code and a parent confirms it elsewhere.

## Decision

- ASP.NET Core Identity for parent accounts (users, password hashing, lockout, email confirmation, TOTP).
- External login with Google and Microsoft (Identity external providers) in the MVP; Apple and others later.
- OpenIddict ([docs](https://documentation.openiddict.com/)) embedded in the API as the OAuth 2.0 / OpenID Connect server:
  - authorization code with PKCE for the web panel and future mobile apps;
  - device authorization grant (RFC 8628) for PC pairing;
  - refresh tokens with rotation.
- Token signing keys stored as secrets and rotated by procedure.

Support for every required flow in the chosen OpenIddict version must be confirmed by a spike before implementation.

## Alternatives

- Microsoft Entra External ID: 50,000 MAU free ([pricing](https://azure.microsoft.com/en-us/pricing/details/microsoft-entra-external-id/)), less security code to own, but an Azure dependency and harder user migration.
- Keycloak container: full-featured but memory-heavy for a 1 GiB VM.
- Custom token code: rejected, security risk.

## Consequences

- Standard protocols, so clients do not care where the identity server runs.
- We own security-sensitive configuration; it needs focused tests and review.
