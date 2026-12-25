# ADR-0022: Scheduled work runs as container jobs

Status: Accepted

First user: the `cleanup` command of E02-F01-S02.

## Context

- Some work must happen on a schedule, not in answer to a request: deleting unverified accounts and expired verification data now, the retention jobs of E13-F04 later.
- The dev `api` app scales to zero (min 0 replicas, [ADR-0018](0018-azure-container-apps-shared-vm-postgresql.md)), so work inside the API process silently stops when nobody calls it. Prod runs one replica, but the design must not depend on that ([deployment](../deployment.md) section 6, stage 2).
- With several API instances, a hosted service would run the same work on every instance at once.
- The hosting budget is $20/month ([cost model](../cost-model.md)), and server components must stay portable between clouds (`AGENTS.md`).

## Decision

- Scheduled work is a host command in the API image, run by a container job, never by a hosted service in the API process. The command follows `migrate`: `GameOver.Host cleanup` builds the host, runs the work, and exits with 0 on success, non-zero on failure, and 2 for an unknown command.
- In Azure each command is a Container Apps job with a cron trigger (`cleanup`: hourly, in `dev` and `prod`). On other platforms it is a Kubernetes CronJob or a compose service with an external scheduler. The image and the environment-variable configuration are the same everywhere.
- Contract: every module that needs scheduled work implements `ICleanupJob` (`GameOver.BuildingBlocks.Infrastructure.Jobs`, public like `IModuleMigrator`) with a `Name` and `Run`. The `cleanup` command runs all registered jobs one after another without referencing module internals. A failed job is logged and does not stop the jobs after it; the command then exits with a non-zero code. `ICleanupJob` also covers the repeated delivery of integration events ([ADR-0031](0031-transactional-outbox.md)). Later scheduled work either adds jobs to this contract or gets its own command with the same rules.
- A job is idempotent: overlapping or repeated runs are harmless. Deletes are by age or by a condition, never by "what the last run saw".
- When a job needs exclusive access, it uses a PostgreSQL advisory lock, which is free and needs no extra service. A job that touches rows a request may also lock (an account that a registration or confirmation is working on) uses the same advisory key as the request path, takes it with a try-lock, and skips the row when the lock is held. It never waits, so it cannot block a request or fail one with a foreign key error. Exception: integration event handlers run by the outbox job wait for the lock as on the request path, because a skipped event would count as handled. They hold it only for their own short transaction ([ADR-0031](0031-transactional-outbox.md)).
- A job that does bulk deletes may use `ExecuteDelete` or raw SQL (ADR-0014: infrastructure jobs). It processes rows in batches so the number of held locks stays bounded.
- The commands read the same options as the API and validate every start-validated option, so a job needs the same settings as the API, including settings it does not use (for example the SMTP settings). Deployment must give them to every job (E01-F05).

Update of 2026-12-23 (owner decision, E04-F01-S04): failures are isolated and always visible.

- A failed job does not stop the jobs after it. The `cleanup` command runs every job, logs the failure with the job name, and exits with 1 when at least one job failed. Invalid settings still stop the command before any job.
- A job that works through a queue of independent rows isolates each row, moves past a failed row instead of reading it again in the same run, and has a time limit of its own, checked between rows. It ends as failed when rows failed. Reaching the time limit is not a failure: the job logs what is left and the next run continues. First user: `devices-pairings`, 10 minutes for its compensation.
- `catch (Exception)` is allowed in the loop of a scheduled job, around one independent unit of work (one row or one whole job), only when the exception is logged, the run ends as failed, and cancellation is not caught. This is an exception to the general rule that services do not catch `Exception`. The reason: one unit must not block the others whatever goes wrong in it, and the `Application` layer cannot name EF Core or Npgsql exceptions (ADR-0014).

## Alternatives

- A hosted service in the API: does not run while the API is scaled to zero, runs on every instance, and a restart loses its schedule.
- Azure Functions with a timer trigger: a cloud-proprietary runtime (`AGENTS.md`, [overview](../overview.md) anti-goals).
- A distributed cache or lock service for coordination: a paid resource. PostgreSQL advisory locks cover the locking a job needs.
- A scheduler library inside the API (Quartz, Hangfire): same scale-to-zero problem, plus a new dependency and persisted job state.
- An external cron that calls an API endpoint: the endpoint needs authentication and is a new attack surface, and the work still runs inside a request.

## Consequences

- E01-F05 creates the `cleanup` job in Bicep next to `migrate`, with the API image and the full API configuration (database role, SMTP settings, `PublicBaseUrl`). [deployment](../deployment.md), [ADR-0018](0018-azure-container-apps-shared-vm-postgresql.md), and [cost model](../cost-model.md) list the job.
- E13-F04 retention jobs use this mechanism.
- Every job is a separate process: it needs its own database connection and a short startup, and its failures show in the job's execution history, not in API health.
- Job code must not assume that no request runs at the same time. Anything shared with the request path needs the advisory key and try-lock rule above.
