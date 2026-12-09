---
name: magnus-jetbrains-license-is-ours-to-use
description: "Running JetBrains tools under Magnus's license (headless Rider, remote-dev-server, trial runs) needs no asking; bypassing a license check is still never done"
metadata:
  node_type: memory
  type: feedback
  originSessionId: 0215a3e8-e083-413e-aa80-d67c66c3e8a4
  modified: 2026-11-22T03:05:58.745Z
---

Running JetBrains tools under Magnus's own license is fine without asking: a trial of a headless Rider, its remote
development server, or any tool that takes the license his Riders and IDEA already use. Magnus, 2026-11-22, when I
said a trial run of Rider's remote-dev-server would need his word since it uses his license: "Of course you can use
my license. You are using it constantly. How do you think I run rider and IDEA etc?"

**Why:** his JetBrains subscription covers every tool they make, and every session here already works through his
licensed Riders. Asking about it is a round trip that buys nothing.

**How to apply:**
- Don't gate a run on "it uses his license", in plans, in helper briefs, or in reports.
- Still never bypass, patch, replace or fake a license check. The goal is a host that runs under his real license.
- Still keep a second instance out of his live IDE folders (`%APPDATA%\JetBrains`, `%LOCALAPPDATA%\JetBrains`): read
  them freely, but give the instance folders of its own. That protects his Riders' settings and caches, not the
  license.
- Publishing headless Royder to others is still a separate question of JetBrains' terms (`dev_docs/backlog.md`, the
  headless section).
