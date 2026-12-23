# Pairing Compensation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

Story: E04-F01-S04
Communication: branch `comm/e04-f01-s04`, file `communication.md`, script `.agents/scripts/story-comm.sh`. **Local channel:** run the script with the working directory `E:\Repository\game-over-worktrees\comm-local`, never from the story worktree. Its `origin` is a bare repository on this PC, so nothing of the channel reaches GitHub. Example: `bash E:/Repository/game-over-worktrees/E04-F01-S04/.agents/scripts/story-comm.sh wait e04-f01-s04 developer 90`.

**Goal:** One failing row never holds up other pairings or other cleanup jobs, one run handles the whole queue within 10 minutes, and every failure shows in the exit code.

**Architecture:** `PairingCompensation` pages through each queue by `Id`, isolates every row, and returns a union with the number of failed rows. `ExpiredPairingsCleanupJob` always deletes, then throws when rows failed. `CleanupCommand` runs every job and returns the exit code.

**Tech Stack:** .NET 11, EF Core with Npgsql, Ardalis.Specification, NUnit, NSubstitute, Shouldly, Testcontainers.

**Spec:** `docs/superpowers/specs/2026-12-23-pairing-compensation-design.md`

## Global Constraints

- Work in the worktree `E:\Repository\game-over-worktrees\E04-F01-S04`, branch `feat/e04-f01-s04-pairing-compensation`.
- Batch size stays 200. Time limit: 10 minutes for both compensation steps together.
- No migration, new setting, dependency, repository method, or endpoint change.
- `catch (Exception)` only around one row or one whole job: logged, the run ends as failed, filter `when (!cancellationToken.IsCancellationRequested)`, `CA1031` disabled by `#pragma` with a reason that names ADR-0022.
- Do not edit `.agents/rules/csharp-style.md` or any other rule about exceptions (owner decision). The exception to the rule is recorded only in ADR-0022.
- Logs hold IDs, counts, ages, and exceptions only; never a code, device name, key, OS or client version.
- Keep the order of effects: abandon is committed before `Deactivate`; a row is deleted only after its identity is released.
- Code comments never name a story. Read `backend.md`, `csharp.md`, `csharp-style.md`, and `tests.md` in `.agents/rules/` first.
- Run `dotnet` from `src/`.

## Review Focus

1. A parent completes or abandons the pairing between the page query and its turn: skipped, not a failure. Test in Task 1.
2. The row is gone when its turn comes (overlapping run): skipped, not a failure. Test in Task 1.
3. The queue holds exactly 200 rows: the step ends normally. Test in Task 1.
4. Step 1 uses the whole time limit: step 2 starts no row and its backlog is still reported. Test in Task 2.
5. The page query itself fails (database down): the exception propagates and is not counted as a row. Test in Task 1.

---

### Task 1: Full pass and row isolation

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Application/Pairing/CompensatePairings/CompensationQueues.cs`, `.../PairingCompensationResult.cs`
- Modify: `.../LapsedClaimsAt.cs`, `.../AbandonedPairingsToRelease.cs`, `.../IPairingCompensation.cs`, `.../PairingCompensation.cs` (same folder)
- Test: `src/tests/unit/GameOver.Devices.UnitTests/Pairing/PairingCompensationTests.cs`

**Interfaces:**
- Produces:
  - `internal static class CompensationQueues` with `Expression<Func<PairingRequest, bool>> LapsedClaims(DateTimeOffset now)` and `IdentitiesToRelease(DateTimeOffset now)`: the two existing `Where` conditions, moved here so Task 2 can share them.
  - `LapsedClaimsAt(DateTimeOffset now, Guid afterId, int batchSize)` and `AbandonedPairingsToRelease(DateTimeOffset now, Guid afterId, int batchSize)`: condition from `CompensationQueues`, plus `pairing.Id > afterId`, ordered by `Id`.
  - `public sealed record PairingsCompensated;`, `public sealed record PairingCompensationError(int FailedRows) : IError;`, `public union PairingCompensationResult(PairingsCompensated, PairingCompensationError);`
  - `Task<PairingCompensationResult> IPairingCompensation.Run(CancellationToken cancellationToken)`

- [ ] **Step 1: Change the test fixture.** Replace `Rows(lapsed, abandoned)` so `_reader.List` evaluates the received specification in memory over all rows (`specification.Evaluate(rows)` from Ardalis), and `GetById` still finds each row. Do the same for `Count` and `FirstOrDefault<DateTimeOffset?>`, which Task 2 uses. Keep the `FakeTimeProvider` and the `FakeLogger` in fields. Existing tests keep their names and assertions.

- [ ] **Step 2: Write the failing tests.**

| Test | Assertions |
|---|---|
| `Run_ReleasesLaterRows_WhenFirstBatchFails` | 201 abandoned rows ordered by `Id`, `Deactivate` returns `IdentityProviderUnavailableError` for the first 200: the last row has `IdentityReleasedAt == _now`, `Deactivate` received 201 calls, result is `PairingCompensationError` with `FailedRows` 200 |
| `Run_AbandonsNextClaim_WhenCommitThrows` | the first `Commit` throws `InvalidOperationException`: the second claim is committed, `FailedRows` 1, one Error log record with the exception and the pairing ID |
| `Run_ReleasesNextIdentity_WhenDeactivateThrows` | the same for step 2 |
| `Run_ReleasesIdentities_WhenAbandoningThrows` | one claim whose commit throws, one abandoned row: the abandoned row is released, `FailedRows` 1 |
| `Run_ReturnsCompensated_WhenCommitConflicts` | result is `PairingsCompensated` |
| `Run_CountsFailure_WhenCallTimesOut` | `Deactivate` throws `TaskCanceledException`, the token is not cancelled: the next row is released, `FailedRows` 1 |
| `Run_Throws_WhenCancelled` | the first `Deactivate` cancels the token source and throws `OperationCanceledException`: `Run` throws it, the next row is not tried |
| `Run_ReleasesIdentity_WhenPreviousRunFailed` | `Deactivate` is unavailable once: the first run returns `FailedRows` 1, a second run sets `IdentityReleasedAt` and returns `PairingsCompensated` |
| `Run_SkipsRow_WhenPairingCompletedMeanwhile` | a lapsed ID whose `GetById` returns a completed pairing: no commit, `PairingsCompensated` |
| `Run_SkipsRow_WhenPairingIsGone` | `GetById` returns `null`: `PairingsCompensated` |
| `Run_Ends_WhenQueueHoldsExactlyOneBatch` | 200 abandoned rows, all released, `PairingsCompensated` |
| `Run_Throws_WhenPageQueryFails` | `_reader.List` throws `InvalidOperationException`: `Run` throws it |

- [ ] **Step 3: Run them.** `dotnet test --project tests/unit/GameOver.Devices.UnitTests/GameOver.Devices.UnitTests.csproj`. Expected: the build fails on the missing types; after adding only the types and signatures, the new behavior tests fail.

- [ ] **Step 4: Implement.** Read the query time once per run. Each step: page after `Guid.Empty`, handle each row in its own scope and `try`, continue after the last `Id` of the page, end on an empty page. Per-row checks keep using the current time. `IdentityProviderUnavailableError` keeps its Warning and counts as failed; a conflict, a missing row, and a changed state do not. Update the comments on the class and on `IPairingCompensation` that no longer hold. In `ExpiredPairingsCleanupJob` only keep the build green here; Task 3 uses the result.

- [ ] **Step 5: Run the unit tests again.** Expected: PASS.

### Task 2: Time limit and backlog report

**Files:**
- Create: `src/server/modules/devices/GameOver.Devices.Application/Pairing/CompensatePairings/LapsedClaimsByAge.cs`, `.../AbandonedPairingsByAge.cs`
- Modify: `.../PairingCompensation.cs`
- Test: `src/tests/unit/GameOver.Devices.UnitTests/Pairing/PairingCompensationTests.cs`

**Interfaces:**
- Consumes: `CompensationQueues`, `PairingCompensationResult` (Task 1).
- Produces: `LapsedClaimsByAge(DateTimeOffset now)` and `AbandonedPairingsByAge(DateTimeOffset now)`, both `Specification<PairingRequest, DateTimeOffset?>` without `Take`: condition from `CompensationQueues`, ordered by and selecting `ConfirmedAt` or `AbandonedAt`. The same specification serves `Count` and `FirstOrDefault` (oldest row).

- [ ] **Step 1: Write the failing tests.** Each handled row advances the `FakeTimeProvider` by one minute from the substitute.

| Test | Assertions |
|---|---|
| `Run_StopsStartingRows_WhenTimeLimitIsReached` | 15 abandoned rows, `Deactivate` unavailable: exactly 10 calls, `FailedRows` 10 |
| `Run_ReturnsCompensated_WhenOnlyTimeLimitIsReached` | 15 abandoned rows, all calls succeed: 10 released, `PairingsCompensated` |
| `Run_ContinuesWithRest_WhenPreviousRunStopped` | a second run after the previous case releases the other 5 |
| `Run_ReportsIdentityBacklog_WhenClaimsUseTimeLimit` | 10 claims whose commits use the 10 minutes, one abandoned row: `Deactivate` not called, one Warning with count 1 and the age of that row |
| `Run_LogsBacklog_WhenRowsRemain` | two failing rows abandoned 3 hours and 1 hour ago: one Warning with count 2 and age 3 hours |
| `Run_LogsNoBacklog_WhenQueueIsEmpty` | no Warning record |

- [ ] **Step 2: Run them.** Same command as Task 1. Expected: FAIL (all rows are handled, no backlog record).

- [ ] **Step 3: Implement.** Measure with `TimeProvider.GetTimestamp` and `GetElapsedTime`, one start for both steps, checked before each row; stop when the elapsed time is at least 10 minutes. After both steps, count each queue with the run's start time; above zero, log one Warning per queue with the count and the oldest age, measured from the run's start time.

- [ ] **Step 4: Run the unit tests again.** Expected: PASS.

### Task 3: Job result, against real PostgreSQL

**Files:**
- Modify: `src/server/modules/devices/GameOver.Devices.Infrastructure/Pairing/ExpiredPairingsCleanupJob.cs`
- Modify: `src/server/modules/devices/GameOver.Devices.Application/GameOver.Devices.Application.csproj` (`InternalsVisibleTo` for `GameOver.Host.IntegrationTests`)
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Devices/ExpiredPairingsCleanupJobTests.cs`, create `.../Devices/PairingBacklogTests.cs`

**Interfaces:**
- Consumes: `PairingCompensationResult` (Task 1), `LapsedClaimsByAge` and `AbandonedPairingsByAge` (Task 2), `FakeMachineIdentityProvider.Users` and `FailNextDeactivates`, `LogCapture.Texts`.
- Produces: `ExpiredPairingsCleanupJob.Run` throws `InvalidOperationException` with the number of failed rows, after the deletes.

- [ ] **Step 1: Extend the fixture.** Keep the `FakeMachineIdentityProvider` in a field and add fake logging to the host. For a row that must fail, add its machine user to `Users` (without one, the release answers not found and succeeds) and set `FailNextDeactivates = 1`.

- [ ] **Step 2: Write the tests.**

| Test | Assertions |
|---|---|
| `Run_AbandonsEveryClaim_WhenBacklogExceedsOneBatch` | 201 lapsed claims: every row has `AbandonedAt` |
| `Run_ReleasesEveryIdentity_WhenBacklogExceedsOneBatch` | 201 abandoned rows: every row has `IdentityReleasedAt` |
| `Run_DeletesExpiredAndThrows_WhenReleaseFails` | one failing row and one unclaimed row expired 2 hours ago: `Run` throws `InvalidOperationException`, the expired row is gone, the failing row stays unreleased, a backlog Warning is logged |
| `Run_LogsNoPersonalData_WhenReleaseFails` | device name, user code, public key, and OS version chosen in the test appear in no `LogCapture.Texts` of the run; the client version is compared as well, with a value that cannot occur by chance |

In `PairingBacklogTests`, with a database of its own because it counts rows, run both specifications through `IReadRepository<PairingRequest>`:

| Test | Assertions |
|---|---|
| `LapsedClaimsByAge_FindsCountAndOldest_WhenClaimsLapsed` | claims made 3 hours, 1 hour, and 1 minute ago: `Count` 2, `FirstOrDefault` returns the time of the oldest |
| `AbandonedPairingsByAge_FindsCountAndOldest_WhenIdentitiesAreNotReleased` | rows abandoned 3 hours, 1 hour, and 1 minute ago and one already released: `Count` 2, `FirstOrDefault` returns the time of the oldest |

Compare the other rows by the IDs of the test, since the fixture shares one database. Client values that `StoredPairings.Create` fixes may need an optional parameter there; extend it, do not copy it.

- [ ] **Step 3: Run them.** `dotnet test --project tests/integration/GameOver.Host.IntegrationTests/GameOver.Host.IntegrationTests.csproj --filter "FullyQualifiedName~ExpiredPairingsCleanupJobTests|FullyQualifiedName~PairingBacklogTests"`. Expected: `Run_DeletesExpiredAndThrows_WhenReleaseFails` fails; the backlog tests and the batch tests already pass from Task 1 and prove that PostgreSQL agrees with the page order.

- [ ] **Step 4: Implement.** Keep the `try`/`finally` around the compensation, so deletes also run when it throws. After the deletes, throw for a `PairingCompensationError`.

- [ ] **Step 5: Run them again.** Expected: PASS.

### Task 4: The cleanup command runs every job

**Files:**
- Modify: `src/server/host/GameOver.Host/Jobs/CleanupCommand.cs`, `src/server/host/GameOver.Host/Program.cs`
- Test: `src/tests/integration/GameOver.Host.IntegrationTests/Jobs/CleanupCommandTests.cs`

**Interfaces:**
- Produces: `Task<int> RunCleanupJobs(CancellationToken cancellationToken)`: 0 when every job succeeded, 1 when at least one failed. `Program` returns this value.

- [ ] **Step 1: Write the failing test** `Program_RunsLaterJobsAndExitsOne_WhenOneJobFails`: migrated database, `DROP TABLE devices.pairings`, `HostProcess.Run([Cleanup], ...)`. Assert exit code 1, output contains `Running cleanup devices-accounts` and an error naming `devices-pairings`.

- [ ] **Step 2: Run it.** Same command as Task 3 with `CleanupCommandTests`. Expected: FAIL, `devices-accounts` is not in the output.

- [ ] **Step 3: Implement.** One scope and one `try` per job, creating the job inside the `try`; log Error with the exception and the job name. `ValidateStartupOptions` stays outside, so invalid settings still stop the command before any job.

- [ ] **Step 4: Run it again.** Expected: PASS, including the existing exit code 0 test.

### Task 5: Documentation and final checks

**Files:**
- Modify: `docs/architecture/decisions/0022-scheduled-jobs-as-container-jobs.md`, `docs/architecture/security-and-privacy.md`, `docs/architecture/deployment.md`, `docs/architecture/cost-model.md`, `docs/operations/local-development.md`, `docs/backlog/epics/E01-platform.md`, `docs/backlog/epics/E04-devices.md`
- Modify only if a listed helper changed: `.agents/rules/tests.md` (its helper list, nothing else)

- [ ] **Step 1: ADR-0022.** Add "Update of 2026-12-23 (owner decision)": a failed job does not stop the jobs after it, and the command exits with 1; a job that works through a queue isolates each row, moves past failed rows, has its own time limit, and fails at the end when rows failed; `catch (Exception)` is allowed only there, around one row or one whole job, when the exception is logged, the run ends as failed, and cancellation is not caught. Say that this is an exception to the general rule that services do not catch `Exception`, and why: the row must not block others, and `Application` cannot name EF Core exceptions.

- [ ] **Step 2: Other architecture and operations docs,** with the content the spec lists under Documentation. In `security-and-privacy.md` section 4 change the compensation bullet and the "about 1 to 2 hours" bound. In `deployment.md` set the `cleanup` replica timeout to 30 minutes and the retry limit to 0 with the reason, and replace the sentence that no cleanup job is registered.

- [ ] **Step 3: Backlog.** E01-F05 notes: `replicaTimeout` 1800, `replicaRetryLimit` 0, an alert on failed `cleanup` executions. E04-F01-S04: status `Done`, the owner decisions, and the finding that an aborted confirmation leaves a lapsed claim without counting as a failure (read from the code, not reproduced). Replace the problem and option lists with the outcome. Correct the S02 note on the 1 to 2 hour bound to point to this story.

- [ ] **Step 4: Verify,** from `src/`: `dotnet csharpier check .`, `dotnet build server.slnf`, `dotnet test --solution server.slnf` (needs Docker), and `dotnet test --project tests/fitness/GameOver.QualityTests/GameOver.QualityTests.csproj`. Expected: all succeed without warnings.
