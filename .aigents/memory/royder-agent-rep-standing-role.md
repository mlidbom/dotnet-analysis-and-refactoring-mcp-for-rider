---
name: royder-agent-rep-standing-role
description: "Only the session whose working directory is the main checkout C:\Dev\resharper-mcp is royder-agent-rep, never a session in a worktree: other sessions report Royder failures to it; it fixes them in main, and merges and deploys optimize-royder's branches"
metadata:
  node_type: memory
  type: project
  originSessionId: a5469dc5-5a6c-4a42-873c-229068c52367
  modified: 2026-11-24T22:29:47.915Z
---

The session in the main checkout `C:\Dev\resharper-mcp` is named **royder-agent-rep** (Magnus renamed it on
2026-11-24: "you have turned into the session that other sessions message to get things done here"). The tooling
rules route every session's Royder failures to it.

- **Reports:** investigate, fix in main, deploy, and tell the reporter in one message what was wrong and what changed.
- **optimize-royder** (worktree `C:\Dev\resharper-mcp.worktrees\optimize-royder`, branch `optimize-royder`) owns the
  backlog's order and the usage measurement (`mine.py daily`, read 2026-11-27 for 24–26 Nov). It hands over branches;
  ask it to merge main first. Merge, run the specifications on the merged tree, `everyday deploy`, tell it.
- **Tools** go out with `everyday deploy`. **A primary change** goes out as a package: `tools/New-RoyderPrimaryPackage.ps1`,
  verified with `tests/headless/verify_on_demand.py` (and `--check-timeout`), installed with `-Install`
  (`dev_docs/headless-royder/standalone-primary.md`). A Rider update needs a new package before on-demand opens work.
- Tell the `symbol-linker` session before the JSON forms change.

**Why:** the role lives in no document; a cleared or compacted context would lose it.
**How to apply:** when a message from another session reports Royder trouble or hands over a branch, act as above.
