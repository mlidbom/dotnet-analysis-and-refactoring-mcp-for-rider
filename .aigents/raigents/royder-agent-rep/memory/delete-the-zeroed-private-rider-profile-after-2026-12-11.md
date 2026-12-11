---
name: delete-the-zeroed-private-rider-profile-after-2026-12-11
description: "Pending chore - delete the private Rider profile 3e3910c.zeroed-by-the-crash-20261210 in the user's TEMP once 2026-12-11 has passed and stallrecorder-owner-rep's crash research no longer needs it"
metadata:
  node_type: memory
  type: project
  originSessionId: 97389346-5ffe-4ee8-8166-ee50dab128fd
  modified: 2026-12-11T02:42:50.464Z
---

`%LOCALAPPDATA%\Temp\Royder\private-rider\3e3910c.zeroed-by-the-crash-20261210` is the profile the 2026-12-10 crash
zeroed, kept aside as evidence while package 7cccb00 (the crash-safe records) proved itself. Delete it on or after
2026-12-12, then delete this memory and its index line.

On 2026-12-11 the machine crashed again at 03:03, with the same stop code 0x154. This time nothing in the private
Rider's profile was zeroed: 7cccb00's crash-safe records held. Since 03:41 that day package 1f9e594 is installed. It
carries the same records, plus the fix for closing a solution whose file is gone. stallrecorder-owner-rep is researching
the crash ("the-crash-of-2026-12-10", Magnus's top priority).

**Why:** the folder holds gigabytes. Once 7cccb00's records have proved themselves, it is needed only as evidence of
the crash.
**How to apply:** at the first natural point on or after 2026-12-12, ask stallrecorder-owner-rep whether its crash
research still wants the folder. If it doesn't, delete the folder and this memory.
