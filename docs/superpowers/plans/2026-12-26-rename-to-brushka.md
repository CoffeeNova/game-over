# Rename the product to Brushka: Implementation Plan

Story: E01-F01-S13

Communication: branch `comm/e01-f01-s13`, file `communication.md`, script `.agents/scripts/story-comm.sh`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the old product name with Brushka in every tracked path and file without changing behavior.

**Architecture:** A one-off Python script moves the paths and replaces the contents in two separate commits. Tests, documents, and corrections follow as small commits that a reviewer can read. After the review the branch is reshaped into two commits, so that Git keeps the history of every file.

**Tech Stack:** Python 3 (script only, not committed), .NET 11, CSharpier, Docker Compose, Hyper-V.

**Spec:** `docs/superpowers/specs/2026-12-26-rename-to-brushka-design.md`

## Global Constraints

- Mapping, case-sensitive, in this order: `Game Over` to `Brushka`, `GameOver` to `Brushka`, `GAMEOVER` to `BRUSHKA`, `gameover` to `brushka`, `game-over` to `brushka`.
- The old name stays only in `docs/superpowers/`, in the section E01-F01-S13 of `docs/backlog/epics/E01-platform.md`, and in `docs/architecture/decisions/0033-product-name.md`.
- No compatibility code, no refactoring, no text improvement beyond sentences the rename broke.
- Architecture tests change only in names and formatting. Migration IDs, file names, `Up`, and `Down` do not change. No migration is added.
- `docs/superpowers/` is never mentioned in the ADR, the backlog, or the pull request.
- Markdown: no hard wraps, no em-dashes.
- Work in the worktree of the branch `refactor/e01-f01-s13-rename-to-brushka`. Run `dotnet` from `src/`.

## Review Focus

- A second run of the script, or a run after merging `main`: it must not damage the mapping tables of the story and of ADR-0033. The script skips both. Covered in Task 1, step 6 and Task 7, step 1.
- An email in a language other than English still shows the old name or a broken subject. Covered in Task 2.
- A forged claim with the new name in upper case is accepted. Covered by the existing tests with literal values, checked in Task 1, step 7.
- Someone with old development state starts the new stack: ports are taken and the masterkey does not fit. Covered in Task 5, steps 1 and 2.
- The reshaped branch loses a review fix. Covered in Task 7, step 3 (identical trees).

---

### Task 1: Mechanical rename

**Files:**
- Create, untracked: `.scratch/rename.py` (`.scratch/` is git-ignored)
- Modify: all tracked files outside the exemptions

**Produces:** the script, used again in Tasks 4 and 7; the solution `src/Brushka.slnx`.

- [ ] **Step 1: Confirm the starting point**

Run `git fetch origin`, then `git log --oneline HEAD..origin/main`. If it lists commits, run `git merge origin/main`. Then `gh pr list --state open`: if another story has an open pull request, stop and ask the owner.

- [ ] **Step 2: Create `.scratch/rename.py`**

```python
"""One-off rename for E01-F01-S13. Usage: python rename.py <repository> paths|contents"""
import os
import subprocess
import sys

PAIRS = [
    (b"Game Over", b"Brushka"),
    (b"GameOver", b"Brushka"),
    (b"GAMEOVER", b"BRUSHKA"),
    (b"gameover", b"brushka"),
    (b"game-over", b"brushka"),
]
KEPT = (b"docs/superpowers/", b"docs/architecture/decisions/0033-product-name.md")
EPIC = b"docs/backlog/epics/E01-platform.md"
STORY = b"### E01-F01-S13 "


def rename(data):
    for old, new in PAIRS:
        data = data.replace(old, new)
    return data


def rename_epic(data):
    start = data.index(STORY)
    end = data.index(b"\n### ", start)
    return rename(data[:start]) + data[start:end] + rename(data[end:])


root = os.fsencode(sys.argv[1])
mode = sys.argv[2]
listing = subprocess.run(["git", "-C", sys.argv[1], "ls-files", "-z"], check=True, capture_output=True).stdout
files = [path for path in listing.split(b"\0") if path and not path.startswith(KEPT)]
count = 0
for path in files:
    source = os.path.join(root, path)
    if mode == "paths":
        if rename(path) != path:
            target = os.path.join(root, rename(path))
            os.makedirs(os.path.dirname(target), exist_ok=True)
            os.rename(source, target)
            count += 1
    elif mode == "contents":
        with open(source, "rb") as stream:
            data = stream.read()
        updated = rename_epic(data) if path == EPIC else rename(data)
        if updated != data:
            with open(source, "wb") as stream:
                stream.write(updated)
            count += 1
    else:
        sys.exit("mode must be paths or contents")
print(mode, count)
```

- [ ] **Step 3: Move the paths and commit**

From the repository root:

```
python .scratch/rename.py . paths
git add -A
git commit -m "refactor: Move projects and files to the Brushka names"
git diff --name-status -M -l0 HEAD~1 HEAD
```

Expected: every line of the last command starts with `R100` (1,396 lines on `9859e74`).

- [ ] **Step 4: Replace the contents and commit**

```
python .scratch/rename.py . contents
git add -A
git commit -m "refactor: Rename the product to Brushka"
```

Delete old folders that hold only build output: list them with `git clean -ndX src`, then run `git clean -fdX src`.

- [ ] **Step 5: Format and commit**

From `src/`: `dotnet tool restore`, `dotnet csharpier format .`, then `dotnet csharpier format --config-path .csharpierrc ../deploy/compose/scripts` and the same for `../deploy/windows`, because `.` does not reach the scripts. Check all three with `check` instead of `format`. Commit as `style: Format the renamed code`. Expected: about 4 files under `src/`, line joins only.

- [ ] **Step 6: Check that only exemptions keep the old name**

```
git grep -niE "game[-_ .]?over" -- ":!docs/superpowers"
git ls-files ":!docs/superpowers" | grep -iE "game[-_ .]?over"
```

Expected: the first command lists only lines of the section E01-F01-S13 in `docs/backlog/epics/E01-platform.md`, with its mapping table unchanged; the second prints nothing. Run `python .scratch/rename.py . contents` again: it prints `contents 0`.

- [ ] **Step 7: Build and test**

From `src/`:

```
dotnet build Brushka.slnx
dotnet test --solution linux.slnf
dotnet test --solution windows.slnf
dotnet test --project tests/fitness/Brushka.QualityTests/Brushka.QualityTests.csproj
```

Expected: no warnings, no failures. Look into `ParentAuthorizationTests`, `DeviceTokenTests`, `DeviceTokenSeparationTests`, and `CallerIdentityRequirementTests`: they contain the literals `brushka_parent_id`, `BRUSHKA_PARENT_ID`, `brushka_device_id`, `BRUSHKA_DEVICE_ID`, `Brushka.Parent`, and `Brushka.Device`, not constants of the product.

- [ ] **Step 8: Check models and contract**

With `Database__ConnectionString` set to `Host=localhost;Database=x` (no connection is made), for each of Identity, Families, Devices, Policies, Notifications, Security, Usage:

```
dotnet ef migrations has-pending-model-changes --project server/modules/<module>/Brushka.<Module>.Infrastructure --startup-project server/host/Brushka.Host --context <Module>DbContext
dotnet ef migrations has-pending-model-changes --project windows/Brushka.Windows.Infrastructure --startup-project windows/Brushka.Windows.Infrastructure --context LocalDbContext
```

Expected each time: `No changes have been made to the model since the last migration.` (a warning about the Windows target framework is normal for the last one).

`git diff --no-index` between the output of `git show origin/main:src/server/host/openapi/gameover-api-v1.json` and `server/host/openapi/brushka-api-v1.json` shows one changed line: the title, now `Brushka API`. `git status` is clean after the build, so the generated contract equals the committed one.

---

### Task 2: Tests for the name in emails

**Files:**
- Test: `src/tests/unit/Brushka.Notifications.UnitTests/Email/EmailRendererTests.cs`
- Test: `src/tests/integration/Brushka.Notifications.IntegrationTests/Email/MailKitEmailTransportTests.cs`

- [ ] **Step 1: Add the unit tests to `EmailRendererTests`**

The English subject is already asserted by `Render_UsesNoAmbientCulture`.

```csharp
[TestCase("ru-RU", "Подтвердите адрес электронной почты для Brushka")]
[TestCase("es-ES", "Confirma tu correo electrónico para Brushka")]
[TestCase("pt-BR", "Confirme seu e-mail para o Brushka")]
[TestCase("zh-Hans", "请验证您的 Brushka 邮箱")]
[TestCase("it-IT", "Conferma la tua email per Brushka")]
[TestCase("fr-FR", "Confirmez votre adresse e-mail pour Brushka")]
public void Render_NamesProductInSubject_WhenVerification(string tag, string expected)
{
    // Arrange
    var locale = Locale.Match(tag).ShouldNotBeNull();

    // Act
    var email = EmailRenderer.Render(EmailKind.Verification, locale, _link);

    // Assert
    email.Subject.ShouldBe(expected);
}

[TestCaseSource(nameof(KindsAndLocales))]
public void Render_NamesProductInBothBodies_ForEveryKindAndLocale(EmailKind kind, Locale locale)
{
    // Act
    var email = EmailRenderer.Render(kind, locale, _link);

    // Assert
    email.TextBody.ShouldContain("Brushka");
    email.HtmlBody.ShouldContain("Brushka");
}
```

- [ ] **Step 2: Assert the default sender name**

In `Send_DeliversMultipartMessage`, whose options leave `SenderName` unset, add:

```csharp
message.GetProperty("From").GetProperty("Name").GetString().ShouldBe("Brushka");
```

- [ ] **Step 3: Prove that the tests can fail**

The code is already renamed, so check by mutation: put another word in place of `Brushka` in `VerificationSubject` of `EmailText.fr-FR.resx` and in the default of `SmtpOptions.SenderName`, and run both test projects. Expected: the French subject case and `Send_DeliversMultipartMessage` fail with the changed word in the message. Restore both files with `git restore` and run again. Expected: pass.

- [ ] **Step 4: Commit**

`test: Check the product name in emails of every language`

---

### Task 3: ADR and broken phrases

**Files:**
- Create: `docs/architecture/decisions/0033-product-name.md`
- Modify: `docs/architecture/decisions/README.md`, `docs/architecture/decisions/0014-clean-architecture-modules.md`, `docs/architecture/overview.md:3`, `AGENTS.md:7`
- Modify: any file with a sentence the script broke

- [ ] **Step 1: Write ADR-0033, "Product name Brushka", status Accepted**

Sections Context, Decision, Alternatives, Consequences, and these facts:

- Context: the product was developed under the name Game Over; nothing is deployed or installed outside development.
- Decision (owner, 2026-12-26): product name and code name are both `Brushka`; the domain is `brushka.com`; the mapping table of the story; the old name stays only in this ADR, in story E01-F01-S13, and in temporary working documents (do not name their folder); notes of finished stories and older ADRs use the new name too.
- Alternatives: rename only what users see (two names forever); rename later (names of databases, resource groups, and the Windows service would need a migration); compatibility code (nothing exists that needs it).
- Consequences: development state is created again; the session cookie name changes, so everyone signs in again; the change reached `main` as two commits, one that only moves files and does not build (skip it in `git bisect`) and one with the rest, so that `git log --follow` works for every file; trademark search of 2026-12-26 found no mark in classes 9 and 42 and is repeated before the public launch.

- [ ] **Step 2: Link it**

Add the row `| [0033](0033-product-name.md) | Product name Brushka | Accepted |` to the index. Add one link to ADR-0033 in ADR-0014 where the project names are introduced (before its first table of projects).

- [ ] **Step 3: Repair the two known phrases**

- `AGENTS.md:7` starts: ``Brushka (product name and code name, [ADR-0033](docs/architecture/decisions/0033-product-name.md)): a free parental-control product ...``; the rest stays.
- `docs/architecture/overview.md:3` ends: ``Product name, code name for namespaces, paths, and identifiers: **Brushka** ([ADR-0033](decisions/0033-product-name.md)). Repository: `brushka`.``

- [ ] **Step 4: Read every changed line of prose once**

`git diff -M origin/main -- "*.md" "*.resx" "*.yml" "*.sh"` and the string literals in `deploy/**/*.cs`. Look for doubled names, tables whose two columns became equal, and sentences about the old name. Fix only those. Links to `github.com/CoffeeNova/brushka` work after the owner renames the repository; that is expected.

- [ ] **Step 5: Commit**

`docs: Record the product name Brushka`

---

### Task 4: Prove that nothing but names changed

- [ ] **Step 1: Build a reference**

In a scratch clone outside the repository, check out `origin/main` (merged into the branch in Task 1), run the script with `paths`, `git add -A`, `contents`, then `dotnet tool restore` and the format commands of Task 1, step 5 in its `src/`, `git add -A`, and commit.

- [ ] **Step 2: Compare**

Fetch the reference commit into the worktree (`git fetch <clone> HEAD`) and run `git diff --stat FETCH_HEAD HEAD -- src deploy build .github bruno`.

Expected: only the two test files of Task 2, plus script messages fixed in Task 3, step 4. Nothing under `src/tests/fitness/` and nothing under a `Migrations` folder. Keep the output for the report.

---

### Task 5: Development stack, sign-in, and e2e

Needs Docker. Uses the machine's shared stack, so nobody else may use it meanwhile. Tell the owner before step 1. `<main>` is the main checkout, which still has the old code; `<tree>` is the worktree.

- [ ] **Step 1: Remove old state with the old code**

- From `<main>/src`: `dotnet run ../deploy/compose/scripts/dev-test.cs -- status`; if an environment is up, `-- down`.
- From `<main>`: `docker compose -f deploy/compose/docker-compose.dev.yml --profile api down`, without `-v`. The volumes `gameover-dev_*` stay: only the owner may have them deleted.
- `Get-Service GameOver`: if the service exists, run `dotnet run ../deploy/windows/dev-install.cs -- uninstall` from an elevated terminal in `<main>/src`. Ask the owner first.

- [ ] **Step 2: Set the old masterkey aside**

Move `<main>/deploy/compose/.env` to `<main>/.scratch/old-name/compose.env`. It is needed as long as the old volumes exist. `<main>/bruno/.env` stays: the bootstrap writes `bruno/.env` of the checkout it runs from, here the worktree.

- [ ] **Step 3: Follow the documented setup from the worktree**

The steps of [server-development.md](../../operations/server-development.md) for a machine without state: `init`, `up`, `apply`, the API, the panel host. `init` and `apply` write `<main>/deploy/compose/.env`. The e2e suite calls `docker compose` without `--env-file`, so copy the file to `<tree>/deploy/compose/.env` (git-ignored) after `init` and again after `apply`; then the documented commands work in the worktree as written. Expected: compose project `brushka-dev`, database `brushka`, Zitadel organization and project `Brushka`, User Secrets `brushka-host` and `brushka-web-host`. A step that fails because of the rename is a finding: fix the document or the script.

- [ ] **Step 4: Sign in as a parent**

Register a parent at `http://localhost:5090/auth/login` and read the code in Mailpit. Expected: the sender is `Brushka <no-reply@brushka.local>`, the panel shows the title and heading `Brushka`, the session cookie is `__Host-Http-brushka`. Never print a cookie value, token, or code. Then stop the API and the panel host: the next step needs port 5080.

- [ ] **Step 5: Check the test tooling**

`dev-test.cs up`, `parent`, `fake-device`, `bru` with one request, `down` (see the skill `manual-test`). Expected: database `brushka_test` is created and removed.

- [ ] **Step 6: Run the server e2e suite**

As in [server-development.md](../../operations/server-development.md), Run the server e2e tests, with the second copy of `.env` in place before `--profile api up`. Expected: no failure and no inconclusive scenario test. Leave the new stack in place for the owner and delete the copy in the worktree.

---

### Task 6: Windows service on the test VM

Follow [windows-test-vm.md](../../operations/windows-test-vm.md). The VM is still called `gameover-win11` until the owner renames it. The whole check runs in the guest, never on the host PC.

- [ ] **Step 1: Prepare the guest**

Restore the checkpoint `clean`. The guest has no .NET SDK: copy the SDK of `src/global.json`, the NuGet packages, and the committed files of the branch (`git archive`) into it, as was done for case 19 of [windows-sessions.md](../../operations/test-scenarios/windows-sessions.md) on 2026-12-24.

- [ ] **Step 2: Install**

From an elevated terminal in the guest, in `src/`: `dotnet run ../deploy/windows/dev-install.cs -- install`. The service has no `Server:BaseUrl` yet and stops again. Write `%ProgramFiles%\Brushka\data\appsettings.machine.json` as in the preconditions of [windows-service-host.md](../../operations/test-scenarios/windows-service-host.md), then `sc.exe start Brushka` unless recovery already started it. Expected: service and display name `Brushka`, the folders `service`, `agent`, and `data` in `%ProgramFiles%\Brushka`, and `data\brushka.db`.

- [ ] **Step 3: Check run and log**

`sc.exe queryex Brushka` shows `RUNNING`; `Get-Process Brushka.Windows.Agent` lists one agent per signed-in session; case 1 of the service host checklist (start, stop) passes; the failed start of step 2 is in the Application log with the source `Brushka.Windows.Service`.

- [ ] **Step 4: Uninstall**

`uninstall` removes the service, the folders `service` and `agent`, and the event source, and keeps `data`; `uninstall --purge` removes `%ProgramFiles%\Brushka`. Restore the checkpoint.

---

### Task 7: Finish, and reshape the branch after the review

- [ ] **Step 1: Backlog**

In `docs/backlog/epics/E01-platform.md`: status of E01-F01-S13 `Done`; notes: files were moved by a script instead of `git mv`, with the same result in Git; CSharpier changed only a few files; what was checked by hand and what was not. In `docs/backlog/README.md` delete the line "Next, before any other story: E01-F01-S13 ..." and the blank line after it. Run the search of Task 1, step 6 again: ADR-0033 is now a second expected place. `python .scratch/rename.py . contents` still prints `contents 0`. Commit: `docs: Close the story of the rename to Brushka`.

- [ ] **Step 2: Definition of done and pull request**

Run the definition of done of `.agents/workflow.md` once more and report. Everything below happens only when the owner asks. PR title: `E01-F01-S13: Rename the product to Brushka`. The body tells the reviewer to read the commits after the two mechanical ones and to skip those, says that the pull request is merged with "Rebase and merge" after the branch is reshaped, and lists the owner steps after the merge from the spec without mentioning the spec. After the push, run the e2e workflow on the branch: `gh workflow run e2e.yml --ref refactor/e01-f01-s13-rename-to-brushka`.

- [ ] **Step 3: Reshape, after the review and only at the owner's request**

The branch must contain all of `origin/main` and equal its remote. If `main` moved, merge it, run the script with `contents` and `paths`, format, test, and push first. `<repo>` is the worktree root; `.scratch/rename.py` is not tracked, so call it by its full path.

```bash
git fetch origin
test -z "$(git status --porcelain)" && git merge-base --is-ancestor origin/main HEAD
reviewed=$(git rev-parse HEAD)
git worktree add --detach ../brushka-reshape origin/main
python .scratch/rename.py ../brushka-reshape paths
git -C ../brushka-reshape add -A
git -C ../brushka-reshape commit -m "E01-F01-S13: Move projects and files to the Brushka names"
moves=$(git -C ../brushka-reshape rev-parse HEAD)
final=$(git commit-tree "$reviewed^{tree}" -p "$moves" -F <message file>)
git diff --name-status -M -l0 origin/main "$moves" | grep -vc '^R100'
git diff --quiet "$reviewed" "$final" && echo identical
```

The message file starts with `E01-F01-S13: Rename the product to Brushka`, a blank line, and past-tense bullets on what changed and why. Both subjects carry the story ID instead of a Conventional Commits type, because with a rebase merge they stand on `main` where a pull request title normally does.

Expected: `0`, then `identical`. Only then:

```bash
git reset --keep "$final"
git push --force-with-lease=refactor/e01-f01-s13-rename-to-brushka:"$reviewed" origin refactor/e01-f01-s13-rename-to-brushka
git worktree remove ../brushka-reshape
```

Wait for the required checks. The owner merges with "Rebase and merge". Never merge it yourself.

- [ ] **Step 4: After the merge, at the owner's request: allow only squash again**

`gh api -X PATCH repos/{owner}/{repo} -F allow_rebase_merge=false`. Then read the ruleset `Protect main` (ID 28759387), set `allowed_merge_methods` of its `pull_request` rule to `["squash"]`, write it back with `gh api -X PUT` including all other fields unchanged, and compare before and after.
