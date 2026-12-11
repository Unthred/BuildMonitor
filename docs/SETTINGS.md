# Settings schema (v25)

File: `%LOCALAPPDATA%/BuildMonitor/settings.json`

**Current schema version is 26.** Older files migrate on load (flat projects → nested `local`; v22 adds optional per-project link browser with **no** automatic field materialization; v24 adds optional `local.applicationUrl`; v25 adds optional `local.derivedFromProjectId` for control-plane-registered Git worktrees; v26 sets `startOnLaunch: true` on existing derived worktrees).

A **project** is a logical software product with optional attachments:

- `local` — folder + .csproj/.sln + run/watch/test options (existing behaviour)
- `azure` — Azure DevOps repository association (**configurable**; continuous polling + status panel when Active in session and ≥1 pipeline selected)
- `linkBrowserRegisteredId` — optional Windows StartMenuInternet ProgId for http(s) links from this project's status panel; **omit or null = system default** (existing projects keep working without JSON churn)

At least one attachment is required. Top-level `connections` hold Azure DevOps organisation URLs (credentials are **not** stored in this file).

```json
{
  "schemaVersion": 26,
  "connections": [],
  "projects": [
    {
      "id": "abc123",
      "displayName": "My App",
      "isActiveInSession": true,
      "local": {
        "rootFolder": "C:\\src\\MyApp",
        "projectFile": "MyApp.csproj",
        "launchProfile": "https",
        "applicationUrl": "",
        "derivedFromProjectId": null,
        "testProjectFile": "",
        "extraDotNetArgs": "",
        "startOnLaunch": true,
        "buildControlMode": "FileWatching",
        "preferredSiteUrlScheme": "Auto",
        "runOptions": {
          "runMode": "Watch",
          "restartOnCrash": true,
          "maxRestartRetries": 5,
          "autoRestartOnWatchChanges": true,
          "restartAppAfterRebuild": true,
          "runTests": "Off",
          "fileChanges": "WatchOnly",
          "forceCompleteWarningCounts": true,
          "watchExcludeSegments": ".cursor;agent-transcripts;terminals;mcps;.idea;.vscode"
        }
      },
      "azure": null
    }
  ],
  "monitor": {
    "healthRefreshSeconds": 5,
    "fileChangeDebounceMs": 1500,
    "maxConcurrentActiveProjects": 3,
    "autoOpenLogOnFailure": false,
    "maxLogDisplayBytes": 2097152
  },
  "appBehavior": {
    "runOnLogon": false,
    "startMinimizedToTray": true,
    "theme": "System"
  }
}
```

## Application URL (v24)

`local.applicationUrl` is an optional semicolon-separated ASP.NET URL list (for example `https://localhost:44349;http://localhost:5170`). BuildMonitor applies it as `ASPNETCORE_URLS` and always starts with `--no-launch-profile`, so `dotnet` does not read or rewrite `Properties/launchSettings.json`.

When empty, URLs are **read** from the startup project's launchSettings (the `.csproj` directory for that configured project). If those ports are already owned by **another running configured project**, BuildMonitor assigns this project an offset URL (HTTPS 44333 → 44349) and persists it here. Explicit values stay stable and are never stolen from a sibling project. When a worktree is registered through the control plane, BuildMonitor keeps the preferred ports if free and otherwise takes the next free port(s) one step at a time (44333 → 44334 → 44335); registration fails only when that pool is exhausted. Already-registered worktrees keep their ports, running or not.

## Derived worktree marker (v25)

`local.derivedFromProjectId` is set when `POST /projects/register-worktree` clones a claimed parent into an isolated project for a Cursor Git worktree. Unregister only removes projects with this marker. Omit or null for manually configured projects. Derived projects use `startOnLaunch: true` (schema v26). See [ops/control-plane.md](ops/control-plane.md#derived-worktrees-cursor-git-worktrees).

**Finished worktrees.** BuildMonitor checks derived projects 30 seconds after start and then every 5 minutes. A derived project is *stale* when its `rootFolder` is gone, when there is no `.git` directory (or `.git` file whose `gitdir:` target exists) at or above it, or when its `derivedFromProjectId` no longer matches any project (an orphan). Stale projects appear in the tray menu under **Finished worktrees (N)**, with **Unregister** for each and **Unregister all**, both behind a confirmation. One toast is shown when new stale projects are found. Unregister uses the same path as `POST /projects/unregister-worktree`. BuildMonitor never unregisters on its own, never deletes worktree folders, and never flags manual projects. A merged or completed pull request is not detected; when the folder still exists, the agent's post-merge unregister remains the clean-up. Settings are not changed by the check itself. See [features/derived-worktree-registration.md](features/derived-worktree-registration.md).

## Launch profile environment (v24)

`dotnet run` / `watch` always use `--no-launch-profile` so `dotnet` does not apply or rewrite `Properties/launchSettings.json`. BuildMonitor still **reads** the initiating project's selected profile (or `https`, then the first profile) from that project's own file and copies `environmentVariables` onto **that child process only**.

URL precedence when values conflict:

1. BuildMonitor effective URL (`local.applicationUrl`, including an auto-assigned offset) as `ASPNETCORE_URLS`
2. Profile `environmentVariables.ASPNETCORE_URLS`
3. Profile `applicationUrl`

`ASPNETCORE_ENVIRONMENT` and other profile variables follow the profile. They never leak into the BuildMonitor process, another configured project, or later starts. Extra `dotnet` args from Settings remain a per-project command-line override. Runtime logs record project name, root, startup project, profile name, environment name, and effective URL — not environment-variable values, connection strings, passwords, or user secrets.

## Azure DevOps connection (Slice 2)

Top-level `connections[]` entries store **`id`**, **`displayName`**, and **`organizationUrl` only** — **never a PAT**.

| Concern | Location / behaviour |
|--------|----------------------|
| Settings metadata | `%LOCALAPPDATA%/BuildMonitor/settings.json` → `connections[]` |
| PAT at rest | `%LOCALAPPDATA%/BuildMonitor/secrets/ado-{connectionId}.dpapi` (CurrentUser DPAPI) |
| Settings UI | **Azure** tab — org URL, display name, masked PAT, **Test connection**, Save via window Save |
| Draft semantics | Org/PAT edits stay in the Settings dialog until **Save**. **Test** uses draft PAT if entered, otherwise the stored secret; a failed test does **not** overwrite a stored PAT. **Save** validates the full settings model first; if validation fails, connection metadata and any replacement PAT are **not** persisted. |

### Minimum PAT scopes (read-only)

Create a PAT with these scopes (names as shown in Azure DevOps):

| Scope | Purpose |
|-------|---------|
| **Project and Team** — Read | List organisation projects |
| **Code** — Read | List Git repositories and default branch metadata |
| **Build** — Read | List build definitions / pipelines for a repository |

Do **not** grant write, manage, or execute scopes for BuildMonitor connection/discovery.

### Discovery (services; wizard later)

`IAzureDevOpsDiscoveryClient` (Infrastructure) can:

1. Test connection (`/_apis/projects?$top=1`, API **7.1**)
2. List projects (`/_apis/projects`)
3. List repositories for a project (`/_apis/git/repositories`)
4. List candidate pipelines for a repository (`/_apis/build/definitions?repositoryId=&repositoryType=TfsGit&includeAllProperties=true`)

Pipeline association uses Azure’s **repositoryId** filter on build definitions. Definitions that are not linked as `TfsGit` with that repository id may be omitted.

### Project association

On the **Projects** tab:

| Action | Result |
|--------|--------|
| **Add → Add local project** | Existing local workflow (`Local` only) |
| **Add → Add from Azure DevOps…** | Wizard: ADO project → repository → pipelines → Azure-only BM project (`Local = null`) |
| **Attach Azure DevOps…** | For local projects without Azure; optional Git remote **suggestion** (confirm before finish) |
| **Change…** | Replace Azure project/repo/pipelines |
| **Detach** | Removes Azure attachment only; blocked for Azure-only projects |
| **Associate local…** | For Azure-only projects: pick a folder, then a `.csproj`/`.sln` (auto if exactly one). Incomplete Local attachments are never applied. |

Pipeline selection: **0..N**. If exactly **one enabled** candidate exists, it is preselected; otherwise the user selects explicitly. Zero pipelines = **Connected / Not monitored** (no polling).

Local Git (`git` on PATH): current branch / detached / unavailable plus remotes are used for attach suggestions and **status-panel focus** (not health eligibility).

**Continuous Azure monitoring** runs for **Active in session** projects with ≥1 pipeline and a configured connection. Auth/network loss is Amber (not CI Red). Cancelled builds are Neutral. Hover panel shows Local + Azure peer BUILDS rows; tray colour merges Local + Azure. Control-plane `GET /projects` exposes the same authoritative Azure primary run. While the primary run is **active**, the same poll cycle may fetch Builds **timeline** once for stage/job activity (#138) — settled runs do not. **Azure BUILDS columns** use semantic navigation (Status / Run # / Build No. / PR # / Branch each open the matching Azure DevOps surface). Failed and Partially succeeded **Status** resolves failure logs lazily on click via the shared timeline client (navigation-driven; not a second poller); results fall back to build results when timeline data is unavailable. **Notifications and full timeline UI remain deferred.**

## Azure association (project attachment)

`projects[].azure` may reference a connection, ADO project, repository, optional `defaultBranch` (last known from Azure), `extraWatchedBranches`, and `pipelines[]` (0..N). Zero pipelines means **Connected / Not monitored**.

## Settings UI tabs

- **Projects** — per-project folder, csproj/sln, launch profile, **preferred site URL** (Auto/HTTPS/HTTP), **build control** (File Watching vs AI Controlled), run/watch options, **start build when app launches**, and **active in session** checkbox (left of each project name). Unchecked projects remain in the list but are not built or run until checked and settings are saved. **Add** offers local or **Add from Azure DevOps**; projects can **Attach / Change / Detach** Azure.
- **Azure** — organisation connection (URL, display name), PAT entry (masked; stored under `secrets/`), Test connection.
- **Monitor** — concurrency, debounce, **batch watch-mode rebuilds**, health refresh, **auto-open Build Monitor Health on startup**, max log bytes.
- **App** — theme (`System`, `Light`, `Dark`) and startup behavior. **Run when Windows starts** adds/removes an entry under `HKCU\...\Run` named `LocalBuildMonitor`.

Per project (**Projects** tab → **File watching**):

- **`autoOpenLog`**: `Never` (default), `Errors`, `Warnings`, or `Always` — when to open the log viewer automatically after a build or test. `Warnings` opens on amber health (build succeeded with warnings) as well as failures. `Always` opens after every build or test completes. Replaces the old global `monitor.autoOpenLogOnFailure` flag (schema v11).

## Health colors

- **Green (Success)** — build/run healthy; no errors in the active context.
- **Amber (Warnings)** — build succeeded but the log contains warnings (when run has no errors).
- **Red (Failed)** — build, test, or **run** failed; run-time errors use the Run log counts when the app has crashed.

See [features/health-and-logs.md](features/health-and-logs.md) for how build vs run counts are chosen.

## Run mode

- `None` — build only
- `Run` — `dotnet run`
- `Watch` — `dotnet run` with debounced rebuilds when **Batch watch-mode rebuilds** is on (default), or `dotnet watch run` when that option is off

## Monitor — file change batching

- **`fileChangeDebounceMs`** (default **3000**) — quiet period after the last detected save before a coalesced rebuild starts. Increase (e.g. **5000–8000**) when an AI agent edits many files over several seconds.
- **`fileChangeDebounceMode`**: `Manual` (default) or `Auto`. **Auto** learns per project from save burst length (time from first to last file change before rebuild), using p90 × 1.25 smoothed into **1500–12000 ms**. The manual ms value is used until **five** bursts are recorded. Stats persist in `%LOCALAPPDATA%/BuildMonitor/debounce-stats.json`.
- **Agent session coalescing** — after the first file-triggered build in a 90-second window, further saves wait for a full quiet period since the **last** change (not a fixed 3 s post-build cooldown). Debounce increases up to **2×** when multiple file-triggered builds happen in that window. Turn on **Auto** debounce mode for longer agent sessions.
- **`coalesceWatchRebuilds`** (default **true**) — in **Watch** run mode, BuildMonitor watches the project folder, waits for edits to settle, then runs one `dotnet build` and restarts the app. This replaces per-save `dotnet watch` rebuilds during agent sessions. Turn off to use `dotnet watch` hot reload instead (more rebuilds, faster feedback on single-file edits).
- **`deferStartupBuildUntilQuiet`** (default **true**) — when starting Build Monitor while an agent is still saving, wait for the quiet period before the first `dotnet build`.
- **`cancelSupersededBuilds`** (default **true**) — cancel in-flight **startup** or **file-change** builds when newer saves arrive; coalesce into one rebuild after edits settle. Manual tray rebuilds are never cancelled.
- **`useAgentTranscriptActivity`** (default **true**) — treat writes under `agent-transcripts` / `.cursor` as “agent still active” for gating (signal only; does not trigger rebuilds).
- **`learnFromDiagnosticsVerdicts`** (default **true**) — when you mark a build trigger **Unexpected** in **Build diagnostics**, suggest watch-ignore folders and apply debounce feedback for file-change triggers. Learned excludes persist in `build-training.json`.
- **`controlPlaneEnabled`** (default **true**) — listen on `http://127.0.0.1:{controlPlanePort}/` for agent busy/idle and ship-check. See [ops/control-plane.md](ops/control-plane.md).
- **`controlPlanePort`** (default **7700**) — loopback port only (1024–65535).
- **`controlPlaneBusyTimeoutSeconds`** (default **120**) — if busy and no idle for this long, treat as idle.
- **`suppressAutoBuildTests`** (default **true**) — skip automatic post-build tests for **`OnBuildSuccess`** and **`OnFileChange`** (`After file-triggered build`) after auto-builds; ship-check and tray **Run tests** still run. Overridable via the control-plane API.

Restart the project from the tray after changing this option so the run process switches between `dotnet run` and `dotnet watch`.

## Run tests

Settings display labels (persisted enum values unchanged):

- `Off` — no automatic post-build tests
- `OnBuildSuccess` (**On build success**) — run `dotnet test` after any successful eligible build, subject to `suppressAutoBuildTests`
- `OnFileChange` (**After file-triggered build**) — run `dotnet test` only after a successful build that originated from the **permitted file-change auto-build path**, subject to the same suppression gate

`OnFileChange` is a post-build preference only. It never schedules a build or tests from a raw watcher event. AI Controlled remains observe-only (no file-triggered auto-builds), so `OnFileChange` does not run tests there. There is no separate test debounce — tests ride the existing coalesced file-build path.

Manual rebuilds, startup builds, `/run/rebuild`, agent rebuilds, and ship-check builds do **not** satisfy `OnFileChange`. Ship-check keeps its own explicit test phase and does not use `RunTests`.

**Tray menu → Run tests** runs tests on demand and opens the log viewer on the **Test** tab with live output while tests run. Completed output is saved to `last-test.log`.

When run/watch is active and the last build succeeded, **Run tests** keeps the site up: tests run with `dotnet test --no-build` against existing binaries (no app exe copy, no stop/restart).

If test assemblies are missing or stale, Build Monitor stops run/watch briefly, rebuilds, runs tests **once**, then restarts watch (with `--no-build`). The same brief stop happens when the last build failed and a full test build is required.

VSTest can print `Test run for <dll>` **before** it opens the file. That banner is **not** treated as “tests executed”. A following `The test source file … was not found` (or `Could not find file`) still triggers the one-time recovery. Genuine assertion failures (`Starting test execution`, `Failed!` summaries, `[FAIL]`) do **not** rebuild.

`TestResults` and similar output are ignored by file watchers during and after test runs so they do not trigger spurious rebuilds.

**Project file** is used for build/run/watch (usually the app `.csproj`). **Test project / solution** (optional) targets `dotnet test` — leave blank to auto-detect a `.sln`/`.slnx` in the repo root or `*Tests.csproj` files. Running tests against the app `.csproj` only restores packages and does not execute tests.

Paths that do not resolve under the project's **Root folder** (or do not exist) are rejected on load/save so another project's relative test path cannot stick. When blank, Settings shows the effective auto-detect target as a hint.

Projects Settings is capability-aware: with **Run mode = None**, launch profile / site URL / restart-app controls are hidden; **Tests** and build/watch options remain. Preferred site URL appears only when launch profiles declare `applicationUrl`. The **Launch & CLI** column shows muted inline **Launch behaviour** help and a **Detected application** summary together beside Azure (from the same capability/evidence flags as the controls) so launch/site visibility is explained without an orphaned context strip — presentation only; no new persisted settings.

Output uses `--verbosity normal` and a detailed console logger (per-test pass/fail lines plus a summary in the finish banner).

**Stop processes locking build output** applies before builds and when a full test rebuild is needed (or on lock-error retry). It is not used for the normal `--no-build` test path while the site stays up. Enable it when the app is started outside Build Monitor and locks `bin` output during rebuilds.

## Warning counts

- **`forceCompleteWarningCounts`** (per project, default **true**) — when enabled, every build (including file-change) passes `--no-incremental` so MSBuild re-emits the full warning/error summary. Turn off under **Settings → Projects** for faster file-change builds; those may show `0 Warning(s)` when nothing recompiled. **Startup**, **Rebuild**, and **Rebuild & restart** always force a full compile regardless of this setting. In **AI Controlled**, a startup build only runs when the last build is not current; see [Startup build](ops/ai-controlled-build-isolation.md#startup-build).

## Build output repair

- **`autoRepairCorruptedOutput`** (default **true**) — when build output indicates a poisoned MSBuild tree (nested `artifacts\build\...\artifacts\build`, copy failures under phantom paths), BuildMonitor stops watch/run, deletes **`artifacts/`**, **`bin/`**, and **`obj/`** under the project root only, then retries the build once.
- **Tray → Clean build output** (operation menu) or per-project submenu (project-centric menu) runs the same cleanup manually and restarts watch/run if it was running.
- Avoid **`BaseOutputPath`** in **extra dotnet args** while **Watch** mode is enabled — BuildMonitor warns at watch start. Never combine custom output paths with an active watch (common cause of corrupted trees when external tools build the same repo).

## Tray menu layout

- **`appBehavior.trayMenuLayout`**: `ByOperation` (default) — Rebuild / Restart / … each with a project list; `ByProject` — one submenu per active project with all actions underneath. Toggle in **Settings → App → Tray menu layout**. Both layouts include **Clean build output**.

## Virtual desktops (Windows)

- **`appBehavior.followStatusPanelToVirtualDesktop`** (default **true**) — when the hover **status panel** opens, move it onto the virtual desktop you are currently viewing (foreground window / cursor).
- **`appBehavior.keepStatusVisibleDuringLocalBuildActivity`** (default **true**) — keep the hover status panel visible while **any** active monitored project is building or testing locally, even when the pointer leaves the tray icon.
- **`appBehavior.keepStatusVisibleDuringAzureBuildActivity`** (default **true**) — keep the hover status panel visible while **any** active monitored project has authoritative Azure CI activity (queued, in progress, or canceling). Uses the same Azure facet as BUILDS and `/projects`; does not add polling.

If you dismiss the automatically shown status panel during an active build/test/Azure run, BuildMonitor keeps it closed for the remainder of that activity cycle. Hover or left-click can still open it; the next activity cycle may show it again automatically.
- **`appBehavior.followBuildLogToVirtualDesktop`** (default **true**) — when the **build log** window opens or is activated, move it onto your current virtual desktop. Useful when auto-open log fires while you are on another desktop.

Toggle both under **Settings → App → Virtual desktops**.

## File changes

- `Off`
- `TriggerRebuild` — debounced `dotnet build`
- `WatchOnly` — with coalesced watch (default), BuildMonitor’s debounced watcher drives rebuilds; with coalescing off, rely on `dotnet watch`

## Build diagnostics

Tray → **Build diagnostics…** opens **one tab per active project**: a compact **rebuild timing** panel (metric tiles, save-burst and build-duration charts, rebuild countdown) and today's build triggers for that project.

| Column | Meaning |
|--------|---------|
| **Kind** | Session start, file watcher, manual rebuild, hot reload, `dotnet watch`, etc. |
| **Files** | Paths that triggered a debounced file-watcher rebuild (relative to project root) |
| **Detail** | Extra context — file-watcher debounce/hold timing, or a `dotnet watch` / hot-reload output line |
| **Verdict** | Mark **Expected** or **Unexpected** to track spurious rebuilds |

Persisted at `%LOCALAPPDATA%/BuildMonitor/diagnostics/build-triggers.jsonl` (**today's entries only**, local calendar day; up to 500 per day). Mark **Unexpected** triggers to spot spurious rebuilds during agent sessions.

**Learning over time:** with **File change debounce → Auto**, BuildMonitor records save-burst lengths per project in `debounce-stats.json` and raises the quiet period (1500–12000 ms) after five bursts. **Agent session coalescing** (in memory) backs off further when several file-triggered builds happen within 90 seconds.

**Train from diagnostics:** with **Monitor → Learn from Unexpected build diagnostics verdicts** (default on), marking a trigger **Unexpected** in **Build diagnostics** can:
- **Suggest folders to ignore** — when changed files point at tooling/docs paths (e.g. `docs/`, `.cursor/`), a prompt offers to add them to per-project learned excludes (persisted in `%LOCALAPPDATA%/BuildMonitor/build-training.json`, merged with settings excludes at runtime).
- **Raise debounce learning** — file-watcher / `dotnet watch` file-change triggers bump the learned quiet period in `debounce-stats.json` (+15%, min +250 ms, capped at 12000 ms).

Turn learning off to keep verdicts and notes for review only.

**Likely cause** is a heuristic from trigger kind and changed file paths (e.g. Cursor/agent tooling folders vs source edits). **Your note** is free text — use it to record what you were doing (e.g. “Cursor ask mode chat”) when marking unexpected rebuilds. Status panel **AI working?** appears in the **header** during a rebuild countdown (extends the wait) or while a build is running (marks that trigger **Unexpected**). The countdown auto-extends when Cursor/agent tooling is active (`useAgentTranscriptActivity`) and resets when meaningful source files (e.g. `.cs`) are saved.

Window size and position are saved in `%LOCALAPPDATA%/BuildMonitor/windows-layout.json` (Settings, build log, diagnostics — including trigger grid column widths — and status panel width — height auto-fits content up to 460 px). If a saved position is no longer sufficiently visible on any monitor (for example after RDP from a single-monitor client, or after unplugging a display), BuildMonitor clamps the window into the tray/primary work area when it opens and again when Windows fires a display-settings change.

## Watch / file-watcher excludes

- **`watchExcludeSegments`** — semicolon-separated folder names ignored by BuildMonitor’s debounced file watcher (`TriggerRebuild` mode). Defaults include `.cursor`, `agent-transcripts`, `docs`, `templates`, `.github`, `logs`, `bin`, `obj`, and similar tooling/output folders.
- Noisy file types (`.log`, `.dll`, `.pdb`, `.tmp`, `.md`, `.mdc`, common image formats under `wwwroot`, etc.) are also ignored so build output, documentation, and static assets are less likely to trigger rebuilds.
- **`wwwroot/Images`** — image saves are ignored by default (`.png`, `.jpg`, `.gif`, `.webp`, `.svg`, `.ico`, …). **`wwwroot/Files`** (PDFs, Office docs, etc.) still trigger rebuilds unless you add `Files` or `wwwroot` to **`watchExcludeSegments`**.
- For **dotnet watch**, also add `<Watch Remove="**/.cursor/**" />` (and similar) to the monitored `.csproj`. Defaults and behaviour: [features/health-and-logs.md](features/health-and-logs.md).

## Developer environment (not in settings UI)

- **`BUILDMONITOR_SKIP_PROJECT_START=1`** (or `true`) — skips starting active projects when the tray app launches. Used for idle tray/menu testing; not saved in `settings.json`. Remove the variable and restart the app. Settings → **Monitor** shows a notice when this is set.
- **`BUILDMONITOR_AUTO_BUILD_MONITOR_HEALTH=0`** (or `false`) — suppresses Build Monitor Health even when `monitor.autoOpenBuildMonitorHealthOnStartup` is true. Set to `1` / `true` to force it on. **`BUILDMONITOR_AUTO_THREAD_HEALTH`** is accepted as a legacy alias.

## Monitor — Build Monitor Health

- **`autoOpenBuildMonitorHealthOnStartup`** (default **true** after schema v7) — opens **Build Monitor Health** when the tray app starts. Turn off under Settings → **Monitor** → *Auto-open Build Monitor Health on startup* when you no longer need the diagnostics window.

## Projects — start on launch

- **`startOnLaunch`** (default **true** for new projects; migrated from global `monitor.autoStartActiveProjectsOnLaunch` in schema v10) — per project. When **true** and **active in session**, the project builds and runs automatically on **cold BuildMonitor/session startup**, when Settings Save **newly activates** that Local project (`MountFresh` — add project or turn on Active in session with a runnable Run mode), and when a control-plane **derived worktree** is registered (schema v26; see [ADR 0004](adr/0004-derived-worktree-start-on-launch.md)). Ordinary HardRestart remounts of an already-active Local project (path/profile/args changes) still remount watcher/process **without** compiling. When **false**, the project stays monitored but idle until you use **Rebuild** / **Restart** from the tray. Settings → **Projects** → select project → *Start build when app launches*.
- **`buildControlMode`** (schema v19; default **FileWatching**) — per project. `FileWatching` = debounced auto-build on source changes (held while control-plane busy). `AiControlled` = file watcher observes/counts only; builds require tray Rebuild or `POST /run/rebuild` / `/run/ship-check`. Settings → **Projects** → **Build control**. Wire API uses `file-watching` / `ai-controlled`.
- **`preferredSiteUrlScheme`** (schema v20; default **Auto**) — per project. When the launch profile lists both HTTP and HTTPS, which URL to show/open: `Auto` (prefer HTTPS), `Https`, or `Http`. Settings → **Projects** → **Preferred site URL**. Also waits briefly for the preferred scheme before locking onto the first open port.

## App restart

- **Restart on crash** — retry run/watch after a non-zero exit (up to max retries). Not applied when the host failed at start-up (exited before listening, with a fatal start-up error such as a bound port or a failed migration); a host whose port is already held by another process is not started at all ([details](features/host-crash-hardening.md)).
- **Auto-restart on file changes (watch mode)** — `dotnet watch --non-interactive` when enabled; turn off to restart manually from the tray or status panel.
- **Auto-restart when output requires it** (default on) — scans build and run logs for hot-reload messages such as `requires restarting the application`, `unable to apply hot reload`, or `requires a rebuild`, then runs **Restart app** or **Rebuild & restart** automatically. Skips rude-edit lines when `dotnet watch` non-interactive auto-restart is already enabled.
- **Restart app after rebuild** — when run mode is Watch or Run, start (or restart) the app after a successful rebuild, including the first successful build after a prior failure.
- **Restart app** — stop and start run/watch with `--no-build` (no full rebuild).
- **Rebuild & restart** — full `dotnet build`, then start run/watch (shows build progress in status panel).
- **Status panel build visibility** (App → Appearance & startup, schema v23) — two independent app-level toggles (default **on**): keep visible during Local build/test activity, and keep visible during Azure CI activity. Edit-gating countdown flows still respect the Local toggle. When the panel opens by itself it lists only busy projects; tray hover lists every project ([details](features/status-panel-busy-only.md)). The obsolete per-project `runOptions.showStatusPanelWhileBuilding` field is ignored at runtime but retained for load compatibility.
