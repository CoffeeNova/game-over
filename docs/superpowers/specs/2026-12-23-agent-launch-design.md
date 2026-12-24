# Agent launch and supervision

Story: E06-F08-S01
Communication: comm/e06-f08-s01

The channel is local (owner decision): the branch lives in a bare repository on this PC, not on GitHub. The command to use the script with it is in the last section.

## Intent

The agent shows the child the remaining time and, later, the "time is up" overlay. It must be present in every signed-in session without anybody starting it, and come back when the child closes it. The service does that. The agent stays without authority: nothing in this story trusts it.

## Goals

- The service starts the agent in every session with a signed-in user, as that user, from the install folder.
- An agent that exits is started again with backoff.
- There is never more than one agent started by the service per sign-in, also after the service crashed or was updated.

Non-goals: heartbeat, named pipe, single instance inside the agent (E07-F01-S01), tamper events (E08), logoff when the agent is missing (E06-F04-S01), an agent that survives a service restart.

Anti-goals: a restart loop that uses noticeable CPU or fills the log; ending a process that is not our installed agent; a personal name or SID in a log.

## Behavior

1. **Which sessions.** Every entry of `ISessionTracker`: child, parent, mapped or not, remote desktop, locked, and disconnected after a user switch. No agent on the sign-in screen, because the tracker does not list it. Sign-ins are told apart by session number and SID, because Windows reuses session numbers.
2. **Start.** As the session user, on the desktop `winsta0\default`, with the user's own environment block, no inherited handles, the executable given as a full path (never through command line parsing), and the agent folder as working directory.
3. **Restart.** Any exit counts the same; the exit code is ignored. Delays: 1, 2, 5, 10 seconds, then 10 seconds every time. When the agent ran for 60 seconds or longer, the next delay is 1 second again.
4. **Failed start.** Same delays; a failed start counts as a run of zero length. When Windows says that the session has no user any more (error 1008), nothing is logged, because the tracker is about to report the end of the session.
5. **Session ended.** Supervision of that sign-in stops, a pending delay is cancelled, and an agent that still runs is ended.
6. **Service stop.** All agents are ended by force and the service waits up to 5 seconds for them to exit, inside the 10-second shutdown timeout, so that the installer can replace the files afterwards.
7. **Service start.** Before the first agent is started, every running process whose executable is exactly the installed agent is ended, in all sessions. This covers a crashed service. A copy of the agent in another folder is not touched. A leftover that cannot be ended gives a warning and does not stop the service.
8. **`--console`.** No agent is started or ended. One information line says so. A developer starts the agent from the IDE.
9. **Unexpected exception** in the supervision of any session: it leaves the hosted service, and the host ends. Windows then restarts the service once E06-F01-S04 is merged (it adds this rule to ADR-0030, decision 3). It is never left unobserved in a background task.

### Logging

Only the session number, delays, counts, and Win32 error codes. Never a SID, account name, command line, process owner, or environment value.

| Event | Level |
|---|---|
| Agent started in a session | Information |
| Agent exited, with the delay until the restart | Information |
| Start failed (failed step and error code): once per series of equal failures in one session; a successful start or another error ends the series | Warning |
| Leftover agents ended (count), only when above zero | Information |
| Leftover agents that could not be ended (count), only when above zero | Warning |
| An ended agent is still running after 5 seconds | Warning |
| Console mode starts no agents | Information |

## Acceptance criteria and tests

| Criterion | Proof | Level |
|---|---|---|
| Agent started in every session with a user, from the install folder | `AgentSupervisorTests`: sessions present at start, added later, several at once, not started twice when only the lock or console state changes; `ServiceHostPathsTests`: the path | Unit; the path test is in the integration project |
| Started with the session user's token | Manual checklist on the VM: needs LocalSystem and a second session. The error path (1314 without LocalSystem) is automated in `WindowsAgentProcessesTests` | Manual, integration |
| Backoff 1, 2, 5, 10, 10 and reset after 60 seconds | `RestartBackoffTests` (values and the 60-second boundary), `AgentSupervisorTests` with a fake clock | Unit |
| Session end and service stop | `AgentSupervisorTests`: agent ended, pending restart cancelled, reused session number with another user gets a new agent | Unit |
| Leftovers ended before the first start, other processes untouched | `AgentSupervisorTests` (order), `WindowsAgentProcessesTests` (two copies of a harmless executable in two temporary folders, only the configured one is ended) | Unit, integration |
| Unexpected failure ends the host | `AgentSupervisorTests`: `Run` throws when one session's supervision throws | Unit |
| No agents in console mode | `ServiceHostFactoryTests`: hosted service registered in service mode, not in console mode | Integration |
| No personal data in logs | `AgentSupervisorTests`: no log text contains a SID | Unit |
| Heartbeat | Moved to E07-F01-S01 | None |

There is no endpoint and no family data, so cross-family tests do not apply.

Manual cases to add to `docs/operations/test-scenarios/windows-sessions.md`, next free numbers:

- Sign in `child-a`: one agent process in the session, owned by `child-a`, not elevated.
- Sign in `parent` (administrator): the agent is not elevated.
- Switch to `child-b`: one agent in each session. Switch back: still one each.
- End the agent in Task Manager as `child-a`, five times in a row: it returns after about 1, 2, 5, 10, 10 seconds.
- Sign out: no agent of that session remains and no restart is logged afterwards.
- Stop the service: no agent remains. Start it: one agent per session.
- End the service process by force: Windows restarts it, and there is one agent per session again, with new process IDs.
- Run `dev-install.cs install` over a running installation: it succeeds without a locked file.
- Remote desktop session: one agent.
- The existing search of the logs for `S-1-` and account names covers the new lines.

The checks after a forced end of the service depend on E06-F01-S04 for the restart by Windows. That story is not in `main` yet.

## Approaches

| Approach | Trade-off | Outcome |
|---|---|---|
| End agents at service stop, end leftovers at service start, start new ones | The service follows only processes it started. The agent disappears for some seconds when the service restarts | Chosen by the owner |
| Adopt an agent that is still running | No gap, but the service must tell its own agent from one the child started, and installers must end agents themselves | Rejected |
| Job object that ends agents with the service | Least code, but [all processes within a job must run within the same session as the job](https://learn.microsoft.com/en-us/windows/win32/api/jobapi2/nf-jobapi2-assignprocesstojobobject), and the service runs in session 0. Not tried | Rejected |

## Decisions

Owner, 2026-12-23:

- Heartbeat moves completely to E07-F01-S01. Reason: no channel exists yet, so the code would have no caller. Accepted until then: an agent that hangs without exiting counts as running.
- Agents end with the service (table above). Reason: without the service the agent has no function.
- Backoff reset after 60 seconds, one warning per failure series, forced end without a request to close, no agents in console mode, and no tamper event yet.

Designer, for the owner to check:

- The agent path is `ServiceHostPaths.AgentExecutable`, built from `%ProgramFiles%` like the data root and not configurable. Reason: host tests run the service host with temporary paths. With a fixed path they would end agents installed on the developer's PC.
- The environment of the user is passed unfiltered, so a child can influence their own agent, for example through `DOTNET_` variables. Accepted here, because the agent has no authority and runs as the child anyway. It matters for E08-F01: a valid path and signature of the agent do not prove that its behavior is unmodified. A note goes to that feature.

## Architecture

Layers per ADR-0014. New folder `Agents` in each project.

- `GameOver.Windows.Application/Agents`: the port `IAgentProcesses` (start in a session, end all leftovers) and `IAgentProcess` (wait for exit, end), the result union, `RestartBackoff` (pure), and `AgentSupervisor` behind `IAgentSupervisor`. It follows `ISessionTracker.Watch` and runs one supervision per sign-in. It uses `TimeProvider` for delays and run time.
- `GameOver.Windows.Infrastructure/Agents`: `WindowsAgentProcesses`, the only class with the native calls (`WTSQueryUserToken`, `CreateEnvironmentBlock`, `CreateProcessAsUser`).
- `GameOver.Windows.Service/Hosting`: `AgentSupervision`, a `BackgroundService` that runs the supervisor. Registered after `SessionMonitor`, so the first state it sees has been read from Windows.

The set of supervised sign-ins is the state of the supervisor's own work, not a copy of the session state. It is compared with every new state from the tracker.

## Documentation to change

- ADR-0005: update section "agent launch" with the behavior, the chosen approach, and the rejected ones. Approved by the owner with this spec.
- Overview section 6.5: one paragraph on agent launch.
- `.agents/rules/windows-client.md`: agents are started and ended only by `IAgentSupervisor`. Approved by the owner with this spec.
- `docs/operations/local-development.md`: the sentence "The script only copies the agent; nothing starts it yet" is no longer true; console mode starts no agent.
- Backlog E06: heartbeat removed from E06-F08 and E06-F08-S01, story status. Backlog E07-F01-S01: the service tracks the heartbeat per session; the one-instance rule must not let a copy started by the child replace or block the agent started by the service; the agent can start before the taskbar exists. Backlog E08-F01: the note on the environment.
- `.agents/rules/tests.md`: new reusable test helpers, if any.

No new kind of child data, no hosting cost, no new package in the solution. The unit test project additionally references `Microsoft.Extensions.TimeProvider.Testing`, which the integration test project already uses.

## Constraints

- E06-F01-S04 changes `WindowsServiceBootstrap.cs`, `windows-client.md`, and overview 6.5 in parallel. Keep the edits there small. Whichever branch merges second resolves the conflict.
- The agent is still an empty Avalonia application. That is enough: it runs until it is ended.

## Left to the builder

Private structure of `AgentSupervisor`, log wording within the table above, and the harmless executable used in the integration test.

## Channel command

Run the script from Git Bash in the story worktree with these variables. They apply to one command only and send the channel to the local repository instead of GitHub:

```
GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0='url.file:///E:/Repository/game-over-worktrees/comm.git.insteadOf' GIT_CONFIG_VALUE_0='https://github.com/CoffeeNova/game-over.git' bash .agents/scripts/story-comm.sh <arguments>
```
