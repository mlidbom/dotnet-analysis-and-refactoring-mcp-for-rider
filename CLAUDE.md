# Royder MCP — Project Guide

## What This Is

Royder MCP, Royder for short: the preliminary name Magnus set on 2026-11-19, since the name before it was a pain to
refer to. The code, its folders and assemblies, the `dotnet-analysis-and-refactoring` server key, the README and the
Marketplace listing still carry that name, .NET Analysis&Refactoring MCP, until the rename is decided.

A fork of Joshua Light's `resharper-mcp`, renamed on 2026-11-14 (see `dev_docs/swappable-tools.md`).
The standalone primary (`src/Royder.Primary`) serves the agent-facing MCP endpoint on this machine at
`127.0.0.1:23751`. Call a tool directly with an absolute file path or a full `.sln` or `.slnx` path as
`solutionName`. It opens a trusted checkout on demand or routes to desktop Rider when it has the checkout
open. The analysis and editing tools run inside the ReSharper backend in both cases.

## Architecture

### Two-part Rider plugin

Rider plugins require both a JVM frontend and a .NET backend:

- `rider-plugin/META-INF/plugin.xml` — minimal IntelliJ plugin descriptor (no Java/Kotlin code needed for backend-only plugins). Without this JAR, Rider silently ignores the `dotnet/` folder.
- `src/DotNetAnalysisAndRefactoringMcp/` — the .NET backend that runs inside the ReSharper host process: **the host**.
- `src/DotNetAnalysisAndRefactoringMcp.Tools/` — **the tools**, which the host loads into a collectible load context
  and swaps for a newer build between calls, so tool changes need no Rider restart. Read `dev_docs/swappable-tools.md`
  before changing either: code in the tools follows rules so that a swapped-out build can be freed, and the
  specifications check that it was.

### Installed plugin layout (in Rider's plugins folder, such as `%APPDATA%\JetBrains\Rider2026.3\plugins\DotNetAnalysisAndRefactoringMcp\`)

```
lib/DotNetAnalysisAndRefactoringMcp.jar       # plugin.xml descriptor (tells Rider this plugin exists)
dotnet/DotNetAnalysisAndRefactoringMcp.dll    # the host (loaded into ReSharper host)
tools/<build>/                                # the tools build it was installed with, and host.sha256
```

### MCP transport

The official C# MCP SDK (`ModelContextProtocol` NuGet) requires .NET 8+ for HTTP transport,
but ReSharper plugins target **net472**. So we implement a lightweight MCP server manually:

- `McpHttpServer.cs` (host) — loopback HTTP listener on the backend's assigned port. It hands every request to the tools build.
- `Serving/McpRequest.cs` (tools) — implements JSON-RPC 2.0 directly (`initialize`, `tools/list`, `tools/call`, the `internal/*` methods)
- Protocol types in the tools' `Protocol/JsonRpc.cs` and `Protocol/McpTypes.cs`, written with `JsonOf`, never Newtonsoft's serializer
- Uses `Newtonsoft.Json` (bundled with Rider's ReSharper host, no need to ship it)

### Multi-solution support within a Rider plugin cluster

Rider runs each solution's backend, where the plugin lives, in an OS process of its own (`Rider.BackendHost.exe`),
under the one frontend process (`rider64.exe`) that holds every solution's window. So the backends compete for ports,
and restarting Rider ends them all at once.
The plugin uses a **primary/peer** model within each cluster. With the standalone primary installed, the
desktop cluster uses port 23761 on this machine. The plugin alone uses its default base port of 23751.

- **Primary** — the first backend binds the cluster's base port and routes requests for its solutions.
- **Peer** — subsequent backends bind the next available port and register themselves with the cluster's primary via `internal/register` / `internal/deregister` JSON-RPC methods.
- The primary proxies `tools/call` requests for peer solutions by forwarding HTTP requests to the peer's port. If a proxy fails (peer crashed), the stale registration is automatically removed.
- **The private Rider's cluster has no backend as its primary.** The standalone primary holds its base port itself,
  through http.sys as the backends' servers listen, from before the private Rider starts until the primary's process
  ends (`src/Royder.Primary/Hosting/PrivateRiderBasePort.cs`). It answers `internal/status`, `internal/register` and
  `internal/deregister` there, so every backend stays a peer and no watchdog takes the port over. The primary calls each
  backend at its own port, found as Rider opens its solution, so a close ends only its own backend, which by then has
  no call in flight. The launcher starts the private Rider only while its owning primary holds the base port. Until
  2026-12-07 a backend held it and relayed every call: closing its worktree cut the calls it relayed, an edit that
  landed among them.
- If an open fails before the backend ever answers, `SharedRiderHost.BackendOfFailedOpen` asks the private
  Rider's JVM for the process of that exact open instance. A PID confirmed against the supervisor's live
  job members lets the primary wait for its workers after the usual close with the original ETag.
  `verify_on_demand.py --check-failed-open` exercises this with every remaining MCP port occupied.
  `ManagedWorktree.CloseFailure` delays automatic retries of failed closes, up to five minutes.

Component breakdown:

- `McpShellComponent.cs` — `[ShellComponent]` (process-level singleton). Tries to bind the base port; on failure, increments and becomes a peer. Owns the `McpHttpServer`; its watchdog lets a peer take over the primary's port.
- `McpServerComponent.cs` — `[SolutionComponent]` (per-solution). Registers/unregisters the solution with the server on solution open/close, and holds what of it outlives a tools build. Skips solutions without a file.
- `ZoneMarker.cs` — the host's components require ReSharper's `DaemonZone`, so they aren't created in Rider 2026.3's lightweight backend, which loads the plugin too but runs no daemon.
- In the tools, `Serving/`: `OpenSolutions` routes a call (`LocalSolution`, `PeerSolution`), `PrimaryServer` is a peer's registering with the primary, `OtherMcpServer` reaches another Rider's server.
- A call naming no files and no solution goes to the only open solution. With several open it needs `solutionName`.
- The `list_solutions` meta-tool returns all currently open solutions (local + peers).
- `solutionName` matches case-insensitively against the solution filename (without `.sln`) or the full path, or else a
  unique segment of its path, which `list_solutions` gives each of several solutions of one name.
- For a call naming files and no solution, the nearest ancestor with a `.git` file or directory identifies each file's
  own work tree. This applies even with one solution open and when the file does not exist yet. A nested work tree
  needs its own open solution. If no open solution holds every path, the router refuses the call before disk sync
  and names the requested work trees and open solutions. Outside Git, a solution uses its own directory as its root.
- Relative paths try the solution directory and then the work tree, as in `SolutionRoot.Absolute`. An existing
  path takes precedence. For a missing path the router compares its existing ancestor folders. If several solutions
  still qualify, pass an absolute path or `solutionName`. An explicit `solutionName` selects the solution, including
  for an external linked file.
- Of several solutions holding absolute paths in one work tree, `Serving/Routing/SolutionFit` ranks them, the tools
  among open solutions and the primary when choosing one to open alike: first the one the repository names in a
  `.royder.json` at its work tree's root (`RepositorySolution`, `{"solution": "<path from the root>"}`) if it lists the
  files' projects, then one that lists them (`ProjectFolder`: the nearest folder with a project file), then the
  deepest folder holding them all, then the most projects. Compze, with 20 `.slnx` files side by side, needs it. A
  `.royder.json` naming no existing solution is a refusal that says so.
- The standalone primary's private Rider serves one solution per worktree (`OpenOrOpeningSolution`). A call naming
  files and no solution goes to the one the worktree has open or opening there when that one lists the files'
  projects (`PathsToRoute.AreTheirProjectsListedBy`), before `.royder.json` and the rest of `SolutionFit`'s ranking
  (`ManagedWorktrees.SolutionFor`). A call for another of its solutions is refused, saying which to name, or to
  `close_worktree` it first: a worktree never switches solutions on a call's behalf.
- The specifications in `Serving/WithAPeer` run a second sandbox Rider as the first one's peer (`peer start|stop|status`
  in the development tools).

### ReSharper integration

- `PsiHelpers.cs` — shared helpers: file lookup, position-to-node resolution, element resolution, snippet truncation.
- `Tools/IMcpTool.cs` — common interface for all tools. Each tool provides its name, description, JSON schema, and execute method.
- `Tools/IMcpWriteTool.cs` — marker interface for tools that modify the PSI tree (requires write lock + PsiTransaction).
- `Tools/IMcpMainThreadTool.cs` — runs a tool as Rider runs its refactorings: main thread, read lock, its own PSI
  transaction, ReSharper's code taking the write lock where it edits. Under the write lock, ReSharper's searches that run
  on several threads are cancelled: a rename in a project referencing ASP.NET Core failed so until 2026-11-18.
- `Tools/IMcpEditTool.cs` — `IMcpEditTool` marks tools that edit source files (refused while a file is stale; dry runs pass). `IMcpExpandableTool` lets a tool widen its arguments before any lock (e.g. `changedSince` → `filePaths` via git). `IMcpEditBatchTool` is an edit tool whose call can be a batch of edits, each run as a call of its own, with its own disk sync and save (`rename_symbol`'s `renames`).
- `Tools/ToolBatch.cs` — the one batch runner: `ToolBatch.Of(arguments, "filePaths", item: "filePath")?.Run(ExecuteSingle) ?? ExecuteSingle(arguments)`. Top-level arguments apply to every item; each item is isolated.
- `SkippedElements.cs` — guard for solution-/file-wide walks: `skipped.Guard(element, () => ...)`, then append `skipped.Line`. Use it in every loop over types or members.

### Disk sync (`Disk/`)

Before syncing source files, `ToolCall.RunInSyncWithDisk` waits for Rider to take in MSBuild changes and NuGet
restores. Only `reload_projects`, which requests its own reload, skips this check.
Rider reads transitive references from the caller's `project.assets.json`. On 2026-12-17 a rename missed four
callers because Rider hadn't noticed an external restore six minutes earlier.

- Calls in one tools build join the same `ProjectModelSync.TakeInChanges` check. A read waits four seconds
  and then answers with a note. `inspect_code` waits within its inspection budget and declines to count
  issues if the model is still loading. An edit waits until it must begin. The check has its own lifetime under the
  solution and keeps the tools build loaded until it finishes. Its load subscriptions end with each reload.
  A call that joined after the final disk sample began needs another sample. Earlier callers can proceed.
- `ProjectsLoad.IgnoreUnavailable` excludes unloaded and filtered sprojs, even if Rider changes their state
  during the reload. `ProjectsLoad.NotStarted` drops marks that have lost their host.
  `ProjectModelSync.CheckWithin` limits the entire check to two minutes, including the first wait for Rider's
  ready signal. On timeout it logs one warning, remembers the disk times it saw and lets calls proceed with
  possibly stale references. If Rider still isn't ready, checking resumes once it is. A change during the
  wait will still be detected. `Refactoring.When_a_reload_outlasts_a_read` checks both a six-second reload
  and a sixty-second hold with a six-second limit.
- `ProjectInputs.Of` uses Rider's restore output folder and four filenames per sproj, plus the sproj file and
  `Directory.Build.props` and `Directory.Packages.props` up the directory tree. `Restores.SolutionInputs` shares
  paths between sprojs and reuses the list between loads. `Restores.InputTimes` checks disk times outside the read lock.
- After a tools swap the first call checks files written since the backend started. After a swap or a load
  between checks, `TrackedFileContent.MatchesDisk` compares each suspect MSBuild file once with the hash Rider
  already holds. A match skips the reload. Rider's public `FileContentTracker.OnChange`
  would update its state, so we bind its protected read-only comparison and disk hash once per tools build.
  If either signature changes, log one warning and rescan. The sandbox specification
  `Swapping.When_Rider_has_already_loaded_a_changed_project_before_a_tools_swap` checks both paths and a change made
  just before a swap that Rider still has to take in.
- For a changed props file, `ChangedInputs.Since` asks Rider's `IProjectMarkChangeProvider.GetProjectChanges`
  which sprojs track it. A file with no known subscribers, such as a new props file, keeps all its potential
  importers. NuGet outputs have their own check against Rider's marks for its own and external restores.
- `ProjectModelSync.Reload` asks the frontend to rescan the changes, observing `Restores.ProjectsLoad`
  as `reload_projects` does. Rider's NuGet tracker groups changes for two seconds.
  Its ready signal means it has requested a reload. The project model monitor reports
  when the result is in. Ask directly only for sprojs Rider hasn't started loading, then wait for indexing and
  check again for changes during the load. `Refactoring.When_a_restore_adds_a_transitive_reference` changes
  the reference graph only for an external `dotnet restore`.
- On 2026-12-18 two sets of 40 warm `list_symbols_in_file` calls on 243 one-file sprojs in the sandbox
  took 5.1 and 4.8 ms median and 5.4 and 5.1 ms at the 90th percentile for `diskSync`, including the
  source check. Changing the root `Directory.Packages.props` caused one load for its 125 importers.
  The other 118 had a nearer file. The first read warned and the next four spent 5.0, 5.1, 4.9 and 4.7 ms
  in `diskSync`. After Rider took in the next change during `reload_projects`, the following read spent
  8.5 ms in `diskSync` with no rescan. Four reads overlapping a third change shared one load of 125.

Agents edit files on disk while Rider is in the background, and Rider reloads them late (0.1 s to 9 s,
measured). Before every call `McpServerComponent` runs `DiskSync.Run`:

1. Suspects = files the call names (`FileArguments`) + files `DiskChanges` (a `FileSystemWatcher` over the
   work tree and project directories) saw change + files found stale earlier.
2. Under a read lock, check membership for all reported source paths. Compare document text with disk for the
   first 500 watcher paths plus requested and stale files. Normalize line endings and the byte order mark.
3. Stale documents without unsaved edits: `DocumentOperationsImpl.SynchronizeDocumentContentsWithStorage` on the
   main thread under the write lock (Rider's own reconcile: an external change, file marked reconciled).
4. Files the watcher saw change whose change the project model hasn't registered, as it still has their old last
   write time: ReSharper's caches of them rebuilt from their documents (`Disk/CacheRepairs.cs`), as its
   `PsiCachesRepairService` does. ReSharper counts its caches of a file current while that time is unchanged, and a
   document created after the change reads the new text, so it matches disk: until 2026-11-28 `get_file_errors`
   answered from the trees and symbols of the old text, at its offsets ("{ expected" where a method's body had begun).
   The frontend registers a change when asked to rescan, and otherwise every 15 s in the standalone primary's private
   Rider. Only the watcher's changes, once each: after Rider saves a file itself, the project model keeps the old time.
   `tests/live_errors_after_disk_change.py` runs that path, in the sandbox or the private Rider. It didn't reproduce the
   stale answer in any try: that needs a document Rider created after the change, and both kept theirs allocated.
5. Ask the frontend to rescan stale files, the files of step 4, new files and their folders: `FileSystemModel.RefreshPaths`
   (`Disk/Rescans.cs`, see gotchas), on the main thread. It is queued and debounced, not synchronous.
6. Poll until the documents match disk (10 s), asking the frontend to rescan again each second: under load it answered
   a rescan and then didn't pass a deletion on within the 10 s (`tests/live_deletion_under_load.py`). Closed files
   match at once after step 3; a tab open in an editor matches whenever the frontend reloads it. A file still stale
   after that wait is "settled": it is not waited on again until its disk time changes.
7. Before editing, `ReadinessForAnEdit.CheckFiles` checks both ends of a move, even when a read already waited.
   `DiskSyncState.AwaitingFirstCheck` retains watched additions missing under a sproj folder until Rider takes
   them in or the sproj evaluates them. `DiskSyncState.Deleted` remembers deleted files Rider still lists.
   `ProjectModelSync.Reload` requests the sprojs that contain the additions and those still listing the deletions,
   including linked files. After loading and indexing, check again. Trust the evaluation for excluded additions.
   If a deletion is still listed or the reload couldn't finish in time, refuse the edit and list the files
   and sprojs for `reload_projects`. The search for unresolved usages can only see files Rider has.

On 2026-12-20 the sandbox moved an implementation and a caller into a folder where MSBuild includes them at
the next evaluation. After a read, a batch reported success changing only the interface. With the reload it
changed all three. See `Serving.When_a_rename_follows_files_moved_on_disk`,
`Serving.When_a_changed_source_file_is_excluded_by_its_project`, `Serving.When_Rider_keeps_a_file_moved_out_of_a_project`
and `Serving.When_a_linked_compile_item_is_deleted_on_disk`.

A linked `Compile` item can stay in its project after deletion. When its file is back on disk,
`DiskSync` waits until Rider clears `IProjectFile.IsMissing` as well as checking the document's text.
On 2026-12-03 the document already held the restored class while its PSI tree was empty. Rebuilding the caches
before the project model registered the restore still gave `list_symbols_in_file` zero symbols.

The watcher reports a change within 12 ms on an idle machine, and up to 247 ms under load (measured 2026-11-26). A call
that arrives before then misses a change it doesn't name. An agent's next call comes seconds later, but a
specification's comes at once: specifications change files through `SandboxMcpServer.ChangeOnDiskAndWaitForTheFileWatcher`.

A new file is waited for, as in step 6, when the call names it or it lies in a project's folder, which an SDK-style
project takes in: a call that reaches its types by name finds them only once Rider has it. Not every new file the work
tree's watch sees, since one in no project's folder would cost a call the whole wait.

Edit tools are refused while any suspect differs. Read tools get a note instead.

After an edit tool's work, and before its answer, the documents it changed are saved (`Disk/UnsavedDocuments.cs`):
Rider saves what a refactoring changed by itself, right after its transaction, so the call first waits half a second for
that, and then asks the frontend to save what is left (`SaveDocument`), waiting until disk holds their text. A second
save right after Rider's own once left Rider with an empty copy of the file. Documents that differed from disk before
the edit are left alone: someone's unsaved typing. Rider takes in its own save as a change on disk, and at times its copy
then goes back to the text before the edit, as if it had read the file before the frontend wrote it: a document whose
file holds the edit's text while its copy differs is reconciled with disk (`Disk/Reconciliation.cs`), as the disk sync does.
`tests/live_edit_race.py` reproduces that race in the sandbox.

Rider's frontend writes a file it saves with IntelliJ's safe write (`Disk/SafeWrite.cs`): it copies the file to `name~`,
opens it, which empties it, writes the text through to the disk, closes it and deletes the copy. Under load the file read
empty for more than half a second, and the frontend began writing an edit 0.8 s after the call. Meanwhile Rider's copy can
go back to the text before the edit, so that it looks saved: the backend takes in a change on disk from the save before,
at times within 30 ms of the edit. So the call records the documents the edit changes and the text it gives each, from
ReSharper's notice of every change made in a document transaction, which a reload isn't (`Disk/DocumentsOfAnEdit.cs`), and the
save is judged by that text (`Disk/FileSave.cs`): a
file that holds the text it held before, reads empty or has the copy beside it isn't written yet, and the waits go on,
up to 10 s from the save's start, rather than say it doesn't hold the edit. The answer comes once each file holds the
edit's text with no copy beside it, so that a read right after it finds the file whole, and free: a read that shares it
only with readers, as `File.ReadAllText`, failed while the frontend held it. `tests/live_save_window.py` watches a file
while Rider saves renames in it, and showed the false warning in each of five runs before the fix (2026-12-03).

Rider's backend computes an edit on its copy of a file and sends it to the frontend as changes at offsets, which the
frontend applies to its own copy and saves: when one copy hasn't taken in a change on disk, the edit lands at the wrong
places (2026-11-24). So before an edit the disk sync gives the watcher 100 ms, and asks the frontend to rescan every
suspect, not only those the backend had stale. After the save, a file that has held another text than the edit gave
Rider's copy for half a second gets a WARNING in the answer (`Disk/FileNotTheEditsResult.cs`). `tests/live_edit_after_disk_change.py` reproduces
it in the sandbox.

On Windows a mapping can keep the frontend from opening the file for writing. On 2026-12-20 this left
an override renamed and its base unchanged. The sandbox reproduced it with a real mapping. Rider's
frontend removed the document from its unsaved set when it queued the write. The backend still saw it
as unsaved and sent another save request after the mapping was released. Nothing was written.
The failed safe write left its copy beside the original.

After the save wait, `FailedWrite.Complete` tries to finish such a write on disk. `Disk.DocumentEdit` holds
the text before the first transaction change and after the last. Recovery checks the original text and
the encoding, stages the result under the temporary folder's `Royder`, then verifies the original bytes
again before `File.Replace`. This needs the same volume. A link, a different file or an unrecognised
backup stops recovery. It removes only a matching backup absent before the edit. The original is never
truncated. This changes no document in memory. `Reconciliation.Reconcile` then takes in what's on disk,
even on failure, leaving any unsaved text other than the recorded edit alone.
`FailuresAfterAnEdit.When_a_renames_file_is_mapped` checks the BOM, line endings and Rider's copy.
`FailuresAfterAnEdit.When_a_renames_file_stays_locked` checks a failed replacement and a real retry.
`FailuresAfterAnEdit.When_another_writer_changes_the_file_after_riders_write_fails` checks a concurrent edit.

A tool that moves files (`IMcpFileMovingTool`, such as `move_type_to_namespace`) moves them on disk after that save
(`Disk/FileMoves.cs`), as `git mv` would, and waits until Rider's project model has them where they went. Not through
the project model: a file it moved into a folder new to an SDK-style project became a `<Link>` in the project file.

Before a type rename or a move to another namespace, `ReadinessForAnEdit.RescanDestinations` waits for the frontend to
answer a rescan of the destination folders. The answer only acknowledges the request. Rider may still refuse a file
rename because a previous checkout had a file there. On 2026-12-20 the sandbox reproduced the refusal by deleting
the destination after disk sync while the backend's main thread was held.

When Rider's retries fail and the path is free, `Renames.FilesNamedAfterTheRenamedTypes` leaves the move to
`Disk.FileMoves` after the save. `SavedEdit.VerifiedTextOf` checks the source still holds the saved edit.
The move never overwrites a file. The wait checks the text at the destination in Rider, since the model can
already contain a file at that path. The answer and later batch items follow each successful move. An occupied
destination still earns a warning if the caller applied the rename despite conflicts.
See `Refactoring.When_a_type_rename_targets_a_file_Rider_has_seen`.

**Never change a document's text from the backend** (`DocumentBindingUtil.SyncDocumentsWithFiles`, `ChangeDocument`):
it is an in-memory edit, the document counts as unsaved, and Rider's autosave later writes it over disk. Observed:
it reverted a file the agent had just restored. `tests/live_disk_sync.py` checks for this.

### Call records (`ToolCallRecords/`)

`ToolCall` appends a line of JSON for every call to `calls\calls.jsonl` beside the folder of tools builds the Rider
serves (`SwappableTools.FirstFolder`): `%LOCALAPPDATA%\Royder\calls` for the everyday Riders and the standalone
primary's private Rider, `%LOCALAPPDATA%\Royder\sandbox\calls` for the sandbox and its peer. A record has
the time the call began, the solution, the tool, how many files the arguments named, the total time and each step's
in milliseconds (`expand`, `diskSync`, `indexing`, `moduleReferences`, `work`, `errorCheck` within `work`, `save`, `fileMoves`, those the call ran;
see `ToolCallStep`), and whether it
answered with an error: an object with an `error`, or a throw, the timeout included. Each edit of a batch
(`IMcpEditBatchTool`) runs as a call of its own and has a record of its own, with `batch`, the batch's `id`, and `edit`,
its place in it; the batch's record has `edits`, and its `work` holds every edit's time. A writer holds the file alone
for its line, the others retrying on the sharing violation; past 10 MB it becomes `calls.1.jsonl`. Read them with the
development tools' `calls [--since 2h] [--tool rename_symbol] [--sandbox]`: per tool, the count, the errors, the median
and 90th-percentile total, and each step's median.

### Royder's folders

Magnus, 2026-12-08: what Royder keeps goes under one folder, `%LOCALAPPDATA%\Royder` (`RoyderFolder`, in the host and
in the development tools), and what it builds again when it is gone goes in the temporary folder of the process that
writes it, under `Royder`, so that cleaning that out is safe. Never a temporary path typed into code or settings.

- **`%LOCALAPPDATA%\Royder`:** `tools` (the everyday Riders' tools builds), `calls`, `primary` (the installed standalone
  primary, including `settings.json`, `Run-RoyderPrimary.ps1`, `logs`, `late-renames` and the last two packages),
  `everyday-rider\replaced-builds` (the plugin builds an install replaced), and `sandbox` (the sandbox's history: its
  `calls`, `specification-runs.log`, and the tools builds it serves, beside which the tools keep the records).
- **The temporary folder's `Royder`:** the private Rider's profiles, `private-rider\<package>`, in the primary's own
  temporary folder, the user's, which the sign-in task gives it; the sandbox Riders' folders, `sandbox` and
  `sandbox-peer`, in that of whoever starts them, `C:\Dev\AgentTMP` for an agent; the packaging's staging and the catalog
  capture's profile.
- **`%LOCALAPPDATA%\SandboxRiders`,** the sandbox turn, stays until the symbol linker's port of the queue (backlog,
  Known bugs).
- **Until 2026-12-08 all of it was in `%LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp`** and its `Sandbox` and
  `SandboxPeer` siblings, which Defender scanned, caches included: 25.8 GB of private Rider profiles and 4.5 GB of
  sandbox. The first update of the primary from there moves it (`tools/Move-RoyderOutOfItsOldFolder.ps1`), and leaves
  the old folder as a junction to `%LOCALAPPDATA%\Royder` for the hosts started before the move, which read
  `primary\settings.json` and `tools` there, and for the symbol linker. `everyday deploy` refuses to install a plugin
  until that update has run: its host would find no settings in Royder's folder, and take the primary's port.

## Tools

| Tool | Description |
|------|-------------|
| `find_usages` | Find all references to a symbol (uses `IFinder.FindReferences()`) |
| `get_symbol_info` | Get detailed symbol info: kind, type, params, docs, base types, declaration location |
| `find_implementations` | Find implementations of interfaces/abstract classes and overrides of virtual members |
| `get_file_errors` | Syntax errors and unresolved references from the PSI tree, not every compile error; deduped, capped, `changedSince` git mode |
| `search_symbol` | Search symbols by name (substring match) across the solution |
| `go_to_definition` | Navigate from a usage site or symbol name to the declaration location; a JSON form of every declaration a name stands for |
| `get_solution_structure` | List all projects, target frameworks, and project-to-project references |
| `browse_namespace` | Browse namespace hierarchy: child namespaces and types in a namespace, with their members on request; a JSON form |
| `list_symbols_in_file` | List all declarations in a file (types, methods, properties, etc.) |
| `list_solutions` | List all currently open solutions (server-level meta-tool) |
| `fix_usings` | Fix missing C# using directives by resolving unresolved type references against the symbol cache |
| `flow` | Describe control flow of a method or type: execution steps, branches, loops, error paths, inlined call targets, why-hints |
| `get_symbol_source` | Get the full declaration source code of a symbol (not just a truncated snippet) |
| `get_call_hierarchy` | Call hierarchy of a method or property as a text outline (`CallTrees/`): `incoming` (callers via `IFinder.FindReferences`, each with its call sites' lines) or `outgoing` (callees, implementations followed, the solution's code by default) |
| `get_type_hierarchy` | Inheritance hierarchy of a type as a text outline (`TypeHierarchies/`): `supertypes` (base types and interfaces, compiled ones included) or `subtypes` (the solution's, via `FindInheritors`) |
| `get_diagnostics` | Run the daemon (`DaemonHighlightingCollector`) on a file: severity, inspection id, message, location, quick-fix availability |
| `inspect_code` | Inspect Code's engine (`CollectInspectionResults`) over files, folders, projects, the solution, or the files changed since a git ref. Includes solution-wide inspections when the requested files have current results |
| `list_quick_fixes` | List ReSharper quick-fixes (bulb actions) available at a position |
| `complete_at` | Get code completion suggestions at a caret position (runs on the R# main thread) |
| `reload_projects` | Rider's Reload Project for the projects of the given files, waited for until loaded and indexed |

Mutation-capable tools (main-thread execution, with dispatch controlled by the marker):

| Tool | Marker | Description |
|------|--------|-------------|
| `rename_symbol` | `IMcpMainThreadTool` | Semantic solution-wide rename via `RenameRefactoring`, a namespace's via `RenameNamespaceWorkflow`, a tuple element's via `RenameTupleComponentWorkflow` (`Renames/IHeadlessRename`). Takes one rename or a `renames` batch, with a separate transaction for each item and rollback for `dryRun`, but for a namespace's, which predicts its files and runs nothing (`Renames/PredictedFiles`) |
| `move_type_to_namespace` | `IMcpMainThreadTool` | `MoveToNamespaceWorkflow` headless; checks the declaration moved, adds usings for extension-method callers, moves the file to its namespace's folder |
| `generate_members` | `IMcpWriteTool` | Generate members via `GeneratorWorkflowFactory`; relies on the framework's auto-commit transaction |
| `apply_quick_fix` | `IMcpAsyncTool` | Apply a bulb action via `BulbActionExecutor` (which self-transacts) |
| `apply_suggestions` | `IMcpAsyncTool` | Apply scoped quick-fixes by inspection id via `IModernManualScopedAction.ExecuteAction` (ReSharper's "Fix all in file/folder/project/solution" engine, `scope`); complements position-based `apply_quick_fix` |

### What the symbol linker relies on

The .NET Terminal Symbol Linker relies on this plugin, and its session asked to be told
before any of the following changes, so it can add a specification first (2026-11-17):

- the JSON form, `format: "json"`, of `go_to_definition` and `browse_namespace`, which it reads: a contract
  (`Tools/Json/`), agreed with its session, which the `JsonForm` specifications check. Its 0.2.11
  reads only the JSON form, and requires our 0.15.0, the first release with it; its releases up to 0.2.10 parsed the
  text of `list_solutions`, `browse_namespace`, `get_symbol_info`'s members section and `go_to_definition` instead.
  Since 2026-11-24 a type declared in parts is at its `MainDeclaration`, the part in the file named after it, as in
  the other tools, not at whichever part ReSharper lists first; the session `symbol-linker` was told first. Since
  2026-12-11 a nested type's file named after it is `Outer.Nested.cs` too, and a part in a solution's file comes
  before a generated part; no `symbol-linker` was running to tell, and the JSON's shape is unchanged. Since
  2026-11-24 too, a member's name gives a declaration for each of its overloads, in the order they are declared, and
  every declaration has a `signature`, such as `method Mix(first:string, second:string) : string`: agreed with
  `symbol-linker`, whose picker shows it. Since 2026-11-26 a declaration or type a source generator wrote has `file`
  null, its `line` and `column` in the generated file, and `generator` and `hintName` beside them: agreed with
  `symbol-linker`. Since its 6b28821 the linker opens such a declaration's file: the file named `hintName` under the
  node named `generator` in Rider's project model, at `line` and `column`, so it relies on those four of generated
  declarations in `go_to_definition` and of generated types in `browse_namespace`. Since its 84bd64d, of 2026-11-27,
  it links qualified names and namespaces as Cloyt's chat does, so it reads `qualifiedName`, `file`, `line`, `column`
  and `nestedTypes` of `browse_namespace`'s types too;
- `/health`'s `solutions[].path`: since its 5ed07e1 it calls no `list_solutions`, and calls a tool only once `/health`
  lists the absolute path of the solution file Rider has open, which it passes as `solutionName`;
- what its sandbox Rider copies from ours: the everyday plugin folder, the tools builds in
  `%LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp\tools`, each with its `host.sha256`, and `/health`'s
  `solutions[].tools.build` and `.host`, by which it waits until its sandbox serves the newest build. Since 2026-12-08
  the builds are in `%LOCALAPPDATA%\Royder\tools`, and the old folder is a junction to `%LOCALAPPDATA%\Royder`, which
  stays until the linker reads the new path (see "Royder's folders");
- the sandbox turn (`Riders.SandboxTurn`), which Royder takes after building the plugin, so that one suite runs sandbox Riders at a
  time: `%LOCALAPPDATA%\SandboxRiders\turn.lock`, which stays there until the linker's port of the queue, held open
  for reading and writing and shared only for reading, with
  a line saying who holds it, `{what for}, process {id}, since {time}`. Since 2026-12-03 our `sandbox start` passes
  the turn to a keeper process that holds it for an experiment, for an hour unless told otherwise, and the line then ends
  with `, until {time}` (`SandboxTurnHolder`). Our waiters join `turn.lock.queue`. Under the global mutex
  `SandboxRiders.SandboxTurnWaiter.Join`, each creates a file numbered one above the highest remaining
  `<number>.waiter` (starting at 1). Its handle deletes the file on close or process death. Only the first waiter
  tries `turn.lock`. A change of holder or queue position renews the 20 minutes of patience, measured from the
  current holder's `Until` when that is later. The linker's copy still races directly for `turn.lock` and gives
  up after 20 minutes in total. Its port is in the backlog's Known bugs. On Windows,
  `dotnet run --file tests/verify_sandbox_turn.cs` checks the queue, a killed waiter, the keeper handoff and
  the 20-minute patience. It takes the real turn without starting Rider.

### What the machine stall recorder relies on

The machine stall recorder, Kymo (raigent `kymo-head`), counts Royder's processes as
a session of their own, "Royder", by their command lines (`TheProcessOfASession` there). Tell it before changing
either marker, such as at the product's rename (agreed 2026-12-08):

- **The private Rider's `java`, whose descendants are its Rider backends:** its command line holds
  `\Royder\private-rider\`, the folder of its profile, whose `runs\<id>\host.args` it is started with (`java @…`). An
  installed primary's settings name no `rider.profileDirectory`, so that it stays there. The headless checks name one
  of their own, and so don't match.
- **Royder's own processes:** the program `Royder.Primary`, which runs git and the PowerShell that starts its private
  Rider, and the `powershell` that runs `Royder\primary\Run-RoyderPrimary.ps1` and starts it.

> `complete_at` is logically read-only but implements `IMcpSelfTransactingWriteTool` solely to obtain main-thread dispatch (the completion engine asserts the R# main thread); it performs no writes.

### Symbol resolution

All tools that take a symbol accept **two modes**:
- `filePath` + `line` + `column` (1-based) — resolve from a specific code position
- `symbolName` — resolve by name (e.g. `"MyClass"`, `"Namespace.MyClass"`, `"MyClass.MyMethod"`)
- Optional `kind` filter (`"type"`, `"method"`, `"property"`, `"field"`, `"event"`) to disambiguate

`PsiHelpers.ResolveSymbolByName` looks in the source symbol index, then in DLLs referenced by the solution's
sprojs (`LibrarySymbolScope.REFERENCED`), then in all libraries Rider knows (`LibrarySymbolScope.FULL`),
then in sources ignoring case. `SymbolName.Matches` accepts a suffix starting at a dot boundary.

When multiple symbols match, tools return an **ambiguity error** listing the candidates with fnames, kinds and
locations. For each compiled fname, keep the first assembly sname. This gives one declaration of `System.String`
when the solution references both `mscorlib.dll` and `System.Runtime.dll`, as
`JsonForm.When_the_solution_targets_dotnet_and_dotnet_framework` checks. Several referenced paths for that
same assembly sname give an ambiguity with each path, even if the assembly versions match, as for Mavalonia
0.19.0 and 0.20.0. A position in the caller picks the one it uses.
`Navigation.When_two_DLLs_share_an_assembly_identity` checks this with two versions of `Lettering.dll`.

`search_symbol`, `get_file_errors`, `get_solution_structure`, `browse_namespace`, and `list_symbols_in_file` use their own input formats.

`search_symbol` excludes namespace declarations by default to reduce noise. Pass `includeNamespaces: true` or add `"namespace"` to the `kinds` filter to include them.

### Batch mode

Most tools support batch mode — processing multiple inputs in a single tool call:

- **Symbol-based tools** (`find_usages`, `get_symbol_info`, `find_implementations`, `go_to_definition`) accept a `symbols` array of objects, each with `{symbolName, kind, filePath, line, column}`.
- **File-based tools** (`get_file_errors`, `list_symbols_in_file`, `fix_usings`, `format_file`) accept a `filePaths` array of strings.
- **`search_symbol`** accepts a `queries` array of strings.
- **`browse_namespace`** accepts a `namespaceNames` array of strings.
- **`rename_symbol`** accepts 1–100 `renames`, each with `newName` and either `symbolName` (optionally `kind`) or
  `filePath`, `line` and `column`. Give every target as it is before the first rename. The batch tracks them through
  column shifts and file renames. Top-level `dryRun` previews each item against the original code and
  `applyDespiteConflicts` applies to every item. Results follow input order. An error conflict refuses its own item.
  Each actual rename has its own disk sync, main-thread turn and save. If the save reports a problem, later edits
  are listed as unattempted. If a write fails, the warning lists the files that hold the edit and those that
  don't. The item to retry uses the position just before that rename, after earlier successful renames.
  Check whether the declaration is still there with its old spelling before retrying.
  The 100 is for the answer's size (`RenameBatch.MaximumSize`): 100 parameter renames
  answer about 30,000 characters.
- **A batch of edits has a time budget** (`Tools/BatchTimeBudget.cs`): an edit starts only while the
  time since the tools took up the call, plus the slowest edit of the batch so far, is under the caller's deadline less
  15 seconds (`CallersDeadline`), so that the answer arrives before the standalone primary's deadline, after which MCP
  clients give up: 40 seconds for the usual 55, less when the primary's warm-up took some of it. Each rename it didn't
  start says so in its place, with the item to send it again as: at the position its declaration's name or caret has
  after the earlier renames, in the file it is in now. `RenameSite.RememberEditedRange` captures the line and
  column on the main thread along with the text, before the transaction commits. `RenameBatch.NotAttemptedInTime` checks the whole text on
  disk before giving that position. On 2026-12-20 after rename 35 in the sandbox the disk held all 2,430
  characters and Rider had reloaded the previous 2,412. Its copy caught up 106 ms after a probe for the
  next position failed. A target with no source site still uses ReSharper's pointer.
  The answer's last line says how long the batch ran, and what
  its budget was. A batch that comes with 15 seconds or less of its deadline left, as after a warm-up of the solution
  that took most of the primary's 55, is cancelled at once, before its disk sync: nothing attempted, how much was left,
  and to send it again as it was (`BatchTimeBudget.AllowsNoEdit`).
  If a rename runs past the primary's deadline, look in the next text answer for that worktree.
  For a batch answer over 1,500 characters, it gives the path of a file holding the complete answer,
  including every retry and the timing. See `LateEditOutcomes.ForNextAnswer`.
  `DOTNET_ANALYSIS_AND_REFACTORING_MCP_BATCH_SECONDS` in Rider's environment sets another budget: the
  specifications' sandbox Rider has 10 seconds.

Results are concatenated with `=== [N/total] label ===` separators. Shared options (e.g. `maxResults`, `kinds`, `mode`) are specified at the top level and apply to all items. Single-input parameters remain for backward compatibility.

### Language support

PSI file resolution is **language-agnostic** (`GetPsiFiles<KnownLanguage>()`), supporting C#, F#, VB, and any language with a ReSharper PSI implementation.

## Key Findings & Gotchas

### ReSharper SDK
- `JetBrains.ReSharper.SDK` 2026.3.0, the SDK of the Rider Magnus runs, targeting `net472`: the SDK provides reference
  assemblies, and builds on Linux too (CI).
- Its packages pin `System.Threading.Tasks.Extensions` at exactly 4.5.4 while some of its own assemblies were built
  against 4.6.0. Both projects suppress the MSB3277 this gives: it is inside the SDK's graph, at compile time only.

### SolutionComponent attribute
The parameterless `[SolutionComponent]` constructor is **obsolete** since 2025.3. Must use:
```csharp
[SolutionComponent(Instantiation.ContainerAsyncAnyThreadSafe)]
```
The `Instantiation` enum lives in `JetBrains.Application.Parts`.

### Threading model
PSI reads run on ReSharper's JetPool through `McpToolExecution.Read`, using
`StartConstrainedReadActionAsync` and `IPsiFiles.AllDocumentsAreCommittedConstraint` (see below for why not
`AllDocumentsAreCommittedReadConstraint`).
Do not use ordinary .NET thread-pool tasks for PSI access. Read callbacks may be
interrupted and retried when IDE writes arrive; keep them free of side effects.

`IMcpAsyncTool` coordinates analysis and mutation. `ReadThenMain` prepares under a
background read lock and uses the SDK's main-thread continuation, which reruns
preparation if a write intervenes. `apply_suggestions` and `apply_quick_fix` use
this path; daemon analysis must never run under a write lock. Their scoped/bulb
actions own their write transactions. Listing and dry-run paths stay read-only.

Other `IMcpWriteTool` implementations retain main-thread write dispatch. Each
request has a solution-bound lifetime and a 120-second timeout; termination
cancels queued work and requests interruption of active background reads.

### An edit that runs out of time (`EditCall`, since 2026-12-03)

Royder never tells an agent that an edit failed, or went unanswered, while it can still land. Ending a call's
lifetime stops what the call still waits for, not a refactoring Rider is running: on 2026-12-02 a rename hung four
minutes on Rider's main thread, in `MakeWritable`, waiting for Rider's frontend, after its call had timed out.

- `McpToolExecution` knows whether a call's work has begun on Rider's main thread (`OnMainThread`,
  `UnderTheWriteLock`, `ThenOnMainThread` for `ReadThenMain`'s continuation). `CancelUnlessBegunOnTheMainThread`
  decides it atomically against the work's beginning: cancelled work never begins.
- An edit (`EditCall`: an `IMcpEditTool`'s call that isn't a dry run) not begun by the caller's deadline less 5
  seconds is cancelled and answered so (`UnfinishedEdit`, `CancelledBeforeItBegan`). The standalone primary gives
  its deadline in the call's `_meta` (`CallersDeadline`); other callers are taken to wait 55 seconds. One begun goes
  on, and is answered at 120 seconds as still being applied, saying where it may land (`StillBeingApplied`).
- Both answers carry `_meta` `dev.magnus.royder/unfinishedEdit`, and edit tools' definitions carry
  `dev.magnus.royder/editsFiles`: the primary reads them. It compiles `EditCall.cs` and `CallersDeadline.cs` in.
- A cancellation before the edit began also carries `dev.magnus.royder/frontendNotAnswering: true` when the frontend
  answered no rescan during the wait. The primary ends its private Rider then. A desktop Rider stays open and the
  answer suggests checking for a dialog.
- The primary: see "Call and removal behavior" in `dev_docs/headless-royder/standalone-primary.md`.
- A failure in the call's save of an edit's files, or in moving them, comes once Rider has applied the edit: the answer
  is the edit's result with a WARNING that names the failure and the files to check on disk (`FailureAfterTheEdit`),
  not the tool's error, and a batch attempts no rename after it (`SavedEdit.Verified`). Until 2026-12-10 a single
  edit's call was answered as the tool's error. A specification's call can have its save fail (`FaultsForSpecifications`).

### What an edit waits for before it begins (`ReadinessForAnEdit`, since 2026-12-03)

Before a refactoring's work begins on Rider's main thread, the call waits, off the main thread and cancellably, for
what Rider would otherwise do or wait for there, where nothing stops it:

- **ReSharper's module references** (`ModuleReferences`, the record's `moduleReferences` step), for every
  `IMcpMainThreadTool`'s call, dry runs too: the modules that reference the module of each file the call names or
  whose symbol it names, which ReSharper computes on first use from every module's references, and again after a
  project's references change. On 2026-12-03 the first rename in Royder's own solution, just opened in the standalone
  primary's new profile on a busy machine, spent about 30 of its 62 s on the main thread computing them, from its
  database of 1,161 assemblies, then 16 s in a cache job of the renamed file, and ran past its caller's deadline.
- **For an edit, Rider having taken in what changed on disk:** the model caught up with NuGet restores and MSBuild
  changes (`ProjectModelSync`), its frontend answering the disk sync's request to
  rescan the changed files (`DiskReport.UnansweredRescan`; on 2026-12-02 an edit went on after an unanswered rescan
  of 683 files and hung in `MakeWritable`), and ReSharper done indexing them, which an edit waits for as long as it
  must, where a read waits a second and answers with a note.

An edit waits until it must begin, 5 s before its caller's deadline, as it does for Rider's main thread. Not ready by
then, it is cancelled before it began (`UnfinishedEdit`, `CancelledBeforeItBegan`), and the answer says what Rider was
still doing. `When_ReSharper_is_still_computing_its_module_references_as_an_edit_must_begin` holds the
computing with a fault for specifications (`FaultsForSpecifications`). `tests/live_edit_after_large_change.py`, run by
hand against a clone of Compze, times a rename right after a git checkout of thousands of files, or, with
`sandbox run --without-caches`, the first rename in a solution opened as in a new profile.

`McpToolExecution.Rescans` includes the source rescans and the requests and retries of every shared check the call
joins. A reply after a request's five seconds still counts as a sign of life. The primary ends no Rider over a
slow reply or time spent waiting for the backend's main thread to send a request. If `DiskSync.WaitForReload`
is still polling at the edit deadline, `ToolCall.AnswerAsync` checks the same history before cancelling the
requests. Cancellation itself completes the pending tasks. The sandbox specification
`UnfinishedEdits.When_an_edit_waits_for_the_frontend_to_answer_a_rescan` checks a reply during a retry, no
reply, and no reply while waiting for a file to join a sproj.

On 2026-12-17 "Cannot Save Files" blocked the private Rider's frontend for six minutes after a rename of 823 files.
Before opening a solution, `PrivateProjectStore.open` requests the application service `remotecloseworktree.ModalDialogs`.
The first request installs the private Rider's one listener. It logs modal prompts in `idea.log` and cancels them.
Cancel keeps unsaved edits for a later save. OK would revert them. Modal progress continues normally.
`tests/headless/verify_on_demand.py --check-dialog` checks a real prompt and recovery from unanswered rescans.

### Getting PSI files
`IPsiSourceFile.GetPrimaryPsiFile()` does not exist. For language-agnostic access:
```csharp
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Files;
sourceFile.GetPsiFiles<KnownLanguage>(PsiLanguageCategories.Primary); // the file's own tree, any language
```
Always pass `PsiLanguageCategories.Primary`. Without it, `GetPsiFiles` also builds injected-language files, which
runs ReSharper's injection scan over every string literal: slow, and it crashed with an NRE in `GetRuntimeFeatures`
on TPS files (the root cause of the old `go_to_definition` / `get_file_errors` crashes near string literals).
For a specific language: `sourceFile.GetDominantPsiFile<CSharpLanguage>()` (requires `T : PsiLanguageType`).

### Document coordinates
`DocumentCoords` takes typed intrinsics, not plain ints:
```csharp
var docLine = (Int32<DocLine>)(line - 1);    // 0-based
var docColumn = (Int32<DocColumn>)(column - 1);
var coords = new DocumentCoords(docLine, docColumn);
```

### Document range from tree nodes
`GetDocumentRange()` is an extension in `JetBrains.ReSharper.Psi.Tree.TreeNodeExtensions`. If overload resolution fails, call it explicitly:
```csharp
var range = TreeNodeExtensions.GetDocumentRange(node);
```

### Document offset to coordinates
`IDocument.GetCoordsByOffset()` is obsolete. Use:
```csharp
var coords = documentOffset.ToDocumentCoords();
```

### Type presentation
`PresentationLanguageForTests` does not exist. Use `CSharpLanguage.Instance` as fallback:
```csharp
var lang = declaredElement.PresentationLanguage ?? CSharpLanguage.Instance;
type.GetPresentableName(lang);
```

### Abstract check on types
`ITypeElement.IsAbstract()` doesn't exist. Cast to `IModifiersOwner`:
```csharp
if (typeElement is IModifiersOwner m) result["isAbstract"] = m.IsAbstract;
```

### Namespace access
`GetContainingNamespace()` is on `ITypeElement`, not `IClrDeclaredElement`. For non-type elements, go via `GetContainingType().GetContainingNamespace()`.

### Symbol scope for namespace browsing
`LibrarySymbolScope` is in `JetBrains.ReSharper.Psi.Caches`:
```csharp
using JetBrains.ReSharper.Psi.Caches;
var symbolScope = psiServices.Symbols.GetSymbolScope(LibrarySymbolScope.NONE, caseSensitive: true);
var globalNs = symbolScope.GlobalNamespace;
globalNs.GetNestedNamespaces(symbolScope);
globalNs.GetNestedTypeElements(symbolScope);
```

### Project references
`GetProjectReferences` requires a `TargetFrameworkId`:
```csharp
using JetBrains.ProjectModel.Impl;
foreach (var tfm in project.TargetFrameworkIds)
    foreach (var reference in project.GetProjectReferences(tfm))
        var name = ProjectReferenceExtension.GetReferencedName(reference);
```
`IProjectToProjectReference` does **not** have `ResolveReferencedProject()` — use `GetReferencedName()`.

### Headless refactorings need a CompilationContextCookie
ReSharper's refactoring machinery reads the ambient `CompilationContextCookie` (e.g. the naming
suggestions built inside the `RenameDataModel` constructor resolve runtime features through it).
The IDE's actions establish that cookie before invoking a workflow; a headless caller must do it
itself, otherwise the machinery falls back to the universal context and NREs deep inside
`ModuleReferenceResolveContextExtensions.GetRuntimeFeatures` (observed on Rider 2026.2):
```csharp
var resolveContext = declaredElement.GetSourceFiles().FirstOrDefault()?.ResolveContext;
using var cookie = CompilationContextCookie.GetOrCreate(resolveContext);
```

### Asking the frontend to rescan: `RdFsRefreshRequest`
It takes a `List<RdPath>`, which `JetBrains.IDE.PathExtensions.ToRd(VirtualFileSystemPath)` makes (`Disk/Rescans.cs`).
`RdCall.Start` asserts the protocol thread: call it inside `IShellLocks.Tasks.StartNew(lifetime, Scheduling.MainGuard, ...)`.

### `IPsiFiles.AllDocumentsAreCommittedConstraint`, not `AllDocumentsAreCommittedReadConstraint`
That class is internal since Rider 2026.3: built against the 2025.3 SDK, constructing it failed every tool call with a
`MethodAccessException` in `McpToolExecution`'s constructor. The public constraint also requires that no PSI
transaction is running (`IPsiTransactions.NoPsiTransactionConstraint`).

### Position resolution near string literals
Asking a string literal for references runs ReSharper's language-injection analysis, which NREs in
`GetRuntimeFeatures` without an ambient `CompilationContextCookie`. `PsiHelpers.ResolveAt` sets the cookie and skips
literal nodes (`PsiHelpers.IsLiteral`). Its fallback, resolving the identifier text by name when ReSharper threw anyway,
went on 2026-12-10: no Rider's log showed it used.

### Rolling back a transaction that empties a namespace
ReSharper's refactorings update the symbol cache inside their PSI transaction (`Caches.Update()`). When a namespace
loses every declaration there, as in a rename or move of it, the rollback (`TrieRollback`) rebuilds it a file at a
time: some files' parts get the namespace object their declarations remember, which a part holds weakly, others a new
one. The namespace ends up split, its `GetSourceFiles()` lists only some of its files, and repeated rollbacks break
every later refactoring with a NullReferenceException in `SourceTypeNamesCatalog.Remove`. Dropping the files' symbols
afterwards (`IPsiSourceFileCache.Drop`) throws too, a KeyNotFoundException in `CaseInsensitiveNamespaceRegistrar`, and
editing the files doesn't heal it; reopening the solution does. So a namespace's rename is never rolled back: its
preview predicts the files (`Renames/HeadlessNamespaceRename`, 2026-12-10). A split shows in `browse_namespace` of the
namespace as a nested namespace or a type missing, or a type listed many times, and in a namespace's rename preview as
fewer files than declare the namespace.

### Keeping batch positions through a large rename

`BatchRenameTargets.RememberPositionsBeforeCommit` reads each marker inside the transaction, after
checking conflicts. Previews and refused edits leave the saved positions alone. ReSharper 2026.3's
`DocumentChangeInfo.ApplyChanges` can turn more than 40 changes spanning over a third of a document
into one replacement at commit. That invalidates markers inside it. The next edit still checks the
entire text before reusing a position.

On 2026-12-20 the sandbox reproduced the loss of all 42 later targets with 61 changes in a partial
class's main file. The edited text matched on the next call but the markers were already invalid.
See `Refactoring.When_a_batch_renames_a_field_used_across_partial_files`.

### Parameter renames in a hierarchy

`rename_symbol` matches a parameter by position across interface members, implementations, base members and
overrides. Set `renameParameterInHierarchy` to false for just the selected declaration and its usages.
An item in `renames` can override the call's setting. Retry items keep the setting.

`Renames.ParameterHierarchy` uses Rider's member rename finder, `OverridesSupport.OverridesFinder`. The lighter
finder used for parameter suggestions can stop at the root when starting in an implementation. The full finder
follows each source root down to sibling implementations and reports compiled members at the boundary.
`HeadlessRenameWorkflow.Of` supplies the source parameters together to `Rename.RenameDataModel`, so ReSharper
searches for all their usages and checks their conflicts in one transaction. The answer lists the members
and identifies the compiled ones that keep their parameter snames.

For lambda parameters, `Renames.SiblingLambdaParameters` checks the declaration that a duplicate parameter
conflict points to. ReSharper reports a conflict between sibling lambdas in a chain or in a single call.
Ignore it only for two disjoint C# lambdas. A duplicate in the same parameter list remains an error.

### Crefs to renamed methods

`DocCommentBlock.BindReferenceTo` omits a cref's signature if the new sname alone resolves, otherwise
`DocCommentBlock.GetSignatureText` uses long type spellings. Renaming the next overload in a batch
then left the first cref ambiguous (CS0419): in Compze.DbPool and Compze.Threading on 2026-12-20.
`Renames.MethodCrefs` captures the C# cref references to every method in `RenameDataModel.AllRenames`
before the rename, under each form `ExtensionBlockMember.FormsOf` gives. For each comment token
holding one written with a parameter list, it restores the original token with only those
identifiers changed inside the PSI transaction. A token whose crefs have no parameter list stays as
ReSharper binds it, which adds one only where the new sname is overloaded. See
`Refactoring.When_a_batch_renames_overloads_that_crefs_name_with_a_parameter_list`.

### C# 14 extension methods

ReSharper resolves a cref such as `PrintExtensions.Mount(Print)` to the generated static method,
which `Renames.MethodCrefs` covers as well.

Named arguments in extension and static calls both resolve to the generated method's parameter.
`ExtensionMethodArguments.Include` finds it by shared declaration, searches its references with
`ReferenceSearch.Find` and adds the named arguments to the source parameter's rename.
ReSharper checks each binding against the source parameter and reports a conflict.
`ExtensionMethodArguments.BindsToRenamedParameter` discounts that conflict only at the exact
argument that resolves back to the same declaration through the same generated method.
See `Refactoring.When_renaming_extension_members`.

### C# range variables in queries

Rider uses an inline rename. Its search and the headless workflow's search both found all six uses of a
`let` variable in the sandbox. The headless workflow stored them under the generated anonymous type property,
leaving none under the range variable. `Renames.QueryRangeVariableUsages` reads the references under
`IQueryRangeVariable.RelatedDeclaredElements` before the declaration changes, preserves projected snames,
copies the new identifier and checks that every use resolves back to the declaration inside the transaction.
`Refactoring.When_renaming_a_query_range_variable` exercises `from`, `let`, `join`, `join … into` and a continuation.

### Anonymous type properties

`Psi.IAnonymousTypeProperty` has no source file. `RenameSymbolTool.Rename` uses the caller's
file for the compilation context and lets ReSharper's `Rename.CSharpAnonymousTypePropertyRenamesFactory`
rename declarations and reads of the same anonymous type. At the final identifier in
`new { file.Name }`, `RenameRequest.TargetAt` selects the projected property for both single
renames and batch items. The rename writes an explicit sname and keeps the expression.
Navigation still follows the expression. See `Refactoring.When_renaming_an_anonymous_type_property`.

### Hiding an inherited protected member

Rider's `NewTypeMemberConflictSearcher` gives the dialog a warning. In the sandbox its text
even had the declarations backwards, saying `Instrument.Measure` would hide `MeasuringStick.Measure`.
`CSharpReferenceBindingUtil.SafeQualifierCast` uses `base` for the immediate parent and can
cast `this` to a more distant ancestor. That cast fails CS1540, illegal protected access.
`Renames.HiddenProtectedMembers` checks the declarations in the hierarchy conflict against
`ITypeMember.GetHiddenMembers` and makes hiding a protected member an error. When explicitly
applied, it follows the transaction's rollback changes to identify new casts. It replaces casts
of `this` with `base` only if dispatch and the resolved member are preserved. Otherwise the rename
rolls back. See `Refactoring.When_a_rename_hides_a_protected_member`.

### Renaming projected tuple elements

Rider's `RenameTupleComponentWorkflow` can replace a complete return type. The next batch
target can lose its marker even when the edit is the same length. `TargetTracking.TupleLabelSite`
finds a sibling by its ordinal and sname within the same declaration before commit.
When the label itself changes from the current item's old sname to its new one, remember
the new position and the item number. A field's rename can reach a method's return type
through a generic call and `TaskAwaiter.GetResult`. `BatchRenameTarget.AlreadyRenamed`
credits the earlier item only for the same requested label and the whole text verified
on disk. See `Refactoring.When_a_batch_renames_a_tuple_field_and_the_method_that_supplies_it`.

On 2026-12-20 the sandbox's unmodified workflow left a `Select` lambda's labels behind when
renaming elements of the return type of a collection spread. C# allows those different labels.
At a usage in `Where` the workflow reported success and changed nothing. At a usage after
`ToList` it wrote out a nullable list type in place of `var` and left the literal alone.
`Renames.ProjectedTuple` follows a resolved `Enumerable` chain to its selector. For an inferred
sequence it starts at the literal and lets `RenameTupleComponentContext.FixStateAfterChange`
update the affected usages. For a declared return type it updates the corresponding explicit
label after the workflow. A rename changing no source file now says so instead of reporting
success. See `Refactoring.When_renaming_projected_tuple_elements`.

### Inferred tuple labels

Before a rename, `ImplicitlyNamedTupleElement.KeepsInferredName` checks for duplicate labels and
asks `CSharpExpressionUtil.GetTargetType` which labels survive conversion. ReSharper writes a label
even where the tuples in `new[]` disagree and the common type drops it. Keeping that label causes
CS8123, an ignored tuple label. Even where the tuple type keeps a label, a comparison or a
positional read needs none. `ImplicitlyNamedTupleElement.KeepOnlyIfRead` finds the old label's
readers in the containing member, removes the label inserted by Rider and restores it only if
a reader loses its binding. Existing explicit labels stay. See
`Refactoring.When_renaming_a_field_that_names_tuple_elements`.

### New errors in edited files

`FileErrors.SourceErrors` is the PSI walk shared with `get_file_errors`. It includes syntax,
resolve and access errors, a protected call through a cast of `this` among them. It cannot
replace a build. Warnings such as ignored tuple labels are outside its scope.

ReSharper reports a cref with no signature that matches several overloads as an unresolved
doc reference with several candidates. `FileReport.ErrorsAndCrefWarnings` includes ambiguous
and unresolved C# crefs in the edit comparison. A whole comment token may change, so
`DiagnosticEntry.ComparisonKey` compares the individual cref. These remain warnings in
`get_file_errors` and stay out of its errors-only check of changed files.

`FileErrors.ErrorsOfEdit` listens for the first physical tree or document change on Rider's
main thread. A Roslyn fix can edit the document directly. Commit the documents before reading
the resulting trees, or the check still sees the old code. Follow each error's offset through
document changes. Where Rider replaces the range itself, compare by message and node text,
counting repeats separately. Identical errors inside a replacement can cancel out. Report up to ten
new errors or cref warnings by file, line and column. The one-second budget counts the checks before and after
the edit together, checked between files and tree nodes. Each batch item has its own check.
An interrupted check warns that results may be missing. Object answers keep warnings in
`notes`. See `Refactoring.When_an_edit_introduces_errors` and
`Refactoring.When_a_batch_leaves_an_unresolved_call`.

On 2026-12-20 the sandbox ran `Refactoring.When_a_batch_renames_a_field_used_across_partial_files`.
The 43 edits took 10,085.4 ms over two calls (42 and one retry). The `errorCheck` step inside
`work` took 342.1 ms in total, 7.2 ms median, 8.9 ms at the 90th percentile and 24.8 ms maximum.
These are main-thread checks measured in the sandbox's `calls.jsonl`, rounded to 0.1 ms per item.

### Unresolved usages after a rename

`UsagesLeftBehind` checks the old sname in the committed code after the rename, or the original code for a
preview, including a namespace's prediction. A member of an unresolved type may have no resolve error and
still have no declared element. A reference resolving to another overload or another symbol is left out.
The WARNING gives up to ten distinct lines to check by hand. It says if the search stopped at its time
budget of one second, checked between files and whole-word matches on Rider's main thread.

`OldName` narrows the search by ReSharper's word index, as for implicit tuple elements and crefs.
`CrefsLeftBehind` checks doc comments separately and only walks a file's tree when the text has a matching cref.

### A file that several sprojs hold

Compze's sprojs hold their documentation examples as `None` items, and its website compiles them through links. Rider
parses a `None` item too, but `IPsiSourceFileProperties.ProvidesCodeModel` is false for it: nothing it declares
resolves. `PsiHelpers.ResolveFile` takes the source file that provides the code model among the project items at a
path. Until 2026-12-20 it took the first, so a rename at a position in such a file refused with CanNotBeRenamed, and
so did a batch rename by name, whose `RenameSite` finds its target again by path.

Rider's backend keeps a document for each project item at a path, which `SharedDocumentsSynchronizer` keeps equal
after each transaction. A rename there changed the declaration in both documents and the call only in the compiled
one. Rider then copied one text over the other and asked in a modal message box on its main thread whether to open
the file: the sandbox hung on it, and the private Rider's save reported the other documents as missing the edit.
`EditTransaction` calls `Disk.DocumentsOfOneFile.Align` before it commits, which gives every document changed at one
path the compiled one's text. See `Refactoring.When_renaming_in_a_file_only_another_sproj_compiles`. A file that no
sproj compiles, such as a `dotnet run --file` program, stays out of reach (backlog).

### Decompiled sources
`DecompiledSource` calls `IMetadataTranslator.TranslateTopLevelTypeElement` with the user's `TranslatorOptions`.
Method bodies only when `DecompilerSettings.DecompilerLegalNoticeAccepted` is set; otherwise a metadata view.
Never show the notice from a tool (it is a modal `MessageBox`).

### Small API traps
- `StringBuilder.AppendLine` and Newtonsoft's `ToString(Formatting.Indented)` end lines with `Environment.NewLine`, a
  carriage return and a line feed on Windows. Answers end their lines with a line feed alone: `.Append('\n')`, and
  `JsonOf.Indented` for indented JSON. `When_every_tool_that_changes_nothing_answers` checks it.
- `IPsiSourceFile.PsiModule` is a property; there is no `GetPsiModule()` extension for it.
- `psiFile.Descendants().OfType<T>()` returns a struct enumerator, not `IEnumerable<T>`: `foreach` it, no LINQ.

### Daemon API

After a reload, `SolutionAnalysisConfiguration.Completed` and even
`SolutionAnalysisManager.IsFileUpToDate` can both be true for a caller whose access rights have
changed. Rider can coalesce a file's removal and addition when its timestamp stayed the same.
Completion covers the files the daemon queued. `CollectInspectionResults.RunGlobalInspections`
then reads the saved issues. Its `GLOBAL_WARNINGS` pass doesn't run the access checks.

`Tools.SolutionInspection` requests fresh analysis of each inspected file that participates in
solution-wide analysis, once per file version and load in this tools build. On Rider's main
thread, `SolutionAnalysisService.ReanalyzeFile` marks it new. `ISolutionHost.GetTotalReloadsTime`
distinguishes loads, including reloads requested outside Royder. Wait up to two seconds and at
most a quarter of the remaining inspection budget. Check completion and each file again before
using the results. Otherwise inspect locally. An interrupted inspection identifies files to check
with `get_diagnostics`. A reload during inspection invalidates its answer.

On 2026-12-20 the sandbox held back the daemon while it reloaded `Shapes.csproj`, then reported
the analysis cycle complete. The cached inspection had zero errors in `PictureFrame.cs` and both
status checks said it was current. See
`Inspections.When_a_derived_type_calls_private_protected_methods_in_a_friend_assembly`.

`get_diagnostics`, `inspect_code` and `get_file_errors` explain an access failure when Rider sees no
`InternalsVisibleTo` from the declaring module to the caller. `MissingFriendGrant.For` checks the resolved
member's access rights and Rider's view of the grant. The note identifies the reference and asks for a build
check before acting on the errors, which can include unresolved calls further down the same expression.
The errors stay in the counts because the grant may really be missing.

On 2026-12-20 both the sandbox and standalone ReSharper accepted `internal` and `private protected` calls
from a derived type in a friend assembly. Hiding the grant from the design-time build reproduced both
access failures and the follow-on error while the C# build stayed clean. The sandbox gave the same errors
with a design-time DLL lacking the grant. Reloading only the caller kept them. The original Cloyt checkout
was gone, so which reference Rider saw there is unknown. See
`Inspections.When_a_derived_type_calls_private_protected_methods_in_a_friend_assembly`.

`get_diagnostics` and `inspect_code` share `InspectionIssue.At`. Before counting a CS8714 nullability warning on an
extension call, `CompiledExtensionConstraints.OnlyTheStaticMethodRequiresNotNull` compares the reported type
parameter on the generated static method and on the C# 14 extension declaration. ReSharper 2026.3 checks the
former. The compiler checks the latter, which can accept a nullable type argument. Keep the warning for direct
static calls or when the difference cannot be established. The specification
`Inspections.When_a_compiled_extension_accepts_a_nullable_type_argument` uses `Glazes.dll`, built with the
specifications and referenced as a DLL in `Shapes.Web.csproj`.

`IDaemon` has no public "get current highlightings" API. For file errors, walk the PSI tree:
- `IErrorElement` nodes for syntax errors
- `reference.Resolve().ResolveErrorType` for unresolved references
`ResolveErrorType` is in `JetBrains.ReSharper.Psi.Resolve`.

## File Map

```
CLAUDE.md                              # this file
README.md                              # user-facing docs
.editorconfig                          # code style, as in Deskmancer and Compze: 3-space indents, no default modifiers; the rules off, and those off until fixed
Directory.Build.props                  # every sproj at the strictest analysis level, latest-all (see "Warnings")
Directory.Build.targets                # each compile's warnings kept beside its assembly, for the `warnings` count
CHANGELOG.md                           # change notes, Keep a Changelog: the Marketplace's and the GitHub Release's
.github/workflows/                     # build.yml on every push; release.yml on a v* tag: sign, release, publish
rider-plugin/build.gradle.kts          # the build: compileDotNet + prepareSandbox put the .NET part beside the jar
ReSharperMcp.sln                       # solution file (its new name waits: backlog, "The rename to Royder")
rider-plugin/META-INF/plugin.xml       # IntelliJ plugin descriptor
dev_docs/swappable-tools.md            # the host/tools split: how swapping works, the rules for tools code
src/DotNetAnalysisAndRefactoringMcp/   # THE HOST: what Rider loads; a change here needs a Rider restart
  DotNetAnalysisAndRefactoringMcp.csproj  # targets net472, refs JetBrains.ReSharper.SDK 2026.3.0
  McpShellComponent.cs                 # ShellComponent — binds a port, owns the HTTP server; watchdog, peer takeover
  McpServerComponent.cs                # SolutionComponent — holds what of a solution outlives a tools build
  ZoneMarker.cs                        # The zone the host's components need: none in Rider's lightweight backend
  McpHttpServer.cs                     # HttpListener, event streams, registrations; hands each request to the tools
  PeerRegistration.cs                  # A peer's solution registered with the primary: its port, its tools as JSON
  SolutionRoot.cs                      # Where relative paths start: solution directory and the work tree above it
  RoyderFolder.cs                      # %LOCALAPPDATA%\Royder: what Royder keeps, the primary's settings among it (see "Royder's folders")
  DaemonHighlightingCollector.cs       # Runs the daemon on a file; in the host because ReSharper keeps its type
  Threading/                           # IThreadShared: state shared between threads, reached only inside its lock; the one raw lock
  Swapping/
    SwappableTools.cs                  # ShellComponent — which tools build is served; swaps; checks freed
    LoadedToolsBuild.cs                # One build in its own load context; counts calls; ToolsLease
    ToolsBuildFolder.cs                # A folder of builds: the newest one for this host
    CollectibleLoadContext.cs          # AssemblyLoadContext through reflection (net472 has none)
  Disk/
    DiskChanges.cs                     # FileSystemWatcher: source files changed since last taken
    DiskSyncState.cs                   # Paths awaiting a first check, stale files, absent files and deletions Rider still lists
  Tools/                               # what the tools implement, and the host's helpers for calls
    IMcpToolsEntryPoint.cs             # The way into a tools build: answers a request, the health, registers with the primary
    IMcpServer.cs                      # The server as one request sees it: registrations, and what only the host can do
    IMcpSolution.cs                    # An open solution as one request sees it: what of it outlives a tools build
    ToolFailure.cs                     # One-line crash text
src/DotNetAnalysisAndRefactoringMcp.Tools/  # THE TOOLS: swapped in between calls; same namespaces as before the split
  McpToolExecution.cs                  # Interruptible PSI reads, main-thread work, and whether it has begun (an edit before it is cancellable)
  Indexing.cs                          # ReSharper's indexing of a solution: whether it runs, a wait until it's done
  ModuleReferences.cs                  # ReSharper's references between the solution's modules, computed in a read before a refactoring needs them
  CorruptedCaches.cs                   # Whether Rider's caches of a solution are corrupted, which /health, every answer and inspect_code say
  JsonOf.cs                            # JSON of the tools' objects without Newtonsoft's type caches, [JsonProperty] names
  Protocol/
    JsonRpc.cs                         # JSON-RPC request/response/error types, read and answered
    McpTypes.cs                        # MCP types: InitializeResult, ToolDefinition, etc.
  Serving/
    McpRequest.cs                      # One JSON-RPC request and its answer, by method
    ToolList.cs                        # tools/list: the solutions' tools with solutionName, after list_solutions
    OpenSolutions.cs                   # The solutions a call is routed to; list_solutions; /health
    OpenSolution.cs                    # One solution, by name, path segment or the files it holds
    LocalSolution.cs                   # One of this Rider's: its tools answer the call
    PeerSolution.cs                    # One of a peer's: the call is forwarded to the peer
    PrimaryServer.cs                   # A peer registering its solutions with the primary
    OtherMcpServer.cs                  # Another Rider's MCP server, reached at its port
  PsiHelpers.cs                        # Shared: file lookup, name/position resolution, suggestions, snippets
  SymbolName.cs                        # Parses "Ns.Type.Member<T>(...)" as agents write it
  CompilationContexts.cs               # Ambient CompilationContextCookie of an element's own file
  NamespaceFolders.cs                  # The directory of a namespace's files in a project, by the folders' expected namespaces
  SkippedElements.cs                   # Per-element guard for walks + the "skipped N elements" line
  McpInstructions.cs                   # The initialize response's guide, shared with the primary: which tool replaces which text lookup, under Codex's 250 characters
  Severities.cs                        # "error"/"warning"/... to and from ReSharper's Severity, and their order
  SuperMembers.cs                      # The members a member overrides/implements: what find_usages and call hierarchy follow
  ReferenceSearch.cs                   # A member's references, searched in the files of the sprojs that can see it, as Rider's Find Usages does: an indexer has no word to narrow by
  HandlerCallsInInterpolatedStrings.cs # An interpolated string handler's calls for each $"…" converted to it, which the word index hides from ReferenceSearch
  DeclarationSite.cs                   # Where a declaration is: the file, line and column of its name (not its doc comment)
  GeneratedFile.cs                     # A source generator's file, which has no path, as the answers name it: [generated by Gen] Swatch.g.cs
  DeclarationSource.cs                 # A declaration's whole lines, numbered, under its name, file and lines (get_symbol_source); from after its doc comment (go_to_definition)
  DecompiledSource.cs                  # ReSharper decompiler / metadata view for compiled types
  Signature.cs                         # A declared element's one-line signature, as every tool writes it: method Mix(first:string) : string
  CallTrees/                           # get_call_hierarchy's trees (ICallTree); get_reachable_source is to build on the outgoing one
    OutgoingCallTree.cs                # The calls: depth, node budget, repetitions, overriders; its text outline and JSON
    IncomingCallTree.cs                # The callers, each with its call sites' lines; through super members; same outline
    Callee.cs                          # What a call runs: a function, or a property's accessors; its name, place, code
    Caller.cs                          # The code a call is written in: a callee's, or an initializer's, which isn't followed
    CallSite.cs                        # Where a caller calls: the line, as find_usages shows it; through what; as a delegate
    CallsInCode.cs                     # The calls written in a callee's code, and the call a found reference makes
    CodeThatCalls.cs                   # The callers of a callee, by ReSharper's reference search, with their call sites
    CallScope.cs                       # The code followed: the solution's, narrowed to namespaces, widened to assemblies
    CallsNotShown.cs                   # The calls left out, by assembly, for the answer's last line
  TypeHierarchies/                     # get_type_hierarchy's trees: Supertypes, Subtypes; TypeHierarchy writes the outline
  FileErrors/                          # SourceErrors collects a FileReport for get_file_errors and ErrorsOfEdit
  Renames/                             # rename_symbol's parts: Rider's Rename run with no dialog, and its answer
    IHeadlessRename.cs                 # One of Rider's renames with no dialog, in rename_symbol's steps: find, rename, conflicts, files
    HeadlessRenameWorkflow.cs          # ReSharper's RenameWorkflow set up as its dialog would: renames, code, conflicts, files
    ParameterHierarchy.cs              # The parameter at one position across members and the compiled members that keep it
    ExtensionMethodArguments.cs        # Named arguments bound to the generated method's parameter
    MethodCrefs.cs                     # Crefs to the renamed methods written with a parameter list, kept as their authors spelled them
    SiblingLambdaParameters.cs         # Duplicate parameter conflicts between lambdas with disjoint scopes
    QueryRangeVariableUsages.cs        # Usages that resolve to generated query parameters and anonymous type properties
    HeadlessNamespaceRename.cs         # Rider's Rename Namespace with no dialog: declarations, nested namespaces, usings; never rolled back
    HeadlessTupleElementRename.cs      # Rider's rename of a named tuple element, from a reference to it at the caller's position
    CrefsLeftBehind.cs                 # The crefs a rename left with the old name, which no reference resolves to code
    OldName.cs                         # Files with the old sname by the word index and whole-word occurrences in their text
    UsagesLeftBehind.cs                # Unresolved references to check by hand after a rename or in a preview
    ImplicitlyNamedTupleElements.cs    # Tuple elements C# names after what a rename renames: the old name Rider writes out, taken out where C# named none
    ImplicitlyNamedTupleElement.cs     # One such element, (Freezing, Boiling)'s first: whether C# names it, whether the rename wrote its name
    RenameRequest.cs                   # What the call asks: the symbol, the new name, dry run, despite conflicts
    RenameConflicts.cs                 # The conflicts ReSharper reported, a line each, and whether one is an error
    PredictedFiles.cs                  # The files a rename would change, predicted without running it: a namespace's preview
    RenameOutcome.cs                   # What a rename reported and changed: its answer, renamed, previewed or refused
    RenamedFile.cs                     # A file a rename renamed with its type: from, to, and its line in the answer
    FileNotRenamed.cs                  # A file named after a renamed type that Rider refused to rename with it
    FilesNamedAfterTheRenamedTypes.cs  # The files named after the renamed types: those renamed, and those refused
    Batches/                           # rename_symbol's renames: a batch of renames, each run as a call of its own
      RenameBatch.cs                   # A renames batch: its targets resolved at once, then each rename as a call of its own
      PreparedRename.cs                # A batch item's refactoring and its save, its answer kept when a later step fails
      BatchRenameTarget.cs             # A symbol a batch resolved before its first rename, its item, and its tracker
      BatchRenameTargets.cs            # Follows the batch's targets across document commits and file moves
      TargetTracking/                  # How a batch finds a target again after its earlier renames (ITargetTracker)
        RenameSite.cs                  # A source range that follows edits, Rider's reparsing and file renames
        SiteTracker.cs                 # A tracker that follows a RenameSite, and finds its target there
        DeclarationNameTracker.cs      # By the name in its declaration
        PositionalPropertyTracker.cs   # A positional record's property, by the name of the parameter that declares it
        CaretTracker.cs                # By the caret the caller gave, which a named tuple element's rename needs
        ElementPointerTracker.cs       # By ReSharper's pointer, for a target with no declaration or caret to track
  Disk/
    Restores/                          # ProjectModelSync checks MSBuild and NuGet inputs and waits for Rider's reload
    GitChanges.cs                      # Files changed since a git ref (for get_file_errors changedSince)
    DiskSync.cs                        # Reconcile + rescan + wait until Rider's copy matches disk, before every call
    Reconciliation.cs                  # Rider's copy of documents brought back in line with disk, Rider's own way
    CacheRepairs.cs                    # ReSharper's caches of files rebuilt from their documents, as its PsiCachesRepairService does
    DiskText.cs                        # Whether a file on disk holds a document's text (line endings, BOM aside)
    UnsavedDocuments.cs                # An edit's documents saved before the answer: through Rider's frontend, waited for
    DocumentsOfAnEdit.cs               # The documents unsaved as an edit begins, and a record of those it changes, with their texts
    DocumentsChangedInTransactions.cs  # That record: the documents changed in document transactions, whichever files; apply_quick_fix's and apply_suggestions' changed files too
    ProjectFilesAddedAndRemoved.cs     # A record of the files the project model takes in or lets go of, as a Roslyn fix that adds or removes a document makes it
    FilesOfAFix.cs                     # Both records over a quick-fix: the files it changed, added and removed, as apply_quick_fix answers and apply_suggestions counts them
    FileSave.cs                        # Rider's save of an edit's text to a file, looked at on disk (FileSaveState): done, writing, not begun, another text
    SafeWrite.cs                       # IntelliJ's safe write, by which the frontend saves a file: name~ beside it, the file empty until written
    DocumentEdit.cs                    # The text before the first change and after the last, for a failed write
    DocumentsOfOneFile.cs              # A file's documents, one per sproj item, given one text before an edit commits
    FailedWrite.cs                     # Recovery by replacement on disk when the original text still matches
    DocumentNotSaved.cs                # A file still missing the edit after recovery, and why
    FileNotTheEditsResult.cs           # One that, saved, doesn't hold the edit's result: the edit landed at old offsets
    SavedEdit.cs                       # What became of an edit's files once saved: the two above, or the failure below
    FailureAfterTheEdit.cs             # A failure in saving or moving an edit's files, after Rider applied it: a WARNING with its result
    FileMoves.cs                       # Files an edit moves, moved on disk after the save; FileMove.cs is one of them
    Rescans.cs                         # Rider's frontend asked to rescan paths (FileSystemModel.RefreshPaths): answered or unanswered
  ToolCallRecords/                     # How long each call took, step by step (see "Call records" above)
    ToolCallRecord.cs                  # One call's record: its steps timed, whether it was an error; a batch's edits' own records
    ToolCallStep.cs                    # The steps a call runs, in order: expand, disk sync, indexing, work, save, file moves
    ToolCallRecordFile.cs              # The JSON-lines file every Rider of one Royder appends to: held alone per line, rotated at 10 MB
  Tools/
    ToolsEntryPoint.cs                 # Answers the host's requests; the host knows it by name
    McpTools.cs                        # The tools a solution is served with, created anew for every request
    FileArguments.cs                   # filePath / filePaths / symbols[].filePath / renames[].filePath of a call
    ToolCall.cs                        # One call's flow: disk sync, stale-file refusal, dispatch by kind, timeout, notes
    EditCall.cs                        # A call that edits files, not a dry run: where its edit may land; the _meta keys. Compiled into the primary
    CallersDeadline.cs                 # How long the caller waits, from the call's _meta: an edit not begun by then is cancelled. Compiled into the primary
    UnfinishedEdit.cs                  # An edit's call ending before its edit: cancelled before it began, or still being applied
    ReadinessForAnEdit.cs              # What a refactoring waits for before it begins on the main thread: module references, the frontend, indexing
    IMcpTool.cs                        # Tool interface: Name, Description, InputSchema, Execute
    IMcpWriteTool.cs                   # Marker interface for write tools (write lock + PsiTransaction)
    IMcpMainThreadTool.cs              # Marker: main thread, read lock, as Rider runs a refactoring
    IMcpEditTool.cs                    # Markers: edits source files (stale guard); a batch of edits; expands arguments
    EditWithFileMoves.cs               # An edit whose answer depends on the files moved after the save
    IMcpAsyncTool.cs                   # Read phase, then mutation phase, no lock held in between
    IMcpAlwaysLoadedTool.cs            # Marker: Claude Code loads the tool at a session's start (_meta anthropic/alwaysLoad)
    EditTransaction.cs                 # An edit tool's PSI transaction: committed, or rolled back and its files parsed anew
    ToolBatch.cs                       # Batch runner with per-item isolation; ToolText
    BatchTimeBudget.cs                 # How long a batch of edits goes on starting edits: until 15 s before the caller's deadline, less its slowest edit
    FindUsagesTool.cs                  # find_usages — IFinder.FindReferences()
    GetSymbolInfoTool.cs               # get_symbol_info — detailed symbol metadata
    DocComment.cs                      # A declared element's doc comment: its summary and remarks as text (DocCommentText), doc: lines
    MemberListing.cs                   # A type's members as declared: no accessors, no generated members, extension blocks
    Json/                              # The JSON form, format: "json": JsonFormat, JsonNaming (kinds, bare names), the shapes
    FindImplementationsTool.cs         # find_implementations — FindInheritors/FindImplementingMembers
    Implementation.cs                  # One implementation it lists: direct, via, indirect; its line and its own summary
    ImplementationListing.cs           # What it found for one type or member: the implementations, maxResults, skipped; the text
    GetFileErrorsTool.cs               # get_file_errors — PSI tree walk for errors
    SearchSymbolTool.cs                # search_symbol — substring search across declarations
    GoToDefinitionTool.cs              # go_to_definition — navigate to symbol declaration
    GetSolutionStructureTool.cs        # get_solution_structure — projects, TFMs, references
    BrowseNamespaceTool.cs             # browse_namespace — namespace hierarchy exploration
    ListSymbolsInFileTool.cs           # list_symbols_in_file — all declarations in a file
    FixUsingsTool.cs                   # fix_usings — add missing C# using directives
    FlowTool.cs                        # flow — control-flow summary with branch/loop/call inlining
    FormatFileTool.cs                  # format_file — CodeCleanupRunner (self-transacting write tool)
    GetSymbolSourceTool.cs             # get_symbol_source — full declaration source text
    GetCallHierarchyTool.cs            # get_call_hierarchy — incoming/outgoing call tree
    GetTypeHierarchyTool.cs            # get_type_hierarchy — supertype/subtype tree
    GetDiagnosticsTool.cs              # get_diagnostics — daemon inspections with quick-fix availability
    InspectCodeTool.cs                 # inspect_code — Inspect Code's engine over a scope, local or with SWEA's results
    SolutionInspection.cs              # Fresh solution-wide analysis after a reload or file change
    ListQuickFixesTool.cs              # list_quick_fixes — bulb actions at a position
    CompleteAtTool.cs                  # complete_at — code completion suggestions (main-thread dispatch)
    RenameSymbolTool.cs                # rename_symbol — semantic solution-wide rename (self-transacting write)
    MoveTypeToNamespaceTool.cs         # move_type_to_namespace — Move to Another Namespace, checked, extension usings, file moved
    GenerateMembersTool.cs             # generate_members — generate type members (write)
    ApplyQuickFixTool.cs               # apply_quick_fix — apply a bulb action (self-transacting write)
    ApplySuggestionsTool.cs            # apply_suggestions — file-wide scoped quick-fixes by inspection id
    ReloadProjectsTool.cs              # reload_projects — ISolutionHost.ReloadProjectsAsync, waited for via LoadEvents
tools/                                 # development tools: the sandbox Rider, deploying (see .claude/rules)
  DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment/ToolCallRecords/  # the call records read, and summed per tool (ToolCallTimings)
  DotNetAnalysisAndRefactoringMcp.DevelopmentTools/CallsCommand.cs        # the `calls` command, which prints that summary
  DotNetAnalysisAndRefactoringMcp.DevelopmentEnvironment/Warnings/        # the warnings in every sproj after a build, up-to-date ones included
  DotNetAnalysisAndRefactoringMcp.DevelopmentTools/WarningsCommand.cs     # the `warnings` command, and everyday deploy's refusal of any
src/Royder.Primary/                    # the standalone primary: dev_docs/headless-royder/standalone-primary.md
tools/Test-RoyderPrimaryWithoutRider.ps1  # the primary's checks that need no Rider, which every primary package runs first
tools/RoyderFolders.ps1                # Royder's folders for the install scripts: the installed settings, the sign-in task's temporary folder
tools/Move-RoyderOutOfItsOldFolder.ps1 # the move out of %LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp, which the primary's update runs
tests/Royder.Primary.Specifications/   # the primary wired as it serves, with stand-ins for the Riders (Harness/): no Rider, seconds
tests/headless/                        # the primary run as a process: with stand-ins for Rider, or with a Rider, by hand
tests/DotNetAnalysisAndRefactoringMcp.Specifications/  # the tools checked in the sandbox Rider; each run's steps timed in the sandbox's specification-runs.log
tests/DotNetAnalysisAndRefactoringMcp.FixtureSolution/  # the solution the specifications open there, small on purpose; its copy is a git repository of one commit, restored with git each run
tests/DotNetAnalysisAndRefactoringMcp.FixtureSourceGenerator/  # its Shapes project's source generator, built with the specifications, put in each copy
tests/DotNetAnalysisAndRefactoringMcp.FixtureAnalyzer/  # its Shapes.Drawing project's Roslyn analyzer, and in .CodeFixes its quick-fixes, which add and remove files; put in each copy too
```

## Building & Installing

The sandbox specifications, `sandbox install`, `sandbox run` and a first `sandbox start` build before taking the turn.
Installation, opening the solution and the run itself stay inside it. `everyday deploy` needs no sandbox turn.
The development tools share Gradle's frontend jar across checkouts under `Royder/frontend` in the aigents' shared
temporary folder (`CLOYT_AIGENTS_TEMP`, otherwise the process's temporary folder). `Plugin.FrontendBuild` checks the
Rider build, Gradle inputs, Kotlin sources and resources before reuse. A cold `composedJar` alone took 156.8 s on
2026-12-20. A second checkout with the same inputs reused the jar in under 2 ms. `CHANGELOG.md` isn't among them,
though Gradle renders the change notes from it: every branch adds an Unreleased entry, which cost a 249 s build, and a
development jar's notes matter to nothing. A shared jar can carry another checkout's notes.

`cd rider-plugin && ./gradlew buildPlugin` builds the plugin zip, .NET part included. On Magnus's machine, use the
development tools to install and deploy (see `.claude/rules/02-universal-local/developing-the-plugin.md`): they test
in the sandbox Rider and deploy tools builds that take effect without a restart.

Installing into a running Rider: move the old files aside or delete them first, never copy over them in place. A
running backend has the DLL mapped, and copying over it corrupted the mapped image and crashed the backend ("Bad IL
range" on a watcher thread).

Override port: `DOTNET_ANALYSIS_AND_REFACTORING_MCP_PORT=9999`

### Warnings: the strictest analysis level, and none reaches the everyday Riders

Magnus's strategy for every fproj (2026-12-08, topic af736f0aad084f69a4f84bfacd553e37): the strictest analysis level,
zero warnings, careful review of every suppression on a line or a file, and extremely careful thought about any global
or sproj-wide one. So every sproj of the solution builds at `latest-all` (`Directory.Build.props`), the fixture
solution and the experiments aside, and no warning is an error: work in progress builds and runs with warnings.
`everyday deploy` and `New-RoyderPrimaryPackage.ps1` refuse any, as the development tools' `warnings` counts them, with
each sproj's last compile's warnings for the sprojs a build found up to date (`Directory.Build.targets`,
`DevelopmentEnvironment/Warnings`). Before merging a branch into `main`, run `warnings`.

`.editorconfig` records the rules Magnus decided against and the reasons. All temporary exceptions there are gone,
including the host's (`dev_docs/backlog.md`, "Warnings"). Keep a local exception scoped to the code that needs it and
explain it with a `//review:` comment. Neither the analyzers nor the doc file change the host's bytes, its identity.

### Checking the standalone primary

`tools/Test-RoyderPrimaryWithoutRider.ps1` runs the primary's checks that need no Rider, in about 30 seconds: its
specifications, `tests/Royder.Primary.Specifications`, and the headless checks with stand-ins for Rider,
`verify_cold_discovery.py`, `verify_answer_deadline.py`, `verify_record_replacement.ps1` and `verify_profile_lock.ps1`. `New-RoyderPrimaryPackage.ps1`
runs it before it packages, and packages nothing when one fails. The specifications wire the primary as `Program.cs`
does, with `PrimaryServices.AddPrimary`, and replace only what can't run in a test: the desktop Riders are a stand-in
HTTP server at the port the settings name, and the private Rider is a stand-in `IPrivateRider` that serves each open
solution from a stand-in backend server at a port of its own. The primary holds the base port the settings name, as it
serves. They specify the primary through `PrimaryRequests`, its answers to calls and its health, resolved from
its container: a specification reaches the primary that way, never through visibility widened for it. The checks that
need a Rider, such as
`verify_on_demand.py`, are run by hand: `dev_docs/headless-royder/standalone-primary.md`'s Verification says when.

## Publishing

Released as the .NET Terminal Symbol Linker is: `pluginVersion` in `rider-plugin/gradle.properties`, the version's
section in `CHANGELOG.md`, then a `v<version>` tag, which `.github/workflows/release.yml` builds, signs, releases on
GitHub and publishes to the Marketplace. Publishing needs Magnus's word.

Before tagging, check the Unreleased section against git: `git log` and `git diff` since the last tag. An entry is
written when its change lands and later commits can change what it says, so correct those, and add what has no entry.
Two entries were wrong by the time of the backfill on 2026-11-26. The repository's secrets hold the signing
certificate and the Marketplace token; `MARKETPLACE_ID` in `release.yml` is the plugin's Marketplace id, which its
first upload, by hand, gave it.

## Testing

```bash
# Initialize handshake
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"capabilities":{}}}'

# List tools
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}'

# Find usages
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"find_usages","arguments":{"filePath":"/path/to/File.cs","line":10,"column":18}}}'

# Get symbol info
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"get_symbol_info","arguments":{"filePath":"/path/to/File.cs","line":10,"column":18}}}'

# Find implementations
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"find_implementations","arguments":{"filePath":"/path/to/IFoo.cs","line":5,"column":18}}}'

# Get file errors
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"get_file_errors","arguments":{"filePath":"/path/to/File.cs"}}}'

# Search symbols by name
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"search_symbol","arguments":{"query":"Player","maxResults":10}}}'

# Go to definition (by name)
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":8,"method":"tools/call","params":{"name":"go_to_definition","arguments":{"symbolName":"MyClass"}}}'

# Find usages by symbol name (no need for file:line:col)
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":9,"method":"tools/call","params":{"name":"find_usages","arguments":{"symbolName":"IConnection"}}}'

# Find implementations by symbol name
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":10,"method":"tools/call","params":{"name":"find_implementations","arguments":{"symbolName":"IConnection"}}}'

# List open solutions (multi-solution support)
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":11,"method":"tools/call","params":{"name":"list_solutions","arguments":{}}}'

# Target a specific solution (when multiple are open)
curl -s http://127.0.0.1:23751/ -X POST -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","id":12,"method":"tools/call","params":{"name":"search_symbol","arguments":{"query":"Player","maxResults":10,"solutionName":"MyProject"}}}'
```

## Next Steps / Ideas

- SSE support for streaming results on large solutions
- NuGet packaging / JetBrains Marketplace distribution
- GitHub CI with release artifacts
- Proper Rider plugin with settings UI (port config, enable/disable)
