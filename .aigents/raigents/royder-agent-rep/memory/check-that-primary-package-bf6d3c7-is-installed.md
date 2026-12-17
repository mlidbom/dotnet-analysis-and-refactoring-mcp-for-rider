---
name: check-that-primary-package-bf6d3c7-is-installed
description: "Pending chore since 2026-12-17 - check the one-time scheduled task RoyderPrimaryInstallOnce installed primary package bf6d3c7, then remove the task and this memory"
metadata:
  node_type: memory
  type: project
  originSessionId: 02b22564-3805-4ba4-a8ff-d76cbccd9283
  modified: 2026-12-17T11:21:26.719Z
---

Package bf6d3c7 of the standalone primary holds the host's warning fixes (merge of royder-host-warnings). It was built
and verified on 2026-12-17, but installs only while the private Rider has no worktree open, which rarely happens in the
day: Cloyt's reloads of this aigent also ended two waits run from its hsession. So on 2026-12-17 at 12:21 the one-time
scheduled task `RoyderPrimaryInstallOnce` began waiting for it, for up to 12 hours, outside the hsession.

**Why:** until it is installed, the private Rider serves the old host, so tools builds deployed since the merge don't
reach it, nor the everyday Riders until Magnus restarts them.
**How to apply:** at the next request, read `%LOCALAPPDATA%\Royder\primary\logs\install-bf6d3c7.log` (its last line is
`exit 0` on success) and `catalogFile` in `%LOCALAPPDATA%\Royder\primary\settings.json`, which names the package in use.
Once installed: check `/health` on 127.0.0.1:23751, run `Unregister-ScheduledTask RoyderPrimaryInstallOnce`, and delete
this memory. If it gave up, run `Update-InstalledRoyderPrimary.ps1` with `-CloseOpenProjects`, which ends the wait at
the cost of a cold start, about a minute, for each worktree open then.
