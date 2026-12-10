# BuildMonitor documentation

| Topic | Document |
|-------|----------|
| Architecture | [ARCHITECTURE.md](ARCHITECTURE.md) |
| Settings schema | [SETTINGS.md](SETTINGS.md) |
| Logs | [LOGS.md](LOGS.md) |
| GitHub workflow (Issues, Projects, PRs) | [ops/github-workflow.md](ops/github-workflow.md) |
| Localhost control plane (agent HTTP API) | [ops/control-plane.md](ops/control-plane.md) |
| Agent skill (busy/idle/ship-check) | [ops/agent-skills/README.md](ops/agent-skills/README.md) |
| Verification-provider adapter | [ops/verification-provider-adapter.md](ops/verification-provider-adapter.md) |
| Local release deploy (`C:\Utils\BuildMonitor`) | [ops/local-deploy.md](ops/local-deploy.md) |
| Features | [features/](features/) (per feature) |
| ADRs | [adr/](adr/) |

## Features

| Feature | Doc |
|---------|-----|
| Health, logs, restart | [features/health-and-logs.md](features/health-and-logs.md) |
| Operational history | [features/operational-history.md](features/operational-history.md) |
| Activity / progress | [features/activity-and-progress.md](features/activity-and-progress.md) |
| Failure details | [features/failure-details.md](features/failure-details.md) |
| Derived worktree registration | [features/derived-worktree-registration.md](features/derived-worktree-registration.md) |
| Status panel start limit and Overall reason | [features/status-panel-start-limit-and-overall.md](features/status-panel-start-limit-and-overall.md) |
| Status panel pop-up shows busy projects only | [features/status-panel-busy-only.md](features/status-panel-busy-only.md) |
| Host crash hardening (port check, no start-up retry loops, hosts end with the tray) | [features/host-crash-hardening.md](features/host-crash-hardening.md) |

## ADRs

| ADR | Title | Status |
|-----|-------|--------|
| [0001-template](adr/0001-template.md) | Template | — |
| [0002-project-azure-attachments](adr/0002-project-azure-attachments.md) | Project Local/Azure attachments | Accepted |
| [0003-derived-worktree-registration](adr/0003-derived-worktree-registration.md) | Control-plane derived Git worktree registration | Accepted (partially superseded) |
| [0004-derived-worktree-start-on-launch](adr/0004-derived-worktree-start-on-launch.md) | Derived worktrees start on launch by default | Proposed |
