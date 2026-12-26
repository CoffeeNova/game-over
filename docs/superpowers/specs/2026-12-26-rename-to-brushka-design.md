# Rename the product to Brushka

Story: E01-F01-S13
Communication: comm/e01-f01-s13

## Intent

The product is called Brushka. The old name disappears from the code, the repository, and everything a user, developer, or operator sees. It is done now because no production, no Azure environment, and no installed client exists: later the names of databases, resource groups, and the Windows service would need a migration.

- Goals: one name everywhere; no change in behavior; file history that survives the rename.
- Non-goals: DNS, custom domains, logo, visual identity, renaming anything that does not carry the product name (event names, module names, database schemas).
- Anti-goals: compatibility code for the old name, weakened architecture tests, a refactoring or text improvement hidden in a diff of about 1,500 files.

## Name mapping

Replaced in this order, case-sensitive, in tracked paths and contents:

| Old | New |
|---|---|
| `Game Over` | `Brushka` |
| `GameOver` | `Brushka` |
| `GAMEOVER` | `BRUSHKA` |
| `gameover` | `brushka` |
| `game-over` | `brushka` |

Consequences worth naming: User Secrets IDs `brushka-host` and `brushka-web-host`, cookie `__Host-Http-brushka`, compose project `brushka-dev`, databases `brushka` and `brushka_test`, Zitadel project and organization `Brushka`, machine user `brushka-api`, dev sender `no-reply@brushka.local`, contract file `brushka-api-v1.json`, test VM `brushka-win11`.

The old name stays only in these places (exemptions):

1. `docs/superpowers/`.
2. The section of story E01-F01-S13 in `docs/backlog/epics/E01-platform.md`.
3. The new ADR-0033.

Done stories and ADRs are rewritten too, so a note about an old pull request may name a project by its new name. The acceptance criteria require it.

## Approaches

| Approach | Trade-off |
|---|---|
| **A. One-off script, then hand edits in separate commits (chosen by the owner)** | Repeatable: when `main` changes, run it again. Hand edits stay reviewable. The script does not understand text, so the documents need a read |
| B. Rename in the IDE | Understands C#, but misses YAML, scripts, documents, and strings; many manual steps, hard to repeat |
| C. Several pull requests | Smaller diffs, but `main` lives with two names and the architecture tests, which expect one prefix, would have to change temporarily |

The script is not committed. Its text is in the plan.

## What a trial run showed

The script ran on a scratch clone of `main` at `9859e74`:

- 1,396 paths and 1,473 files changed. Nothing was left outside `docs/superpowers/`. The trial also rewrote the section of this story, which made its mapping table useless; the real script must skip that section.
- `Brushka.slnx` built without warnings. The unit tests, the architecture tests, and the inspection gate passed. Integration and e2e tests were not run (no Docker).
- CSharpier changed 4 files, fewer than the story expects.
- The API contract differs only in the title. EF Core reported no pending model changes for the seven server contexts and `LocalDbContext`.
- A search found no encryption purpose, mutex, or pipe that depends on the name.

## Decisions

1. **Merge with "Rebase and merge" and two commits** (owner, 2026-12-26). The repository allows only squash. In one squashed commit Git recognizes 1,305 of the 1,396 moves at its default 50% similarity; 91 small files would lose their history in `git log --follow`. With the moves in a commit of their own it recognizes all of them.
   - Commit 1 contains only the moved paths and does not build. `git bisect` has to skip it (accepted by the owner).
   - Commit 2 contains everything else.
   - Both subjects start with the story ID, like the pull request titles on `main`.
   - Rebase, not a merge commit, because the ruleset `Protect main` requires a linear history.
2. **The branch is reshaped after the review.** During the review it keeps its normal commits, so hand edits are visible on their own. Before the merge the two commits are built from the reviewed state. The resulting tree must be identical to the reviewed one. This needs one `git push --force-with-lease` of the story branch, the only exception to the no-force-push rule of the review skill.
3. **Moves by script instead of `git mv`** (my call). Git stores no renames, so the result is the same as with `git mv`; the check is that Git reports every path of commit 1 as `R100`.
4. **No permanent test that bans the old name** (my call). The search is an acceptance check of this story; a test would keep the old name in the code.
5. **Tests written by hand:** the product name in emails of all seven languages (the English subject already has a test), and the default sender name. Everything else is covered by existing tests, whose expected values are renamed with the code.

## Hand edits

- New ADR `docs/architecture/decisions/0033-product-name.md` (Accepted; decided by the owner in the story) and its row in the index. It records the product name, the code name, the mapping table, the exemptions, why there is no compatibility code, and the merge as two commits.
- Phrases that lose their meaning: `AGENTS.md` ("Brushka (code name `Brushka`)") and line 3 of `docs/architecture/overview.md`. Both state that product name and code name are the same and link to ADR-0033.
- ADR-0014 gets the new names from the script and one link to ADR-0033 where it introduces the project names.
- `docs/backlog/README.md`: the line "Next, before any other story: E01-F01-S13 ..." is removed when the story is done. The story gets the status Done and its notes.
- Every changed line of prose (Markdown, resource files, script messages) is read once for broken sentences.

Nothing else is improved on the way.

## Migrations

Migration IDs, file names, and `Up` and `Down` code stay the same. Only namespaces and entity type names in migrations, designer files, and snapshots change. No migration is added.

## Local state

Development state is created again, not migrated. Before the new code runs on a machine with old state, using the old checkout:

1. `dev-test.cs down`, if its environment is up.
2. `docker compose ... --profile api down` without `-v`: the old stack holds the same ports. The old volumes stay until the owner confirms their deletion.
3. `dev-install.cs uninstall`, if the service is installed. It is not installed on the owner's PC (checked on 2026-12-26).
4. Move `deploy/compose/.env` of the main checkout to `.scratch/old-name/`. The old masterkey is still needed as long as the old volumes exist. `bruno/.env` is written again by the bootstrap.

## Acceptance criteria and proof

| Criterion | Proof | Level |
|---|---|---|
| Old name only in the exemptions | `git grep -niE 'game[-_ .]?over'` and the same pattern on `git ls-files` | Command |
| ADR-0033; ADR-0014, overview, `AGENTS.md` use the new name | Review | Document |
| File history traceable; architecture tests change only in names | Commit 1: every path `R100`. Applying the mapping to the old architecture tests and formatting them gives the new ones | Command |
| Migrations unchanged except names, no pending changes | The same comparison for the migration folders; `dotnet ef migrations has-pending-model-changes` for all seven server contexts and `LocalDbContext`; migration tests | Command, integration (existing) |
| Contract differs only in the title | `diff` of the old and new file; `OpenApiTests` | Command, integration (existing) |
| Claims and identity types | `ParentPrincipalExtensionsTests`, `DevicePrincipalExtensionsTests`, `CallerResolverTests`; `ParentAuthorizationTests`, `DeviceTokenTests`, `DeviceTokenSeparationTests`, `CallerIdentityRequirementTests`, `BearerValidationTests`, including forged and upper-case claims, with literal new values. Cross-family tests stay green | Unit and integration (existing) |
| Emails and panel show Brushka | New: exact verification subject per language, name in the text of both email kinds per language (unit); default sender name (integration, because the options class is internal to Infrastructure). Panel: page title and heading, looked at in the browser during the sign-in check | Unit, integration, manual |
| Windows service under the new name | `ServiceHostPathsTests`; install, start, event log, uninstall on the test VM | Integration (existing), manual |
| Documented setup works, a parent signs in, e2e passes | Setup from `server-development.md` with new volumes, User Secrets, and `.env`; sign-in at the panel; server e2e suite | Manual, e2e |
| Build, tests, format, inspection, workflows; image `brushka-api` | Local definition of done; pull request checks; `e2e.yml` started by hand on the branch. The image is pushed only from `main`, so the owner checks it after the merge | CI |
| Repository `brushka` and links | Links change in this pull request and work after the owner renames the repository | Owner step |

## Owner steps

The merge settings are already changed (2026-12-26, by the design session at the owner's request): rebase merging is allowed in the repository settings and in the ruleset `Protect main`, next to squash. Until this pull request is merged, merge anything else with squash.

Before the merge: after the review, have the branch reshaped (last task of the plan), wait for the checks, then use "Rebase and merge". Do not squash.

Right after the merge:

1. Allow only squash again, in the repository settings (Allow rebase merging off) and in the ruleset `Protect main` (rule for pull requests, allowed merge methods). An agent can do it with `gh api` when asked.
2. Rename the repository on GitHub to `brushka`; run `git remote set-url origin https://github.com/CoffeeNova/brushka.git`.
3. Check that the `Images` workflow published `brushka-api`, set the package to public if GitHub created it as private, and delete `gameover-api`.
4. In the main checkout, delete the leftover `GameOver.*` folders (only `bin` and `obj` remain).
5. Rename the test VM: `Rename-VM gameover-win11 brushka-win11`.
6. Confirm the deletion of the old Docker volumes, then delete them, the backup of the old `.env` in `.scratch/old-name/`, and the User Secrets folders `gameover-host` and `gameover-web-host`.

## Approvals

- ADR-0033: required by the story, approved by the owner with this spec.
- Temporary change of the merge settings and one force push of the story branch: approved by the owner.
- Moves by script instead of the `git mv` that the story names (decision 3): approved by the owner with this spec, recorded in the story notes.
- No new dependency, no new data about children, no hosting cost, no change of a rule beyond names.

## Left to the developer

The wording of ADR-0033 and of the corrected phrases, and the order of the manual checks.
