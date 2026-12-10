# Host crash hardening (#176)

What BuildMonitor does when a run host (`dotnet run` / `dotnet watch` for a project) cannot start or dies, so
that one failing host does not take the tray down, loop, or leave processes behind.

## Why

On 10 Dec 2026 a start-up with several WitherbyConnect worktrees went wrong in four ways at once:

1. A host from an earlier session still held `127.0.0.1:44420`. The new host failed to bind, and crash
   recovery restarted it five times.
2. Other hosts failed a database migration at start-up. Crash recovery restarted those too, opening the log
   window each time.
3. While a host was being restarted, the log window's refresh timer read the old process after it had been
   disposed. `HasExited` threw `No process is associated with this object` and the tray crashed.
4. The tray crash left its hosts running, which is how the first problem happened.

## Behaviour

| Step | What | Where |
|------|------|-------|
| 1 | Host process state (`IsRunning`, `ProcessId`) is read without throwing. `Stop()` unpublishes the process before disposing it, and a read of a disposed or never-started process means "not running". | `src/Infrastructure/LocalBuild/ProcessSupervisor.cs`, `ProcessLiveness.cs` |
| 2 | Before a host starts (after this project's previous host is stopped), its local listen ports are checked against the machine's TCP listeners. If another process holds one, the host is **not started**: state Crashed, an error notification and run-log preview name the port, process, PID and path, and operational history records **Host not started**. A process started from this project's own folder is called out as a likely leftover, with the `Stop-Process -Id` command. | `ProjectRuntime.HostStartup.cs`, `LocalBuild/HostPortPreflight.cs`, `LocalBuild/TcpListenerTable.cs` |
| 3 | A host that exits **before it ever listened**, with a fatal start-up line in its output (`Unhandled exception`, `Application startup exception`, `Failed to bind`, `address already in use`, `Host terminated unexpectedly`), is **not crash-restarted**. History records **Host failed to start — not restarted**. A host that listened and later crashed is still restarted under **Restart on crash** / max retries. | `Core/Rules/RunHostLifecyclePolicy.cs` (`FailedAtStartup`, `MayApplyCrashRecovery`), `ProjectRuntime.Run.cs` |
| 4 | Every host process joins a Windows job object that BuildMonitor holds for its lifetime, with kill-on-close. When the tray exits or crashes, Windows ends the hosts and the processes they started. | `LocalBuild/KillOnCloseJob.cs`, `ProcessSupervisor.cs` |

The existing check between configured projects (two projects with the same port, `ProjectPortIsolation`) still runs
first and is unchanged.

**Failure and fallback:**

- If Windows will not return the TCP table, the port check is skipped (logged to debug output) and the host starts as before.
- If the job object cannot be created, or a process cannot join it, hosts run as before (logged to debug output).
- A host blocked by the port check, or not restarted after a start-up failure, stays desired **Running**. Fix the cause, then use **Restart** or **Rebuild & restart**.

## Manual check

1. Hold a project's port (for example run its app outside BuildMonitor), then start the project: one "Port in use" notification naming the process; no restart loop.
2. Make a project fail at start-up (for example a bad connection string): one failure, history shows **Host failed to start — not restarted**.
3. Start a project, then end `BuildMonitor.TrayApp.exe` from Task Manager: the project's `dotnet` and app processes end too.
