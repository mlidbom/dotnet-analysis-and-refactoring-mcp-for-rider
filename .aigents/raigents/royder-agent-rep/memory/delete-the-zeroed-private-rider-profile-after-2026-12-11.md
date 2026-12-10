---
name: delete-the-zeroed-private-rider-profile-after-2026-12-11
description: "Pending chore - delete the private Rider profile 3e3910c.zeroed-by-the-crash-20261210 in the user's TEMP once 2026-12-11 has passed"
metadata:
  node_type: memory
  type: project
  originSessionId: 97389346-5ffe-4ee8-8166-ee50dab128fd
  modified: 2026-12-10T02:55:08.116Z
---

`%LOCALAPPDATA%\Temp\Royder\private-rider\3e3910c.zeroed-by-the-crash-20261210` is the profile the 2026-12-10 crash
zeroed, kept aside as evidence while package 7cccb00 (the crash-safe records) proved itself. Delete it on or after
2026-12-12, then delete this memory and its index line.

**Why:** it holds gigabytes, and nothing needs it once 7cccb00 has run a day without the crash.
**How to apply:** at the first natural point on or after 2026-12-12, check 7cccb00 is still the installed package,
delete the folder, and remove this file.
