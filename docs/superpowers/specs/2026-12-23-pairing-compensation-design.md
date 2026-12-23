# Pairing compensation under backlog and failures: design

Story: E04-F01-S04
Communication: branch `comm/e04-f01-s04`, file `communication.md`, script `.agents/scripts/story-comm.sh`, local channel: run the script from `E:\Repository\game-over-worktrees\comm-local` (owner decision, the developer works on the same PC)

Backlog: [E04-F01-S04](../../backlog/epics/E04-devices.md#e04-f01-s04-pairing-compensation-under-backlog-and-failures). Architecture: [ADR-0022](../../architecture/decisions/0022-scheduled-jobs-as-container-jobs.md), [ADR-0014](../../architecture/decisions/0014-clean-architecture-modules.md), [ADR-0013](../../architecture/decisions/0013-expected-errors-as-unions.md), [security-and-privacy](../../architecture/security-and-privacy.md) section 4.

## Intent

The hourly job `devices-pairings` finishes pairing confirmations that failed: it abandons lapsed claims and deactivates the identities of abandoned pairings. Today it takes at most 200 rows per step, always from the head of the queue, and an exception on one row stops the run and every cleanup job after it. After this story a bad row never holds up other rows or other jobs, and every failure is visible.

The story is worth doing, in a small form. The main value is failure isolation: today one permanently throwing row also stops `devices-accounts`, which deletes Windows SIDs and names after 90 days. The direct risk of a backlog is low, because no response before completion carries the device ID, so the PC cannot easily use such an identity.

## Findings from the code

- **A backlog does not need an outage.** `ConfirmPairingHandler` commits the claim, then calls the provider with the request's cancellation token. A parent who aborts the request in between leaves a claim that lapses, and only `PairingCodeError` counts against the failure limits. Starts are limited to 20 per 10 minutes per network, so one network gives up to 120 claims an hour, two exceed 200. This follows from reading the code; it was not reproduced. This story makes such a backlog harmless to others and does not change the confirm endpoint.
- **An unavailable provider is invisible in the exit code.** It logs a Warning and the run exits with 0.
- **No permanent provider throttle is needed.** The job is sequential: one provider call in flight, at most a few per row.
- **Overlap is already harmless.** `xmin` on the pairing makes the loser of a race roll back, Identity's per-device advisory lock serializes `Create` and `Deactivate`, and `Deactivate` is idempotent. A parent's retry racing with step 1 is safe: the window is checked against time on every retry.

## Goals

- One run handles every eligible row, or stops at the time limit.
- A failed row does not stop other rows, later steps, or later jobs.
- A run with failed rows exits with a non-zero code.
- A remaining backlog is logged with its size and oldest age.

## Non-goals

- A guaranteed deadline for releasing an identity (owner decision 1).
- A new column, migration, setting, dependency, or job schedule.
- Changing the confirm endpoint, its limits, or its cancellation.
- Requiring the `Device` row in device authentication (E04-F04).

## Anti-goals

- Stopping after several provider failures in a row: permanently failing rows at the head would block the rest again.
- Repeating "while the batch is full" without moving past the last `Id`: failing rows would loop forever.
- Catching an exception without logging it, or a run that hides failures behind exit code 0.

## Approaches

Owner decision of 2026-12-23: **B**.

- A. Isolation only, keep 200 rows per run. Smallest change, but 200 permanently failing rows still block the rest forever.
- **B. Isolation plus a full pass (chosen).** Page by `Id` until the queue or the time ends. No migration. Cost: when the provider hangs, a run can spend the whole time limit without progress.
- C. B plus ordering by last attempt time. Fair even when time runs out on every run, but needs a migration and a write after each failure. Can be added later if slow failing rows ever use up the limit.

## Owner decisions of 2026-12-23

1. No release deadline. Required: failing rows never hold up others, failures are visible, one run handles the whole queue within its time limit.
2. Approach B, with no stop after consecutive provider failures. The time limit bounds an outage. This replaces the "stop a step after several failures" option of the story.
3. Time limit 10 minutes for steps 1 and 2 together, checked between rows. The next run takes the rest.
4. A failed row, an unavailable provider included, makes the run fail after all steps finished. A conflict with a parallel request is not a failure. Reaching the time limit is a Warning, not a failure.
5. The `cleanup` command runs the remaining jobs after one failed, and still exits non-zero.
6. `catch (Exception)` is allowed in the loop of a scheduled job around one independent unit of work (a row or a whole job), if the exception is logged, the run ends as failed, and cancellation is not caught. The owner wants this recorded **only in ADR-0022, not in the rules files**: do not edit `csharp-style.md`.

## Design

### Compensation (`GameOver.Devices.Application/Pairing/CompensatePairings/`)

- `LapsedClaimsAt` and `AbandonedPairingsToRelease` get an `afterId` parameter: `pairing.Id > afterId`, ordered by `Id`, one batch of 200. The first page uses `Guid.Empty`. .NET and PostgreSQL must agree on the order; an integration test with more than one batch proves it.
- The time for both queries is read once at the start of the run, so rows that become eligible during the run wait for the next one. The per-row checks keep using the current time.
- Each step reads a page, handles its rows one by one, and continues after the last `Id` of the page until a page is empty or the time limit is reached. The limit is measured with `TimeProvider` timestamps, not wall clock times, and checked before each row.
- Each row keeps its own DI scope. One `try` per row catches `Exception` with the filter `when (!cancellationToken.IsCancellationRequested)`, logs Error with the exception and the pairing ID, counts a failure, and continues. A timeout inside a call, which surfaces as `OperationCanceledException` without our token being cancelled, therefore counts as a failed row.
- `IdentityProviderUnavailableError` keeps its Warning and counts as a failure. `PairingConflictError`, a row that is gone, and a row whose state changed do not count.
- A failing page query is not a row failure: it propagates.
- `CA1031` is active: disable it around the `catch` with `#pragma` and a reason that names ADR-0022, as `IntegrationEventPublisher` does for ADR-0014.
- `IPairingCompensation.Run` returns a union: a success record, or an error record with the number of failed rows (ADR-0013).

### Backlog report

After both steps, count the rows that are still eligible at the start time of the run, for each step. When a count is above zero, log one Warning per step with the count and the age of the oldest row (`ConfirmedAt` for lapsed claims, `AbandonedAt` for identities to release). Failed rows are part of this backlog. Log IDs, counts, and ages only.

### Job (`ExpiredPairingsCleanupJob`)

The deletes still run in every case, also when the compensation threw. After them, the job returns a `CleanupJobResult`: `CleanupCompleted`, or `CleanupIncompleteError` with the number of failed rows when the compensation reports failed rows. When the compensation itself throws, the job logs the exception before the deletes, because an exception from them would replace it, and rethrows it.

### Command (`CleanupCommand`)

Each job runs in its own scope and `try`, with the same catch rule: log Error with the job name, continue, remember the failure. A job that returns `CleanupIncompleteError` also counts as failed: the command logs Error with the job name and the number of failed rows, without an exception. The command returns exit code 1 when a job failed, otherwise 0. A failed options validation still stops the command before any job.

## Order of effects (unchanged)

Abandon is committed before `Deactivate`, and a row is deleted only after its identity is released. A run interrupted between `Deactivate` and the commit repeats an idempotent call next time.

## Acceptance criteria and tests

Unit tests in `GameOver.Devices.UnitTests/Pairing/PairingCompensationTests`, integration tests in `GameOver.Host.IntegrationTests`.

| # | Criterion | Test | Level |
|---|---|---|---|
| 1 | One run handles more than one batch | 201 lapsed claims are all abandoned, 201 abandoned pairings are all released | integration (real order and paging) |
| 2 | Failing rows do not block later rows | the first 200 releases fail, row 201 is released; each row is tried once | unit |
| 3 | An exception on one row does not stop the step | the commit or `Deactivate` throws for the first row, the second is handled | unit, both steps |
| 4 | An exception in step 1 does not stop step 2 | a claim fails, an abandoned pairing is released | unit |
| 5 | Failures are reported | the result carries the number of failed rows, for an exception and for an unavailable provider; a conflict gives success | unit |
| 6 | A call timeout is a row failure, cancellation is not | `OperationCanceledException` with an uncancelled token continues; with the token cancelled it propagates | unit |
| 7 | An outage ends at the time limit | each failing `Deactivate` advances the fake clock; no row starts after 10 minutes; the rest is left | unit |
| 8 | An interrupted queue continues | a second run handles what the time limit left | unit |
| 9 | The backlog is logged | Warning with count and oldest age when rows remain, none when the queue is empty | unit + integration (queries) |
| 10 | Deletes run and the job fails | the provider fails for one row: an expired pairing is deleted, `Run` returns `CleanupIncompleteError`; the next run releases the row | integration, the next run as unit |
| 11 | A failed job does not stop the next one, exit code 1 | run `cleanup` on a migrated database whose table `devices.pairings` was dropped: `devices-accounts` still runs, exit code 1 | integration (`HostProcess`) |
| 12 | Success exits with 0 | existing `CleanupCommandTests` | integration |
| 13 | No personal data in logs | captured logs of a run with a failing row hold no code, device name, key, OS or client version | integration (`LogCapture`) |

No endpoint changes, so no cross-family or authorization tests apply. Pairings are not family-owned; the job selects rows by age and state only.

## Documentation

- ADR-0022: update of 2026-12-23 with decision 6, the rule that a failed job does not stop the others, and that a job with a long queue has its own time limit.
- `security-and-privacy.md` section 4: the compensation bullet (full pass, isolation, failed runs exit non-zero); the bound of about 1 to 2 hours holds while the provider answers and the queue fits into one run; a parent can create lapsed claims by aborting requests, bounded by the start limit.
- `deployment.md`: `cleanup` replica timeout 30 minutes and retry limit 0 (the next hourly run is the retry). The sentence "none is registered" in the same bullet is out of date and is corrected.
- `E01-platform.md`, notes on E01-F05: set both values and alert on failed `cleanup` executions.
- `cost-model.md`: a run is limited to about 10 minutes plus the deletes, reached only in an outage or a large backlog; the monthly estimate stays.
- `local-development.md`: a failed job does not stop the others; exit code 1.
- `E04-devices.md`: status and notes with the decisions and the finding on aborted requests.
- `overview.md`: no change, it does not describe this behavior.

No new dependency, child data, setting, or hosting cost.

## Residual risks

- Rows that fail slowly and are many enough to use 10 minutes on every run would block later rows. Judged unlikely: a refusal for one row answers fast, a hang most likely affects the whole provider (assumption). Approach C fixes it; the backlog Warning makes it visible.
- One verified parent can still create lapsed claims. They delay nothing beyond the time limit.
- During a provider outage every hourly run fails. This is intended.

## Open points for the owner

None.

## Left to the builder

- Names of the result union and its records, the split into private methods or a helper class for the paged loop.
- How the backlog is read (specifications, never a new repository method).
