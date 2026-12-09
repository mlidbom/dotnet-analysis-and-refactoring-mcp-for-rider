---
name: keep-the-sandbox-riders-off-when-idle
description: "Stop the sandbox Rider (and the peer) as soon as you're done with it; a running one holds gigabytes of Magnus's memory"
metadata:
  node_type: memory
  type: feedback
  originSessionId: cc0f64d9-42af-4608-9e55-c5cd422f0dc9
  modified: 2026-11-17T16:45:13.677Z
---

Keep the sandbox Rider and the peer sandbox Rider off whenever you are not working with them: after a manual
`sandbox start <solution>` or `peer start`, run `sandbox stop` / `peer stop` as soon as you're done looking.

**Why:** Magnus, 2026-11-17, seeing the sandbox left running with the fixture solution open: "please keep it off when
you are not working with it. Look at that memory usage." It held 2.4 GB in its frontend plus its backend. The
specifications now stop it themselves after each run (commit 166bcb2), so this is about the starts made by hand.

**How to apply:** before ending a report, `sandbox status` and `peer status` should both say it isn't running, unless
the work in progress needs it.
