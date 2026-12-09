---
name: mention-a-restart-only-when-one-is-needed
description: Say nothing about restarting Rider unless a restart is what brings Magnus a change
metadata:
  node_type: memory
  type: feedback
  originSessionId: cc0f64d9-42af-4608-9e55-c5cd422f0dc9
  modified: 2026-11-19T12:12:13.977Z
---

Mention a Rider restart only when Magnus needs one to get a change: a changed host, or a frontend jar that changes
what the plugin does. When `everyday deploy` says the plugin was installed but nothing he'd notice waits for it, such as
a jar that differs only in its version number after a release bump, don't mention the restart at all.

**Why:** Magnus, 2026-11-19: "When there is no need for me to restart, please don't even mention something needing a
restart :)". I had reported that the 0.15.1 version bump "takes effect at your next Rider restart, but brings nothing
new" while every real change was already served from the swapped-in tools.

**How to apply:** after `everyday deploy`, check `/health` (the `tools.host` hash) to tell a changed host from a
version-only jar; only a real change gets `### RESTART RIDER ###` or any mention.
