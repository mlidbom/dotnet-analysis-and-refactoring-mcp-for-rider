---
name: take-a-haigents-branch-from-report-to-live
description: "The steps from a haigent's report to a merged, deployed or installed Royder, with what each needs machine-manager's yes for"
metadata:
  node_type: memory
  type: project
  originSessionId: 054cbc3b-9640-407d-aaaa-4150d68caec4
  modified: 2026-12-24T00:28:37.803Z
---

What I do when a haigent reports a branch done, as it worked for ten pows in December 2026:

1. **Compare with main:** `git log main..<branch>` and `git log <branch>..main`. If main has nothing the branch lacks, the
   tip the haigent tested equals the merged tree, and its suite counts. Otherwise run the full sandbox suite on the merge.
2. **Review the diff,** then `git merge --no-ff` with a subject and a short body.
3. **`warnings`** must say 0.
4. **Deploy what changed:**
   - The tools: `everyday deploy`. No restart, no sandbox turn.
   - `src/Royder.Primary` or a package it uses: `tools/New-RoyderPrimaryPackage.ps1`. Then, from the repository root, run
     `python -B tests/headless/verify_on_demand.py --primary "<package>/Royder.Primary.dll" --assets "<package>/RiderHost"`
     three times: with `--check-replacement --check-idle`, with `--check-failed-open`, with `--check-dialog` (about
     9 minutes together). Then install at a quiet moment:
     `tools/Update-InstalledRoyderPrimary.ps1 -PackageDirectory <package> -CloseOpenProjects`.
   - Only specifications, development tools or build files: nothing.
5. **Push,** and look at CI's result.
6. **Check it live:** `/health` names the served tools build. Make a real call, and close the worktree if only the check
   opened it. The primary's log is UTF-16: decode it before searching it for warnings.
7. **Tell** the reporters, the haigent and whoever else waits, each in one message.

**Why:** the sandbox suite (about 9 minutes), the three runs of `verify_on_demand.py` and the primary's install load the
machine, so each needs machine-manager's yes, and it often says to wait. Skipping a suite that would test the same tree
twice saves that wait.

**How to apply:** ask machine-manager for the whole chain in one message, with how long each step takes, and tell it when
the last one is done. When a run's only failure is the exit code of a script of my own, read each step's own result. See
also [[mention-a-restart-only-when-one-is-needed]].
