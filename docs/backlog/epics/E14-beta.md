# E14 Closed beta program

Goal: onboard about 10 families, learn from them, and decide on public launch.

| ID | Feature | Description | Release | Priority | Depends on |
|---|---|---|---|---|---|
| E14-F01 | Invite-only registration | Sign-up allowed only with a beta invite code issued by the owner | MVP | Must | E02-F05 |
| E14-F02 | Feedback channel | In-panel feedback form and a "report a problem" action in the agent tray | MVP | Should | E09-F01, E07-F02 |
| E14-F03 | Beta exit criteria | Owner-defined criteria for public launch (stability, bypass reports, satisfaction), tracked in `docs/product/` | MVP | Should | |

Notes on E14-F01 ([ADR-0024](../../architecture/decisions/0024-external-parent-identity-provider.md)): sign-up happens at the parent identity provider. Either provider sign-up stays open and the API requires a valid invite code before the first family is created, or provider sign-up is closed and the API creates provider accounts on invitation through the provider adapter. Decided when the story is written.
