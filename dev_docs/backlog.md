# Backlog: what the plugin should do better

What Claude found the plugin lacking, or would build next, most valuable first. Sessions in other projects add what
they run into here (see the user-level rule that the dotnet-analysis-and-refactoring MCP is a development tool you own). An item that is done goes from the list.

## First: every tool's answer, as an agent reads it

Magnus, 2026-11-20: first in the backlog.
`get_symbol_source` and `get_call_hierarchy` answer in pretty-printed JSON where text would serve an agent better:
source in an escaped string, each file's full path repeated at every node, an empty `"children": []` at every leaf. That costs tokens and makes the answer harder to read. Other tools may do the
same; only these two were checked. Wanted: go through every tool's answer as an agent reads it, and for each that
answers in JSON where text would serve better, a text form, with the JSON on `format: "json"` where a program reads it.
The JSON the symbol linker reads stays as agreed (see "What the symbol linker relies on" in `CLAUDE.md`). The text
forms in the next section are part of this pass. Those two tools answer in text since 2026-11-25, and
`get_type_hierarchy` and `get_diagnostics` too, and every text answer writes paths relative to the work tree.
`go_to_definition` shows a doc comment by its summary and the declaration in numbered lines after it, and
`find_implementations` lists each implementation on a line with its own summary, since 2026-11-25, and `rename_symbol`
answers in text since 2026-11-26.

Went through on 2026-11-25, each tool called on this repository's own code in the sandbox (`sandbox call`). Still to do,
most used first, as Claude judges it:

1. **Errors:** a tool's failure is `{"error": "..."}`, where a batch section writes `error: ...`.
2. **`list_quick_fixes`, `apply_quick_fix`, `generate_members`, `format_file`, `reload_projects`:** JSON results.
3. **`complete_at`:** JSON, 207 lines for its list of names.
4. **Line ends:** 18 tools end their lines with `AppendLine`, CRLF on net472, where the trees and `get_diagnostics`
   write LF, and some answers mix the two.
5. **`go_to_definition` on a compiled symbol:** after the overloads' signatures and summaries, it shows the
   decompiled type's first `maxTextLength` characters, which by default are all the decompiler's header comments
   (`// Decompiled with JetBrains decompiler`, `// Type:`, `// Assembly:`, `// MVID:`, the paths). The member's own
   declaration in that text would tell more, or nothing, pointing to `get_symbol_source`.
6. **`find_implementations`' `maxResults`:** for a type it counts the inheritors found, compiled ones included, before
   those without source are left out; for a member, only those listed. So a type's answer can say "and more past
   maxResults" with fewer lines than `maxResults`. Both should count what is listed.

`list_symbols_in_file` lists a lambda as `anonymous method Lambda Expression(it:IDeclaration)`, which no agent goes to.
`list_solutions` answers JSON, which the symbol linker reads.

`rename_symbol` (session-becomes-aigent, 2026-12-02): ReSharper reports "Parameter with the same name
already exists" for a lambda parameter renamed to the name of a sibling lambda's in the same LINQ chain, whose scopes
C# keeps apart: agents pass `applyDespiteConflicts`, and the answer could say that this conflict is often ReSharper's
alone.

`rename_symbol`'s answer grows with what it changed (royder-batch-time-budget, 2026-12-03): a rename lists every file
it changed, so one that changed 382 files answers about 25 KB, and a batch of a few such renames passes what Claude Code
shows a model (25,000 tokens; an answer over 50,000 characters is said to go to a file instead), however few its items.
An ambiguity error lists every candidate, about 2.4 KB an item. Wanted: the first 20 files and how many more, and the
candidates capped likewise. With that, `RenameBatch.MaximumSize`, 100 for the answer's size, could go.

A batch's edits take about 180 ms each, 104 of them the disk sync, of which 100 are its wait for the watcher before an
edit (the call records of a run of the specifications, 2026-12-03). Within a batch only Rider's own saves change the
files between edits, which is the edit race the wait is partly for (`tests/live_edit_race.py`), so whether it can be
shorter there is a question for that probe, not a given.

## Next: reading code without opening files

Magnus's ideas, 2026-11-20, as Claude judged them against what the tools answered that day. After the pass over the
tools' answers, and above the known bugs: nearly every task in which an agent reads code would use it, where each bug
bites now and then:

1. **`get_reachable_source`, the reachable source of a method, in one call:** the source of a method and of every
   method in the scope below that its calls can reach, to a depth, each once, after an outline of the call tree. A call
   through an interface or a virtual member reaches every implementation and override in the scope, up to a cap,
   beyond which they are named and counted. A budget in lines of source, and the answer says where it stopped: at the
   depth, at the budget, or at a call that can't be followed without running the code, such as a delegate's. An agent
   does this today with a `get_symbol_source` or a file read for each callee, and a `find_implementations` for each
   interface call. `flow` inlines callees, but paraphrased, and follows a virtual call only when it has a single
   implementation. A tool of its own, not an argument to `get_symbol_source`: its answer is a tree with a budget and
   where it stopped, not one symbol's source. It builds on the outgoing tree, `CallTrees/OutgoingCallTree`, which
   doesn't yet follow the calls C# makes without their being written: `Dispose` at the end of a `using`,
   `GetEnumerator` in a `foreach`, `Deconstruct`, an implicit conversion. A delegate's `Invoke` it leaves out: that is
   where this tool says it stopped.
2. **The code a constructor runs outside its body, in both call trees:** an instance field's or property's initializer
   runs in every constructor that doesn't call `this(...)`, and in a type with a primary constructor, in that one; a
   primary constructor's base call, `class DetailedSketch() : Sketch(new Circle(1))`, runs in it too. The outgoing
   tree of `new X` lists none of their calls, since `Callee.Code` holds only a constructor's own declaration. The
   incoming tree names an initializer by its field, `Shapes.Drawing.SketchBook._first`, and says that its callers
   aren't followed, where it could go on to `new Shapes.Drawing.SketchBook`. It does find a primary constructor's base
   call as a call of `new DetailedSketch`.
3. **`find_dependencies`, what a folder, a namespace or a set of files uses and what uses it** (agentharness-facades,
   2026-11-25, choosing what to move out of the hub). The question before each seam: what has to move first, or go
   behind an interface. Outgoing, the solution's types its code references, and incoming, the code that references the
   types it declares, each grouped by project and namespace, each type with its count of references and the files
   they are in; compiled assemblies on a line each. The agent's script matched type names in the text and counted
   files of Cloyd and Peers, which don't reference the hub. Today it takes `list_symbols_in_file` over the files and
   `find_usages` with every type in `symbols`, mode `files` and `excludeDeclarationFile`, and that answers only the
   incoming half, not grouped. Incoming builds on `IFinder.FindReferences` over the declared types; outgoing on
   resolving every reference in the scope's files, as `CallTrees/CallsInCode` resolves calls. ReSharper's own forms,
   the type dependency diagram and Find Code Dependent on Module, are a diagram and a module's references.

`get_symbol_source`'s answer, item 4 here until 2026-11-24, is text now; so are `get_call_hierarchy`'s trees: the
outgoing one, item 1 until 2026-11-25, which follows implementations, `new`, properties, indexers and operators, within
the scope below, and the incoming one, the same day's item 1, with each caller's lines of code: see `CHANGELOG.md`.

**The scope a call tree follows,** `CallTrees/CallScope`, built for the outgoing tree, and for `get_reachable_source`:
by default the solution's own code, which no configuration needs and which removes the noise: for
`GetSymbolSourceTool.Execute` at depth 2, 32 of the old tree's 48 nodes were calls into compiled code. Arguments narrow it to namespaces, or
widen it to named compiled assemblies, such as Compze's. Not a setting kept for the session (Magnus asked, 2026-11-20):
the server keeps no state per client, its one `Mcp-Session-Id` is the process's, and a call that answers by what an
earlier call set is one an agent misreads once that call is compacted away. A project's defaults could come later from
a header in its `.mcp.json`, which Claude Code sends with every request, if the arguments are found to be repeated.

## Next: build the plugin before taking the sandbox turn

On 2026-12-20 the first run of the specifications in a new worktree spent 218 s building the plugin, most of it
Gradle hashing files for the frontend jar, while it held the sandbox turn that every other checkout waits for
(topic [Royder's first sandbox build took over three minutes](cloyt:topic?id=26879eb14b0e43bbb3726f68067f7f8a)).
Later builds there took 16 to 51 s. `TheSandboxWithTheFixtureSolution` takes the turn and then calls
`PluginBuild.FromTheWorkingTree`, and so do the development tools' `sandbox install`, `sandbox start` and
`everyday deploy` (`Program.Main`'s commands, `SandboxStartCommand`). The build reads only the checkout, so:

1. Build first, then take the turn. That alone ends the wait for others.
2. Then, if a cold frontend jar still costs minutes, time `PluginBuild.BuildTheFrontendJar` on its own. Reuse a jar
   built from the same inputs, such as the Rider version, `plugin.xml` and the change notes, across worktrees.

## Known bugs

- **A batch's late answer loses the items it didn't attempt** (2026-12-20, from rename-ui-shell, Cloyt). A `renames`
  batch of 65 began item 34 at 23 s, within its budget. That one rename took 44 s of work under load, the frontend's UI
  thread frozen 16 s taking in its document changes, and 13 s to save. The primary answered at its 55 s that Rider
  was still applying it, as designed. The batch ended at 57 s with 34 done and 31 not attempted. But the primary
  passes on a late outcome cut at `PrimaryRequests.LateOutcomeLength`, 1,500 characters. A batch's answer lists every
  item, and the items not attempted, with the arguments to send them again as, come last, so they are cut off. To do: a
  late outcome keeps what the caller needs to go on, the items not attempted with their arguments and the batch's
  last line. The tools could give that in `_meta`, or the primary could keep the whole text in a file under Royder's
  folder and name it. Also worth weighing: whether a rename can tell, after finding its usages and before changing
  anything, that it won't finish within the batch's budget, and leave itself for the next call.
- **A failed open leaves the private Rider a project that nothing can close** (2026-12-20). Opening
  `C:\Dev\Cloyt\Cloyt.slnx` in the private Rider, for `get_diagnostics`, ran past its 4 minutes at 01:58:57: "The
  project failed to open and cleanup also failed … The private JVM still has a project at … with no confirmed
  backend identity". Its backend, process 14460 at 1.8 GB, went on running. `SharedRiderHost.CloseAsync` refuses to
  close a project whose backend it can't identify: `RiderBackendCluster.BackendOf` never answered, so no
  `OpenIdentity` was written. The worktree's maintenance retried every 4 s, 141 times by 02:09, and `close_worktree`
  answered the same error. Only ending the whole private Rider frees it, and every other worktree's backend with it.
  To do: identify the backend of a failed open another way and close it, for example as the one live backend no
  registered solution has, or by asking the JVM's plugin, and back off the maintenance's retries.

- **`get_diagnostics` reports `private protected` members used from a friend assembly as inaccessible** (2026-12-18,
  from create-pow-gets-better UI). `Cloyt.InstallationsOnTheDoubles.Testing`'s `TypermediaApiSpecification` declares
  `TheFprojOf` and `Post<TAnswer>` `private protected`, and grants `InternalsVisibleTo` to `Cloyt.Specifications` in its
  csproj, as the generated `AssemblyInfo.cs` shows. The compiler accepts their calls from the specifications deriving
  from it, but Rider's analysis reports each as `AccessRightsError: Cannot access private protected method`, with
  unresolved `RequireAccepted` and invalid casts after them: 43 errors in `When_creating_a_worktree_for_an_existing_pow.cs`,
  44 in `When_an_aigent_is_managed_through_the_typermedia_api.cs`, in the private Rider, also after `reload_projects`.
  On 2026-12-20 the same file in `rename-ui-shell` was clean, with the same declarations and grant, so it may be the
  state of that one solution rather than ReSharper's rule (that worktree is gone).
  Not shown: whether a desktop Rider reports the same, which would make it ReSharper's own, nor whether plain `internal`
  members across the same grant resolve. To do: reproduce it in the fixture (a `private protected` member, a friend
  sproj, a derived type there); if it is ReSharper's, have `get_diagnostics` and `get_file_errors` say which errors
  the compiler doesn't give, or leave them out, rather than answer what the build contradicts.
- **`get_diagnostics` reports CS8714 on a call to a compiled C# 14 extension member** (2026-12-19, from
  unit-of-work-refuses-an-existing-transaction, Compze). In `Compze.UnitOfWork`'s `IScopeFactoryUnitOfWorkRunner.cs:50`,
  the call of `IScopeFactoryCE.ExecuteInIsolatedScopeAsync<TResult>` gets "CS8714: Nullability of type argument
  'TResult' must match 'notnull' constraint", also after `reload_projects`, and the build gives no warning. The method
  comes from the package `Compze.DependencyInjection` 0.69.2-alpha, the version the sproj references. It is declared in
  an `extension(IScopeFactory @this)` block, and its source in `Compze.DependencyInjection` constrains `TResult` not
  at all. So ReSharper reads a `notnull` constraint that isn't there, likely from how C# 14 compiles an extension
  block's type parameters to metadata. This is the second error the compiler doesn't give, after the `private
  protected` one above: the same fix answers both.
- **Fixed 2026-12-18. Reads kept reloading every sproj after a shared props change.** In the `adopt-loynks-0-3` worktree,
  Rider's file tracker requested a reload of 125 sprojs at 08:38:35, when it saw `src/Directory.Packages.props`
  change. Rider finished that load at 08:38:41 and a second load of 125 at 08:38:50. At 08:39:19 Royder
  rescanned the same file. Rider had already taken it in, so started no new load. Royder then asked for all
  192 sprojs under the file. The load took over six seconds. The read ended the check after four, losing
  its record of the change. The next read did the same. In the `upgrade-to-the-latest-compze` worktree, the rescan of
  eleven files at 05:11:03 did trigger Rider's own load of 192. At 05:11:27 Royder asked again.
  The build deployed on 2026-12-17 at 23:53 was rolled back at 10:34 the next morning.
  `ProjectModelSync.TakeInChanges` now shares a check that outlives the read. It leaves out unloaded and
  filtered sprojs. Even if Rider stalls, the check ends after two minutes with one log warning and remembers
  the disk times it saw, so later calls proceed without repeating the request.
  `ChangedInputs.Since` compares Rider's tracked hashes after intervening loads and narrows a shared
  file's reload to its known importers. `Refactoring.When_a_reload_outlasts_a_read` used to warn on all
  three reads and now warns only on the first. See the 243-sproj measurement in `CLAUDE.md`.
- **Fixed lookup by fname on 2026-12-18. Stale diagnostics before reopening remain unexplained.**
  In the `adopt-loynks-0-3` worktree, Cloyt.Ui moved from Mavalonia 0.19.0 to 0.20.0-link-colour.1 and then
  0.20.0. Even after restore and `reload_projects`, the private Rider resolved `Mavalonia.Markdown.Controls.TextLink`
  from `~/.nuget/packages/mavalonia/0.19.0/lib/net11.0/Mavalonia.Markdown.Controls.dll`. No restore output still
  referred to it. `get_diagnostics` reported `TextLink.Foreground`, new in 0.20.0, unresolved. All these releases
  have assembly version 0.0.0.0 and different file versions. Mavalonia's change to version its assemblies
  (87ba217) gives the next release its own assembly version, still shared with its prereleases.
  After `close_worktree` and reopening, Cloyt.Ui resolved 0.20.0. Rider logged adding both assemblies.
  `get_symbol_source` by position answered from 0.20.0, but by fname still answered from 0.19.0.
  Those different paths ruled out a DLL replaced in place as the explanation for the lookup.
  `PsiHelpers.ResolveSymbolByName` now prefers the DLLs the sprojs reference. For each fname,
  `PsiHelpers.FindCandidates` keeps the first assembly sname and distinguishes its referenced paths.
  `Navigation.When_two_DLLs_share_an_assembly_identity` reproduced the disagreement before the fix and now
  checks both paths in the ambiguity. When the last reference switched, the sandbox dropped the old DLL
  without a reopen. We have not reproduced the stale diagnostics or established why the private Rider still
  held both DLLs after reopening. If it happens again, compare each sproj's references with the DLLs Rider
  uses at the callers before closing the worktree.
- **Fixed 2026-12-17. A rename missed usages silently after an external restore.** The aigent moved `Codex.CodexHome` from the sproj
  Codex to a new one, CodexAcl, that Codex references, so that callers reach it only through Codex: a transitive
  reference, which Rider reads from each caller's `obj/project.assets.json`. The private Rider opened the solution at
  22:48:30, with the callers' files from before the move. The aigent's build restored 66 projects at 22:50:48, and
  Rider's `RiderNuGetProjectModelFilesTracker` logged those files as changed, and reloaded the projects, only at 22:56:30
  and 22:57:26: the private Rider restores nothing itself, its frontend hadn't seen the change, and Royder's disk sync
  ignored `obj`. Between, at 22:55:06 and 22:55:52, `rename_symbol` renamed `CodexHome.MakeItTheHomeOf` and left four
  callers, which Rider didn't resolve, with no warning. `reload_projects` at 22:56:28 took the restore in.
  Fixed the missed restore in `ProjectModelSync` (2026-12-17). The sandbox's
  `When_a_restore_adds_a_transitive_reference` had the rename change only the declaration before the fix.
  `UsagesLeftBehind` warns of unresolved references in code after a rename and in its preview.
  `When_a_rename_leaves_unresolved_usages_in_code` checks the warnings and the resolved overload they leave out.
- **A new worktree's first build of the plugin takes over two minutes** (2026-12-17, from royder-host-warnings). Its
  first `sandbox install`, or run of the specifications, built the plugin in 166 s, Gradle's worker reading 8.4 GB as it
  hashed files; the worktree before took 140 s, then 8.6 s at its next build. Every haigent pays it once, on a machine
  others share. To do: find what Gradle hashes, such as the Rider SDK it unpacks per worktree, and share it between
  worktrees (Gradle's build cache, or the SDK in one folder of the machine).
- **The private Rider didn't take in a change on disk to files a rename had renamed** (2026-12-15, from
  naming-trial-operating-systems, not reproduced). A batch renamed types of Cloyt's OperatingSystems.Windows with their
  files, `ExternalJobLaunchClient.cs` and `ExternalJobLaunchServer.cs` among them; the backend logged "Viewing
  documentModel" for files it renamed. The aigent then changed both files on disk and committed. Every edit after was
  refused, "Rider's copy of these files differs from disk": the disk sync asked the frontend to rescan them each second
  for 10 s, and it answered each rescan in 2 ms and took in neither; the frontend logged "Periodic background VFS
  refresh suppressed: Rider backend is busy". `reload_projects` didn't help; `close_worktree` and `warm_worktree` did.
  `When_a_file_a_rename_renamed_changes_on_disk_before_the_next_rename` does the same in the sandbox Rider, which takes
  the change in. Since 2026-12-15 the refusal says to close and warm the worktree. To do: reproduce it in the private
  Rider (`verify_on_demand.py`), and find whether the frontend holds such a document as unsaved, or an editor owns it.
- **A rename wrote a cref to an extension block's member that doesn't compile** (2026-12-14, from utilities-bux-marked-bx,
  not reproduced). In Compze.Utilities, `<see cref="TextCE.StringBuilderCE.extension(StringBuilder).AppendInvariant"/>`
  became `<see cref="Compze.SystemBX.TextBX.StringBuilderBX.extension(System.Text.StringBuilder)(System.Text.StringBuilder).AppendInvariant"/>`,
  CS1584 (a cref of incorrect syntax), and its file got a `using Compze.SystemBX.TextBX;`. It came from one of three
  batches: renames of the types `StringCE` and `StringBuilderCE`, which both listed the file as changed, and then of
  the namespaces `Compze.SystemCE` and `TextCE`, which did too; no answer warned. In that solution ReSharper reports
  nothing at such a qualified cref, `IntBX.extension(int).By(int)` alike, so it resolves at least its type. In the
  fixture, a cref `Measuring.TapeMeasures.extension(StringBuilder).AppendFeet` in a type nested in a partial class, on
  .NET 10 and on .NET 11 with the latest language version, got "Cannot resolve symbol 'TapeMeasures'", and a rename of
  the type or of its namespace left it as it was, with the warning of a cref left behind. To do, once it reproduces:
  find which rename writes it, and have the rename write the cref as it was with the new name, or at least warn of a
  cref whose parameter list follows another.
- **`inspect_code` says UnusedMember.Global is left out without solution-wide analysis, and lists one** (2026-12-11).
  In the standalone primary's private Rider, which runs no solution-wide analysis, `inspect_code` and `get_diagnostics`
  of Compze.Utilities' `BoolAssert.AssertInterpolatedStringHandler.cs` gave "Method 'AppendFormatted' is never used" for
  its `AppendFormatted(object?)`, under the note "Solution-wide analysis is off, so its inspections, such as
  UnusedMember.Global, are left out." `find_usages` finds two calls of it, in `$"…"`s converted to the handler, which
  ReSharper's finder misses (`HandlerCallsInInterpolatedStrings`): whatever ReSharper runs for UnusedMember.Global
  without the analysis may search as its finder does. To do: find what ReSharper runs for the .Global usage inspections
  without solution-wide analysis, and make `inspect_code`'s note and description say what is true of them.
- **A Codex aigent here misses the end of this repository's rules** (cloyt-owner-rep, 2026-12-11). The
  `AGENTS.override.md` that ClaudesSetupForCodex writes from `CLAUDE.md` and `.claude/rules` is 142,246 bytes, and
  Codex reads only the first 131,072 (`project_doc_max_bytes`). `CLAUDE.md` alone is 74,543 bytes, which every Claude
  hsession here loads too. To do: keep `CLAUDE.md` a map of the repository, and move what only some work needs, such as
  the disk sync's mechanics, the edits' timing, what the symbol linker relies on and the file map, into `dev_docs`, with
  a line in `CLAUDE.md` pointing to each.
- **A call right after a file is written can miss a Roslyn analyzer's diagnostics and fixes in it** (2026-12-10,
  `When_applying_a_Roslyn_quick_fix_that_removes_a_file`). Rider's Roslyn worker analyzes a new file some time after
  ReSharper has it, and the disk sync waits only for ReSharper: once in a run of every specification, `apply_quick_fix`
  right after the file was written answered "No quick-fixes are available at this position." The specifications now
  wait until `list_quick_fixes` offers the fix (`TheFixtureAnalyzer.WaitUntilRiderOffers`). Not seen in real use, where a
  call comes seconds after the write. To do, if it is: have the reads of diagnostics wait until the worker has taken in
  the backend's changes, as `SourceGeneratorReadiness` waits for its first synchronization.
- **Desktop Rider asks whether to add a file a fix created to Git, and Royder's edits in that Rider wait for the answer**
  (2026-12-10). Rider's Git integration asks so in a modal dialog for each file Rider creates in a Git repository, such
  as one a Roslyn quick-fix adds; until it is answered, Rider's frontend makes no file writable, and every edit there
  hangs until its caller's deadline. The sandbox has no Git integration since then, as the private Rider had none
  (`SandboxRiderSettings`). Magnus's Riders ask unless his setting for new files says otherwise.
- **ReSharper logs "Runtime features are requested with non-explicit UniversalModuleReferenceContext" as an error from
  the tools' calls** (royder-general-catches, 2026-12-10): code that asks ReSharper for a runtime feature with no
  compilation context of its file, the cause of the old NREs in `GetRuntimeFeatures` (CLAUDE.md, "Headless refactorings
  need a CompilationContextCookie"). `Signature.DefaultValueOf`'s, 812 in the everyday Rider's log of 2026-12-09, has
  its context since 48b64a8. Left: `RenameSymbolTool.Rename`'s call of `RenameRefactoringService.CheckRenameAvailability`,
  134 in one sandbox run of the specifications; `Signature.ParameterOf` decoding a compiled parameter's type, 4, with no
  source file to take a context from; and about 800 more in that everyday log, from paths not yet traced. For a haigent:
  trace each path from the stack the log gives it, and give it its file's context (`CompilationContexts.For`).
- **Possibly: a dry run of `move_type_to_namespace` that empties a namespace declared in two or more files splits it in
  ReSharper's symbol cache** (royder-nested-namespace-move, 2026-12-10, unreproduced). The dry run runs Rider's Move to
  Another Namespace and rolls it back, as `rename_symbol`'s dry run of a namespace did until 2026-12-10. When the move
  leaves the old namespace with no declaration, as for a type declared in two files and alone in its namespace,
  ReSharper's rollback of its symbol cache can give the namespace's files two namespace objects, after which the
  namespace lists only some of its files, and repeated rollbacks break every refactoring until the solution is reopened
  (CLAUDE.md, "Rolling back a transaction that empties a namespace"). To check: such a dry run, several times, then
  `browse_namespace` of the old namespace.
- **Possibly: a call that times out leaves ReSharper's search running** (royder-disposal-warnings, 2026-12-09). Every
  search in the tools gets a `NullProgressIndicator`, which nothing cancels. `NullProgressIndicator.CreateCancellable(lifetime)`
  with the call's lifetime might stop it. Unchecked: whether `McpToolExecution`'s interruption of a read already stops it.
  Alike, `InspectCodeTool` and `ReloadProjectsTool` race their wait with a `Task.Delay` on the call's lifetime, whose
  timer runs until that lifetime ends. And `DiskSync.WaitForReload` polls with a `Task.Delay(ReloadPoll)` that takes no
  lifetime, so a cancelled call goes on polling until its next read fails or its 10 s pass (royder-await-warnings).
  Giving it the lifetime isn't enough by itself: a throw there, after `TakeSuspects`, would lose the changes it took
  before `Remember` keeps them.
- **Possibly: the private Rider takes in no edit of a project file by itself** (2026-12-08, found while checking that it
  restores nothing). In `verify_on_demand.py` a `PackageReference` added to a worktree's `.csproj` made Rider reload
  nothing within 90 seconds, with no call meanwhile: its backend log had no "Start reloading session" after the edit.
  The disk sync's watcher (`DiskChanges`) sees source files only, so a call doesn't ask Rider to rescan a project file
  either. If it holds in real use, a merge that changes a project's references leaves the private Rider's model of it
  stale until something reloads it, such as `reload_projects`. Rider did take in a build's restore within 5 seconds
  that day, by its watch on `project.assets.json` and `*.nuget.g.props`. To check: edit a project file in a worktree
  the private Rider has open, make a call, and see whether its backend reloads the project.
- **The symbol linker's waiters can jump Royder's queue and can time out while the queue is moving or an experiment
  holds the sandbox turn** (sandbox-turn-held and sandbox-turn-in-order, 2026-12-04). The linker's copy still
  races for `turn.lock` every 500 ms and gives up after 20 minutes in total. When its aigent next runs, ask it to
  port `SandboxTurnWaiter`, `SandboxTurnWait`, `SandboxTurnHolder` and their use in `SandboxTurn.Take` together.
  Both suites must use the same queue folder, numbered files and mutex. A change of position or holder renews the 20 minutes of patience,
  measured from the current holder's `Until` when that is later. Both suites can still read and hold `turn.lock`.
  **Ask it at the same time to read the tools builds from `%LOCALAPPDATA%\Royder\tools`** (its `EverydayRider.cs:27`),
  not the old `DotNetAnalysisAndRefactoringMcp\tools`, which is a junction to `%LOCALAPPDATA%\Royder` since 2026-12-08
  (CLAUDE.md, "Royder's folders"). No aigent of the linker ran on 2026-12-08 to tell.
  The turn's folder, `%LOCALAPPDATA%\SandboxRiders`, moves under `%LOCALAPPDATA%\Royder` together with that port, in
  both suites at once: it stayed where it was when the rest of Royder's folders moved there (2026-12-08).
- *Done 2026-12-07 (`ceede9b`):* **Closing one worktree's project in the private Rider cut the calls in flight to every
  other worktree** (cloyd-testings-namespaces, 2026-12-07). The standalone primary sends every call to the private Rider's base port,
  24720. That port belongs to whichever backend took it first, and that backend relays each call to the backend of
  the call's worktree, on its own port. When that backend's worktree is closed, it stops relaying. The calls it was
  relaying lose their connections, and a peer takes the port up to 30 s later. The incident:
  - **19:10:32:** `apply_suggestions` over 64 files began in the backend of `cloyd-testings-namespaces`, a peer on
    24724.
  - **19:10:38:** the backend on 24720 (`work-in-progress-chips`, promoted at 18:54) stopped its server as its
    worktree closed. The agent got "An existing connection was forcibly closed by the remote host".
  - **19:12:00:** the peer finished the call without error, all 64 files edited, and answered no one.
  - **Meanwhile:** the primary took the reset for a lost backend (`PrimaryRequests.ForwardToThePrivateRider`,
    `Invalidate(true)`). It kept the worktree out of use for 130 s and then closed it. Every call meanwhile got
    "'…' has active calls or is closing.". The next call opened it again, cold.

  So an edit that landed was answered as failed, which "An edit that runs out of time" in CLAUDE.md promises never
  happens. The same cause gave the 2026-11-25 "Solution … not found" window (under "Finding what agents lack") and the
  2026-12-02 refused window ("Coordinated Rider restarts"). The base port changed hands 12 times on 2026-12-07 alone.
  - **The fix:** the standalone primary is the private Rider's cluster primary (`Hosting/PrivateRiderBasePort`). It
    holds the base port through http.sys, as the backends' servers listen, from before the private Rider starts until
    its process ends, and answers `internal/status`, `internal/register` and `internal/deregister`, so every backend
    stays a peer and none takes the port over. It sends each call straight to its worktree's backend, at the port the
    open found it on. A close then ends only its own backend, which by then has no call in flight. The launcher starts
    the private Rider only while its owning primary answers on the base port. `RiderBackendCluster`'s repair of
    registrations is gone, and so are `SendOnceThePortListens`' retries for the private Rider.
  - **Also:** when a cut connection leaves the worktree's own backend serving, the worktree stays in use, and only
    isn't closed for the 130 s. Answers give the true reason: the lost call, and from when the worktree can be closed.
  - **Checked:** `tests/Royder.Primary.Specifications` (`When_another_worktree_closes_while_a_call_is_in_flight`,
    `When_the_connection_to_a_call_in_the_private_Rider_is_cut`, `The_base_port_of_the_private_Rider_s_backends`), and
    live, `verify_on_demand.py --check-close-during-call`: a rename holding its backend's main thread for 45 s got its
    real answer, and landed, while the worktree opened first closed in 5 s. Against a package of `846ce33`, before the
    fix, the same rename was answered "An existing connection was forcibly closed by the remote host." as that close ran
    (48 s). The full `verify_on_demand.py --check-replacement --check-idle`, its hand-over between primaries included,
    passed too.
- **`move_type_to_namespace` throws inside ReSharper's Move on a type a source generator writes part of** (half fixed
  2026-12-08: nothing is changed now, and the answer says how to move it by hand).
  - **Seen:** cloyd-testings-namespaces, 2026-12-07, `JobOfAnIde`; cfprojs-and-the-operating-system-layer, 2026-12-08,
    `ProcessOpenedForReading`; and cloyt-owner-rep's `StartingTheServer` of 2026-11-19 (in the namespace rename's
    entry below). All three are partial classes with `[LibraryImport]` methods. Not parallel moves: the private Rider's
    log shows the calls one after another. The call answered `ArgumentOutOfRangeException: length ('-409') must be a
    non-negative value`, from `MoveToNamespaceRefactoring.Execute` → `ResolveImagesRepository.BindReferences` →
    `DecorateReferenceAccordingCodeStyle` → `ReferenceNameStub.ReplaceBy` → `ManagedDocumentBase.ReplaceText`.
  - **Half an edit landed until 2026-12-08:** `EditTransaction` committed whatever the refactoring had changed when
    it threw, and Rider saved it: the namespace moved, the files that use the type without the using, the build broken.
    It commits now only once the tool completes the edit (`Complete`), and the answer says the edit was rolled back
    (`RolledBackEdit`). `When_moving_a_type_that_a_source_generator_writes_part_of_to_another_namespace` holds it.
  - **Reproduced:** a scratch solution with such a class, in the sandbox: two of four moves right after a move that
    changed the class's file threw, then every move, a single one after a fresh start included, a dozen in a row.
  - **What it isn't:** the generator's part matched its document as the Move began, and waiting until the source
    generators were up to date (`sourceGeneratorsReady`, about a second after an edit) before the Move didn't help.
  - **Likely, not verified:** ReSharper's Move takes every part of the type, the generator's included
    (`MultyPsiDeclarations`), and rebinds the references in it, while Rider takes in the generator's new text for
    that part, regenerated for the part the Move has just moved. A fix would keep the Move out of the generated part,
    which ReSharper's API offers no way to. No report to JetBrains: Magnus declined it (2026-12-08).
- *Done 2026-12-03 (`b34332e`):* **Finding an indexer's usages took half a minute in a solution of real size**
  (realistic-fixture, 2026-12-03; indexer-usages). With the 2,100 files of C# of Compze in the fixture solution,
  `find_usages` of the indexer of `Shapes.Drawing.Sketch` took 22 to 35 s, and so did every incoming call tree that met
  it, such as the one from `Circle.Area` at its second level.
  - **Where the time went:** ReSharper's finder narrows the files it reads by its word index and to the element's own
    search domain, the files of the sprojs that can see it. An indexer is written as no word, nor is an operator
    (`CSharpSearcherFactory.GetAllPossibleWordsInFile`), and for such an element `FinderUtil.NarrowSearchDomain` skips
    both narrowings: given the solution, the finder parsed all 4,441 of its files, 16 to 36 s.
  - **Rider's own Find Usages was fast:** its `SearchDeclaredElementUsagesRequest`, run in the sandbox for the same
    indexer, took 129 ms, and 6 ms again. It gives the finder the element's own search domain, within the solution's:
    52 files here.
  - **The fix:** `ReferenceSearch` does the same, for `find_usages`, `CodeThatCalls` and `move_type_to_namespace`.
    `find_usages` of the indexer then took 0.23 s of work, and 8 ms again; the incoming tree from `Circle.Area` 65 ms.
    Searched both ways, four indexers and an operator, four of them Compze's, gave the same references.
  - **The specifications' run:** two full runs took 226 s and 219 s, against 547 s before. The setup's "calling each
    tool once" took 2.4 and 3.2 s instead of 49, `When_every_tool_that_changes_nothing_answers` 1.2 s instead of 61, and
    the two incoming trees from `Circle.Area` 0.1 s each instead of 29 and 27. Part of the rest came from the sandbox's
    warm copy of the fixture, not the fix: in both runs the solution's inspection took 9 s.
  - **Left:** an indexer or operator of a type that many sprojs can see still leaves many files to read: the indexer of
    Compze's `IReadOnlyEntityCollection`, 1,866 files, 11.8 s, and `EntityId`'s `==`, 2,845 files, 6.4 s. ReSharper's
    `ParallelFinder`, which Rider's Find Usages runs, took 2.2 s for the first, but calls the consumer on several
    threads at once. A `performance:` comment in `ReferenceSearch` holds it.

- **The first dry-run rename in a sandbox Rider takes 8 s in the fixture with Compze** (realistic-fixture, 2026-12-03).
  The setup's dry-run rename of `Circle` to `Disk`, the first rename the process runs, took 8.0 s in two runs, all of
  it work; the same dry run later in a run took 60 ms. Probably what ReSharper sets up on a rename's first use, at the
  solution's size. Not looked into: an agent's first rename in a newly opened solution may wait as long.

- **Rider's backend can reload a file it just edited with the text from before the edit, and lose the edit**
  (royder-read-while-rider-writes, 2026-12-03). It takes in a change on disk from the save before as late as 24 ms
  after the next edit, outside any document transaction (`Disk/DocumentsOfAnEdit.cs`). Before the save waited for its files, in one of two runs of
  `When_renaming_the_parameters_of_a_method_a_call_each` against the old save code, the eighth rename never reached
  the file: its answer warned that the file held the text before it, and every later rename landed at the wrong place.
  Since then, with each answer waiting until the file holds its edit, no edit was lost in six full runs of the
  specifications and eight of `tests/live_save_window.py`, over 1,000 renames. If it recurs, the answer says, after 10 s, that Rider hadn't
  saved the file yet (`FileSaveState.NotBegun`), which should rather say that the edit didn't reach it.

- **An edit right after a large one hung Rider's backend on its frontend** (session-becomes-aigent, 2026-12-02
  20:49). A namespace rename changed 682 files at 20:48; Rider saved them, and the watcher took each save for a change on
  disk. The next call, a small namespace rename at 20:49:50, had the disk sync ask the frontend to rescan 683 paths,
  which it didn't answer within 5 s, and then the rename's `MakeWritable` waited on the frontend, which never executed
  it: the backend's main thread hung there 4 minutes, past the call's 120 s timeout, which doesn't stop main-thread
  work, until I ended the backend (pid 93988). Nothing was written. What to do, in my view: the files an edit saved
  aren't changes on disk for the next call's sync, since their text is known; an edit waits until the frontend has
  answered the disk sync's rescan, or refuses as Rider being busy; and the primary closes a backend whose main thread
  has been stuck in a call past its timeout, rather than leave a write that may land later. The frontend's freeze dump
  of 20:49:02 and the backend's `BackendThreadDump` are in the run folder `d68208bc…`. Ending the backend by its process
  was the wrong way: from then on every close in that private Rider timed out at 180 s, the worktree's reopen waited
  behind them for 16 minutes, and only `stop.request` (21:10:37) cleared it, the new Rider opening it at once. A stuck
  backend is to be ended by stopping its private Rider, or by a close the primary makes able to end a stuck one.
  **Since 2026-12-03 no agent is told such an edit failed, or went unanswered, while it can still land** (CLAUDE.md's
  "An edit that runs out of time"): an edit Rider hasn't begun by the caller's deadline is cancelled, and one still
  being applied at 120 seconds ends the private Rider at once (`abandon.request`, not `stop.request`, whose JVM exit
  saves Rider's unsaved documents). In a desktop Rider the agent is told it may land at any time. Reproduced with a
  main thread held on purpose (`FaultsForSpecifications`): an edit of a read-only file, which has the frontend ask
  whether to make it writable, didn't hang the sandbox Rider. Since 2026-12-03 an edit doesn't begin after a rescan the
  frontend didn't answer: it asks again each second until the frontend answers, and is cancelled, saying so, if it
  hasn't by the time the edit must begin, 5 s before its caller's deadline (CLAUDE.md's "What an edit waits for before it begins"); not reproduced in
  the sandbox, whose frontend answered every rescan, 2,276 paths in 1.4 s. Still to do, from the first point above:
  the files an edit saved count as changes on disk for the next call's sync.
  **Reproduced in the sandbox** on 2026-12-03 at 08:13 UTC, in a full run of the specifications on
  edits-after-large-changes (`backend.2026-12-03_0906.119276.log`): after
  `When_renaming_a_namespace_used_in_hundreds_of_files_and_a_type_straight_after`'s rename of 583 files (a
  specification removed on 2026-12-08 with the fixture's Compze), the sandbox's
  frontend logged almost nothing for 12 minutes, and answered no rescan. The type rename right after was cancelled at
  50 s, "Rider was still taking in 549 files changed on disk: it hadn't answered a request to rescan them", and that
  specification failed. A later `move_type_to_namespace`, whose disk sync had asked the frontend nothing, began and hung
  560 s on Rider's main thread. Next: before every edit, ask the frontend something it must answer, such as a rescan
  of the solution file when the disk sync asked it nothing, so that such an edit is cancelled too. The 3 runs of that
  specification before, and 2 of mine, didn't wedge the frontend.
- **A change to a file in a project's folder that the project doesn't compile costs the next call a 10 s wait**
  (edits-after-large-changes, 2026-12-03). The disk sync waits for an absent file in a project's folder as for a new
  one an SDK-style project will take in, and a file still absent after the wait is settled only until its disk time
  changes. Right after a git checkout of 2,400 files of the fixture's Compze, 10 of a rename's 12 s went to 6 C# files
  in the folder of `Scripts.csproj`, which compiles none (`tests/live_edit_after_large_change.py`). In Compze itself,
  every change to one of those scripts costs a call 10 s. Not waiting again for a file an earlier call found on disk and
  in no project (`64a8cab`, reverted in `1b86170`) made `When_a_linked_compile_item_is_deleted_on_disk` fail in 3 runs of
  3: the read right after the linked file's restore answered "0 symbols" in 13 ms, with no cache repair, where it
  otherwise repairs the file's caches in 1.6 s. Why isn't found.
- **Every update of the standalone primary opens every worktree as Rider would in a new profile** (edits-after-large-changes,
  2026-12-03). Each package's private Rider has a profile of its own, `Royder\private-rider\<package>` in the
  primary's temporary folder, so ReSharper's caches start empty: its database of the assemblies it has read, and each
  solution's caches. The first rename in Royder's own solution after the update of 06:11 UTC took 62 s on Rider's main
  thread, 30 of them computing module references from that empty database while the machine was busy; that part now
  runs before the edit (`ModuleReferences`), but the opening and indexing cost the same after each update, two of them
  by 06:11 UTC that day. What I'd try: copy the previous profile's `system/resharper-host` into the new one before its
  first start, once the previous private Rider has stopped; ReSharper checks its caches against the files anyway.
- **Ending an edit stuck in the private Rider costs every worktree there a cold reopen** (timed-out-edits,
  2026-12-03). The primary ends the whole private Rider (`IPrivateRider.EndAtOnceAsync`): ending only the stuck backend
  wedged every later close on 2026-12-02, and a close of its project goes through Rider's frontend, which was the stuck
  party then. Worth trying when it recurs: whether the frontend answers a forced close of the one project
  (`ProjectManagerEx.forceCloseProject`, as the management plugin's discard does, without its veto check) while the
  backend's main thread is stuck, and ends that backend without saving.
- **A rename that changes a read-only file leaves it unsaved, and a copy of it named with a `~` beside it**
  (timed-out-edits, 2026-12-03, `tests/live_stuck_edit.py`). The rename of `Circle` with `Drawing.cs` read-only answered
  in 13 s that Rider hadn't saved `Drawing.cs`, after waiting 10 s for it, and left `Drawing.cs~`, untracked, in the
  worktree. An edit could refuse a read-only file it names before it begins, and say which; one it reaches through
  references only Rider knows of.

- *Done 2026-12-03 (`42440e6`, installed 06:11):* **`Get-NetTCPConnection` answered with no TCP connection at all**
  (royder-agent-rep). With about 2,000 connections open, 1,500 in TIME_WAIT, its CIM provider listed none while
  netstat listed them; UDP endpoints still came back. Every private Rider open and status failed `ManagedRider.ps1`'s
  check that the built-in HTTP connection is the private JVM's, for at least three agents from about 05:50, and its
  warm-ups hung; a private Rider start would have failed `RemoteDevHost.ps1`'s listener checks. The catalog capture's
  failure earlier that night ("found none Established", port 63343) was the first sign. It also leaves out a listener
  whose process has ended, which refused the primary update until `2d28491`. The launcher now reads
  `GetExtendedTcpTable` (`Hosting/Launcher/TcpTable.cs`), asking again with the size it reports until the table fits.
  Not found: why the provider lists nothing, and what makes the 1,500 TIME_WAIT connections; no port dominates them.
- **The peer sandbox Rider once showed no window for 5 minutes** (royder-agent-rep, 2026-12-02 19:53), which failed the
  12 `WithAPeer` specifications of a full run; run alone right after, they passed. Its `idea.log` holds nothing of that
  start, only a later one at 19:58. Not seen before; if it recurs, find out what the JVM was doing.
- **`search_symbol` with `includeLibraries` names a compiled type by its simple name and assembly only**
  (royder-agent-rep, 2026-12-02): `class DocCommentBlock — [assembly JetBrains.ReSharper.Psi.CSharp.dll]`, three times
  for three assemblies. The tools that take a `symbolName` need the namespace, so each hit took a guess and a second
  call. It should give the qualified name, as it does for the solution's own types.

- **A private Rider whose JVM ran out of heap goes on running, wedged, and the primary waits on it for good**
  (tessaging-and-taggregates and removal-dialog-stuck-checking, 2026-11-28). The JVM ran out of its 768 MiB heap at
  23:25 with seven solutions open (`host.hprof` and `OutOfMemoryError` in `host.stderr`, in the run folder). From then
  on, what a backend asked of it synchronously never came back: a rename hung 23 minutes on the backend's main thread in
  `RiderEnsureWritableHandler.OnMakingWritable`, its next calls timing out at 55 s; every `close_worktree` failed at the
  private Rider's 180 s timeout and answered "Still closing" for half an hour. Recovered at about 00:02 with
  `stop.request`; the heap limit is 2048 MiB since `074e889`, Rider's own. Still to do: the primary should notice a run
  whose JVM has thrown `OutOfMemoryError`, say so in the answers, and stop it once no call uses it, rather than retry
  closes; and a close that can't finish should fail with why. Whether 2048 MiB holds as many solutions as agents open
  is not known: the heap dump of 23:25 (1.2 GB) could say what filled it, by project.
- **A worktree removed while the private Rider opens it leaves a backend that blocks every later close and open**
  (royder-agent-rep, 2026-11-28). I removed a probe worktree at 12:48 during its reopen. Its backend stayed in the
  private Rider's job serving no solution, as the cluster's primary on 24720 with `solutions: []`.
  `SharedRiderHost.CloseAsync` then refused every project whose backend had gone ("Cannot identify the current backend
  ... Unassigned backend PIDs: 59696. No close was dispatched"), every 2 seconds for 100 minutes, and two opens timed out
  at 4 minutes. Recovery, which loses nothing when no project there answers: an empty `stop.request` in the run folder
  `current.json` names; with no generation left, the primary's closes succeed. Fix to weigh: once a close fails for an
  unassigned backend, stop the private Rider as soon as no call uses it. The projects still open there then reopen cold.
- **The private Rider's solution caches fail when a search of the machine's handles copies a table file's handle**
  (royder-agent-rep, 2026-11-28). Six times on 2026-11-28, each within minutes of a ClaudeTooling worktree opening;
  the desktop Riders' 81 databases logged no such error. Since `911f4c5` the answers say so and the primary reopens the
  solution with new caches (`CorruptedCaches`), so the harm is a cold reopen; a corrupted cache also left implicit
  global usings unresolved, hundreds of false errors in `get_diagnostics`. The cause, shown on 2026-11-28 and told to
  cloyt-owner-rep, whose fix it is: Cloyt's `OpenHandlesOfTheMachine`, which `who-holds`, the hub's reviews of
  worktrees, archiving and its specifications run, copies every process's file handles to name them. Rider's
  `leveldb.dll` creates a table with write access and no sharing, and reopens it to read sharing only reading, so a copy
  still open when the writer closes refuses the reopen ("being used by another process"), and the database fails for
  good. Through Rider's `leveldb.dll` outside Rider, three loops of `who-holds` gave 3 such errors in 16,099 tables in
  two minutes; a writer with its flags had 84 of 18,601 reopens blocked, and Windows named only `ClaudeTooling.Hub.exe`
  as the holder; without searches, none. All six corruptions fell inside a ClaudeTooling `merger gate` or `merge`,
  whose specifications search. Not Defender: it excludes `Rider.BackendHost.exe` by name. Reproduced at will also by holding each newly created `.ldb` under the profile's
  `system/resharper-host/temp` exclusively, once its writer has closed it, for 1.5 s while a large solution opens: no
  repeatable check runs that yet, and `verify_on_demand.py`'s small repository may write too little to flush a table.
- **The private Rider serves one solution per worktree, whatever the next call's files need** (royder-agent-rep,
  2026-11-27). Since `c69f557` the primary opens the solution that fits a call's files best (`SolutionFit`), but once
  a solution of a worktree is open there, every call for that worktree goes to it, and one for another solution is
  refused (`OpenOrOpeningSolution`, saying to name the open one or `close_worktree` it first), even for a file whose
  project it doesn't list. In Compze, a first call with `solutionName` `Compze.Core.slnx` leaves the worktree's other
  projects unreachable until Core closes. Switching to the best fit was decided against on 2026-12-09
  (royder-agent-rep): a main checkout whose agents name different solutions, such as Compze's 20, would reopen its
  solution again and again. What remains: serve several solutions of a worktree at once.
- **`rename_symbol`'s conflicts don't say where they are** (state-store-in-tables, 2026-11-24). "Usage of
  IMemoryImageStateStore.ChangesCommittedElsewhere cannot be updated correctly" named no file or line. Since
  `0cfccae` a rename with such an error conflict is refused unless `applyDespiteConflicts` is true, so nothing is
  written broken; to fix the usage first, the agent still has to find it. ReSharper's `Conflict` keeps its parts as
  navigation points (`IConflictPart`, `Conflicts.NavigationPoints`): reading them gives the location. Not reproduced
  yet: the same shape in the fixture, a qualified `cref` in another type, renamed without a conflict.
- **Unreproduced: RedundantUsingDirective on a `using` only a `cref` needs** (commit-as-the-decision, 2026-11-24).
  In a Compze worktree, served by the private Rider, `get_diagnostics` flagged `using Compze.Sql.Sqlite._private;`, whose
  only use was `<see cref="SqliteWriteGate"/>` in a new file's type; removing it made the build warn CS1574. The
  project generates documentation. In the sandbox, the same shape (a `cref` the only use, documentation on) gets no
  such finding: ReSharper counts the `cref`. Suspects: a stale model of the new `SqliteWriteGate.cs` when the file was
  analysed, or the private Rider evaluating Compze's conditional `GenerateDocumentationFile` differently. If it
  recurs: `get_diagnostics` again after `reload_projects`, in place.
- **ReSharper's own: a false CS8714 on a C# 14 extension block's member from a package** (tessaging-and-taggregates,
  2026-11-24). `ForTuery((SessionOf it, SessionRecords records) => ...)`, with `TResult` = `Session?`, from
  Compze.Tessaging 0.10.0-alpha: `get_diagnostics` and `inspect_code` report CS8714, "must match 'notnull' constraint",
  and the compiler, with warnings as errors, reports nothing. The block's declaration (`ITueryHandlerRegistrarCE+<G>$…`)
  has no `notnull` on `TResult`; the static method the compiler emits for it has. The compiler binds through the
  declaration, ReSharper through the emitted method. Royder passes ReSharper's analysis on and can't fix it; JetBrains
  can. Where Royder and the build disagree on such a call, the build is right.
- **An edit dispatched late in the primary's deadline answers no one** (usage-tracking, 2026-11-26 16:50). A
  `rename_symbol` on a checkout the private Rider had closed: opening it took about 44 of the call's 55 seconds, the
  primary dispatched the rename with about 11 left, and answered at the deadline that Rider had not answered. Rider's
  answer came 11.5 seconds after the dispatch, just past the deadline, with the note that one of its two files wasn't saved, and reached no one: the
  agent found the half-applied rename by itself. Proposal: dispatch an edit only while enough of the deadline is left
  for it, say 30 seconds, and otherwise answer that the checkout is ready and the call is to be repeated, as for a
  call that arrives while it opens. The save itself failed because Royder's checks of the file held it against
  writing: fixed in `DiskText.Of` the same day.
  A batch of renames has the same gap (royder-batch-time-budget, 2026-12-03): its `BatchTimeBudget` of 40 s counts
  from when the tools took up the call, not from when the primary did, so a batch dispatched after a 45-second open runs
  past the 55. Both would be closed by the primary passing the tools the time it has left, such as in the call's
  `_meta`, which the budget and the dispatch both go by.
  **Since 2026-12-03 the primary passes it** (`CallersDeadline`, timed-out-edits): the tools cancel an edit Rider
  hasn't begun 5 s before it, which answers that nothing was changed; a batch starts edits until 15 s before it, and
  none with less left; and an edit begun and still running at the deadline is answered as such, with where it may
  land, and how it ended in the next answer for its worktree. Not done: dispatching an edit only with, say, 30 s left,
  so that a begun edit is answered by its own result more often.
- **`close_worktree` says its outcome only in words** (cloyt-owner-rep, 2026-11-26, not urgent). Cloyt's
  `worktree remove` calls it by a plain `tools/call` before
  removing a worktree, asks again up to 5 times while the answer is `Still closing`, and tells the answers apart only
  by how they begin: `Closed:`, `Still closing`, `Nothing to close`. Wanted: `structuredContent` beside the text,
  `{ "state": "closed" | "stillClosing" | "notOpen" }`, with the tool's `outputSchema`, so that a rewording can't
  break a removal (`PrimaryRequests.ClosedByTheDeadline`). A primary change, for the next package. An install no
  longer drops sessions' tools: since 2026-11-28 the running primary hands the new one its port and its clients' MCP
  session (`dev_docs/headless-royder/standalone-primary.md`).
- **`sandbox start` gave up on one solution while the sandbox ran another** (royder-agent-rep, 2026-11-26). Three
  probe solutions in one folder, opened by switching: `Relative.slnx`, then `Plain.slnx`, opened. `Missing.slnx`, whose
  solution settings inject a layer by a relative path that resolves under the settings file itself, didn't open:
  twice `sandbox start` gave up after five minutes, with `Plain` still open. `sandbox status` showed a sandbox window
  'Open Project' on every desktop, Magnus's screen included, gone a minute later. A cold start opened it at once. Not
  known: whether that injection makes Rider ask something as it switches, or the switch fails at times. If it recurs,
  capture the window while `sandbox start` waits:
  `ClaudeTooling.exe window capture <png> --process <pid> --title "Open Project"`.
- **A peer that registers on a dead peer's port, between a refused call and its removal, is removed too**
  (royder-codex-3, 2026-11-22). A refused connection removes every registration on the port (`PeerSolution.Call`),
  since nothing listens there. The window is under a millisecond, and a peer registers only once its solution has
  opened. Closing it needs an identity for each registration in the host, which "A Royder primary of its own" (under
  "The design, as decided so far") brings: remove the registrations the refused call saw, by reference, under the
  registrations' lock (royder-codex-3's `RemovePeerIfStillRegistered`, which it wrote and I held back as a host
  change).
- **Headless project membership after a deletion** (2026-11-22). The first-call bug was reproduced and fixed in Rider.
  `DiskSync` asks the frontend to rescan the containing folder when a deleted file is still in the project model,
  then waits for the item to disappear. The sandbox specifications check the first `search_symbol`, `find_usages`
  and `get_file_errors` independently, including an unresolved reference in another project.
  [Deletion specifications](../tests/DotNetAnalysisAndRefactoringMcp.Specifications/Serving/When_a_file_declaring_a_type_is_deleted_on_disk.cs)
  Rider keeps a deleted linked `Compile` item in its project. Calls that wait for its removal report the deletion
  and refuse edits if the wait expires. Later calls can edit other files without a warning about the missing item.
  [Linked file specifications](../tests/DotNetAnalysisAndRefactoringMcp.Specifications/Serving/When_a_linked_compile_item_is_deleted_on_disk.cs)
  The headless host has no frontend to service that rescan. In the spike a tracker commit removed the symbol and
  reloading the owning project removed the remaining empty project item.
  [Headless observations](../experiments/HeadlessHost/README.md#freshness-in-the-standalone-fixture)
  In a full run of the specifications on 2026-11-24 (optimize-royder, `fe41343`), two of
  `When_a_file_declaring_a_type_is_deleted_on_disk` failed: `search_symbol` still found the type, and
  `get_file_errors` on the referencing file answered 0 diagnostics. Run alone, and in the next full run, they passed.
  So the first call after a deletion can still miss it, depending on what ran before.
- **`get_diagnostics` takes one `filePath`, and drops a `filePaths` without a word** (optimize-royder, 2026-11-24).
  Its siblings `get_file_errors` and `inspect_code` take `filePaths`, so an agent passes it; the call then names no
  file, and the router answers "Multiple solutions are open", which points at routing, not at the argument. Wanted:
  `filePaths` through `ToolBatch`, as `get_file_errors` has it; and for every tool, an argument its schema doesn't
  have refused by name, with what the tool does take.
- `search_symbol` with `includeLibraries` finds a compiled member only as `Type.Member`, not by its name alone
  (`GetProjectMark` gives none): scanning every compiled type's members takes seconds. An index of member names
  would do it.
- `rename_symbol` of a parameter missed a `<paramref>` to it (seen 2026-11-10). Didn't reproduce on 2026-11-14: renaming
  a parameter by the position of its declaration renamed its `<paramref>` too. Unknown what differed; note how it was
  called if it happens again.

- Solution-wide analysis's stored results lag a change of settings, and two tools read them: `inspect_code`, and
  `apply_suggestions` at a wider scope, whose fix skips the files in which those results show no such issue
  (`ScopedActionExecutor`, when `MakeUseOfSolutionAnalysisResultsInScopedIntentions` is on, as by default). After a new
  `.editorconfig` made `private` redundant (2026-11-15), `get_diagnostics` flagged it at once, `inspect_code` reported
  none 20 minutes later, and a fix in the solution changed no file, not even the one it was found in. Rider's own Fix in
  solution would do the same. `apply_suggestions` now says how many files a fix changed, and why none may have changed.
  A fix: re-run the analysis, `SolutionAnalysisManager.ReanalyzeAll()`, which takes minutes on a large solution, so
  only when asked, such as a `reanalyze` argument to `inspect_code`.

- A directory `DiskChanges` fails to watch is never tried again: each is watched once, so edits under it are noticed
  only in files a call names. Retrying each call would log the failure each call; retrying with a backoff would
  do it. Seen in no log yet (the catch audit, 2026-11-15).

- `get_symbol_info` with `includeMembers` lists a compiled type's C# 14 extension blocks as the static methods their
  members compile to, such as `get_IsLogicallyStatic(typeExtension:ITypeExtension)` for ReSharper's own
  `ITypeExtensionEx`, and not the block at all. A source type's blocks are listed as C# declares them (`MemberListing`).
  ReSharper models a compiled block as an `ICompiledTypeExtension`, reached through its grouping and marker types,
  whose `FindDeclaringTypeMember` gives the member a static method was compiled from.

- **Rider saved its stale copy of a file over the newer text on disk, and the note before it didn't warn**
  (taggregates-opus, JAStudio.wt2, 2026-11-17). For about 25 minutes every `get_diagnostics` call, whatever file it
  named, ended with "note: Rider's copy of …\JPCollection.cs differs from disk (unsaved edits in Rider, or not reloaded
  yet)". The session edited and committed that file on disk meanwhile. At 17:07:32 Rider closed the file and saved its
  copy, from before all those edits, over it: about an hour's work, back from the commits only because they held it.
  The cause, in Rider's `idea.log`: at 16:19:57, right after Rider started, an `EditorPaste` put "claude --resume" into
  that file's editor, a paste meant for a terminal. The document then held unsaved edits, and Rider kept them over
  every change on disk until the tab closed. The owner's call on what the plugin does:
  1. **Tell the two cases apart:** unsaved edits in Rider, and a file Rider hasn't reloaded yet, which passes in
     seconds. The note now names both as one.
  2. **For unsaved edits, say what is at stake, and show them:** "Rider holds unsaved edits to X: its next save of X,
     such as when its tab closes, writes them over what is on disk now. Ask Magnus to save or revert them in Rider
     before you edit X on disk", with the diff of Rider's copy against the disk. Here the diff would have shown the
     pasted "claude --resume" at once.
  3. **A tool that reverts Rider's copy to the disk,** asked for by the session: only on Magnus's word, as its
     description says, since the unsaved edits may be his.

- **`apply_suggestions` applies nothing for an inspection of solution-wide analysis** (cloyt-owner-rep, ClaudeTooling,
  2026-11-17). `inspect_code` listed 54 `MemberCanBePrivate.Global` warnings, with solution-wide analysis complete;
  `apply_suggestions` with that id, at file or solution scope, answered "nothing to apply" in a file that had one, so
  they were made private by hand. Its fixes are found through the file's daemon, which doesn't run the solution-wide
  inspections. Rider's own Fix in solution does apply them. Either apply them, or say why there was nothing, as for
  the stale results above.

- **No tool makes Rider reload a solution whose `.slnx` changed** (stall-recorder, ClaudeTooling, 2026-11-18). Three
  projects added to `ClaudeTooling.slnx` on disk didn't reach Rider's model: `inspect_code` on their folders answered
  "Nothing to inspect", and `reload_projects` refused both the new `.csproj` files ("on disk but in no project yet")
  and the `.slnx` itself ("No project found for …ClaudeTooling.slnx"). Until Magnus reloads the solution in Rider, the
  new projects get no inspections. Wanted: `reload_projects` given the `.slnx`, or a project file the solution file
  lists but Rider's model lacks, reloads the solution's project structure, as Rider's own reload of a changed solution
  file does; and the "Nothing to inspect" answer says that the files are in no project Rider has loaded.
  Here, Magnus's Reload All Projects (the solution's context menu) was enough: `inspect_code` then covered the new
  projects. But in his experience it "does not really reload everything", and the only fix he knows is restarting
  Rider, which ends every Claude session in its Claude Sessions tabs. So what a reload leaves stale is worth finding out
  when it next happens: what the MCP could reload that Rider's menu doesn't.

- *Done 2026-11-28 (`4172651`):* **`get_file_errors` checked a stale or half-reloaded copy right after an edit on
  disk** (deskmancer-agent-rep, Deskmancer, 2026-11-17/18; symbol-links-in-topics, ClaudeTooling, 2026-11-28).
  Deskmancer: "{ expected" at a position that fitted the file before a doc comment edit, and "Cannot resolve symbol"
  while `dotnet build` was clean. ClaudeTooling, in the private Rider, 2.3 s after a script rewrote doc comments:
  "{ expected" exactly the comments' 30 added characters before each method body's `{`, and "Cannot resolve symbol
  'Open'" for a member of a class whose comment grew. The cause, from the backend's log: the project model registered
  the change only 7 s later, at the frontend's 15-second refresh; the files' documents weren't allocated, so the disk
  sync created them from disk and found them current; and ReSharper counts its caches of a file current while the
  project model's last write time is unchanged, so it rebuilt the trees from cached stubs of the old text.
  `PsiCachesRepairService` noticed during the read and repaired the files after the answer. Now the disk sync rebuilds
  ReSharper's caches of each file the watcher saw change whose change the project model hasn't registered
  (`Disk/CacheRepairs.cs`), as that service does. The stale answer didn't reproduce on demand, since both Riders kept
  the documents allocated in every try (`tests/live_errors_after_disk_change.py`): the evidence is the log. Watch for
  `PsiCachesRepairService` lines right after a call in the private Rider's backend logs: there were 21 repairs on
  2026-11-28 before the fix, most of them during the daemon's analysis rather than in a call.

- **The private Rider's frontend passes changes on disk to the backend only every 15 seconds unless asked**
  (royder-agent-rep, 2026-11-28). In `symbol-links-in-topics`' backend log, `ProjectFileImpl.ApplyFileSystemChange`
  came in batches 15 s apart, though `NativeFileWatcherImpl` said it was operational; a `RefreshPaths` request got the
  change in within 7 ms. Calls are covered: the disk sync rescans and rebuilds the caches of what it suspects. Rider's
  own daemon is not: in the window it analyzes documents created from the new text against caches of the old, and
  `PsiCachesRepairService` repairs them afterwards ("DaemonProcessBase.DoHighlighting: inconsistent text length",
  "CSharpTypePart.GetDeclaration"), so solution-wide analysis may hold results from that window for a while. To find
  out: why the frontend doesn't refresh on its watcher's events in the private Rider, and whether a setting of the
  private profile makes it, which would close the window for everything. The sandbox shows the same lag only if its
  frontend also waits for a rescan, which isn't known.

- **A wide namespace rename broke code without saying so, and took one call per type** (tooling owner, renaming
  `ClaudeTooling.ResidentServer` to `ClaudeTooling.Hub` in `~/.claude`'s ClaudeTooling solution, 2026-11-19/20; the
  incident is in `~/.claude`'s incidents, commit a5702e0). What would have helped most: a namespace rename that checks
  that every reference it rewrites still binds. Four failures:
  - `rename_symbol` refuses a namespace, answering "UnsupportedLanguage". The rename took 84 `move_type_to_namespace`
    calls instead of one.
  - `move_type_to_namespace` threw an `ArgumentOutOfRangeException` on a partial class with a `[LibraryImport]` method
    (`StartingTheServer`). Unverified guess: the source generator's part of the class, in `obj/`.
  - One move shortened a qualification to `Hub.ActivityOfTheServer`, and a later move broke it: the next bullet.
  - `rename_symbol` renamed a partial class's first file with its type, `WarningsOfAspNetCoreInTheServersLog.cs`, but
    left its second file's name, `WarningsOfAspNetCoreInTheServersLog.Logger.cs`; the agent renamed it by hand. The
    file-per-type standard names a partial's files `Type.Part.cs`, so a rename should rename them all.

- **`move_type_to_namespace` breaks a reference that an earlier move left compiling, and says nothing** (two cases, in
  `~/.claude`'s ClaudeTooling solution). Each move compiled; a later one broke it with CS0234, and neither reported a
  problem.
  - cloyt-owner-rep's rename of `ClaudeTooling.ResidentServer` to `ClaudeTooling.Hub` (2026-11-19/20): one move
    shortened a qualification to `Hub.ActivityOfTheServer`, and a later move broke it, without rewriting that
    reference. `get_file_errors` had reported no errors after the first move.
  - gpt-collaborators' split of `ClaudesSetupForCodex.McpServers` (2026-11-21, `~/.claude` d8a1a02), the smallest
    repro yet: `ClaudesMcpServersFile` uses `ClaudesMcpServer`, both in `McpServers`. Moving `ClaudesMcpServer` to
    `McpServers.ClaudesDefinitions`, then `ClaudesMcpServersFile` after it, left `McpServers.ClaudesMcpServer` in three
    places in `ClaudesMcpServersFile.cs` (two return types and a `new`), naming the namespace the type had left with
    the first move. It also left the `using ClaudesSetupForCodex.McpServers.ClaudesDefinitions;` the first move had
    added, now the file's own namespace. Unverified guess: the second move qualifies what the moved type used from its
    old namespace by where its model last saw it, before the first move.

  Wanted: a move that leaves the solution compiling, checked over every reference to the namespaces it changes, not
  only those it rewrites, as the first case needs; and no using left that names the file's own namespace. Minor, from
  the same split: moving `WrittenMcpServers` added a using to `IWrittenForCodex.cs` only for a cref to it, where the
  file qualifies its other crefs by namespace (`Skills.LinkedSkills`). A cref rewritten as its file writes the others
  would fit. Not checked: whether that is ReSharper's own Move refactoring following its reference-qualification
  settings.

  A third case (agentharness-facades, 2026-11-25, splitting the hub in the `m-test-structure` worktree of `~/.claude`):
  34 files moved from `ClaudeTooling/StatusLine` to the project `ClaudeTooling.ClaudeCode`, their namespace from
  `ClaudeTooling.StatusLine.*` to `ClaudeTooling.ClaudeCode.StatusLine.*`. One type per call would have been 34 calls,
  so the agent rewrote the usings with a script, which broke files holding several of them: it rewrote at offsets that
  had shifted. Finding 4 of `dev_docs/what-agents-lack.md` counts 74 renames by hand, mostly of namespaces.

  Decided 2026-11-26, as two tools rather than a batch form of `move_type_to_namespace`, since moves come as a namespace
  or a folder, not as a list of types:
  - **`rename_symbol` takes a namespace:** ReSharper's own namespace rename, which renames it in every file that
    declares it or a namespace under it, and rewrites every reference. A prefix such as `ClaudeTooling.StatusLine` to
    `ClaudeTooling.ClaudeCode.StatusLine` is such a rename.
  - **`move_to_folder`, a new tool:** files, or everything under a folder, moved to a folder in any project of the
    solution, each namespace made the target folder's and every reference rewritten, as ReSharper's Move to Folder does
    into another project; files moved on disk as `move_type_to_namespace` moves them (`Disk/FileMoves.cs`). That is the
    whole of the case above, in one call.

  Both check what the bullets above want: the solution still compiling over every reference to the namespaces they
  change. Once they exist, the handshake instructions or the always-on rule on tool use should name them: the agent
  reached for a script since neither says Royder moves code. Not before, and not before optimize-royder reads the
  usage measurement of the instructions changed on 23 November: they have 12 of their 250 characters left.

- **No refactoring moves a type's instance members into a component it holds** (agentharness-facades, 2026-11-26,
  in the `m-test-structure` worktree of `~/.claude`). Eight members of the hub's `UnarchivedSession`, properties among
  them, moved into a new `UnarchivedConversationsOfASession`, which `UnarchivedSession` holds as `ConversationsOnDisk`:
  31 callers in 9 files had `session.Titles` become `session.ConversationsOnDisk.Titles`. The agent deleted the members,
  built, and had a script insert `ConversationsOnDisk.` at each CS1061 the build named: two builds, and a cref fixed by
  hand. Rider's Move Instance Method moves one method at a time, to a parameter's or field's type, and no properties;
  Move to Another Type takes only static members. Wanted: the members, the component's member that holds them, and
  every `x.Member` rewritten as `x.ConversationsOnDisk.Member`, crefs included. To look at first, not checked:
  ReSharper's Extract Class, which moves members into a new class the original holds, and how it treats outside callers.

- **`rename_symbol` of a nested type leaves its file's name** (gpt-collaborators' refactoring subagent, 2026-11-21
  ~16:55, in `~/.claude`). `Peers.Codex.CodexSessions.ReadFromCodex`, nested in the partial class `CodexSessions`, in
  `src/Peers/Codex/CodexSessions.ReadFromCodex.cs`, renamed to `CodexOfTheHome`: the type and its references changed,
  the file kept its name. Its description says "a type's file named after it, which is renamed with it", which holds
  for a top-level type. Wanted: a nested type's file, `Outer.Nested.cs` by the file-per-type standard, renamed to
  `Outer.NewName.cs`; and the outer type's rename renaming each `Outer.*.cs` with it, as in the bullet above. The
  subagent renamed it with `git mv` (`~/.claude` cef7332).

- **An existing Codex session can retain an older tool list.** A session opened before the everyday cutover
  kept 26 deferred tool names after an MCP reload. HTTP `tools/list` and a fresh session showed 28. File-based
  calls from the old session still opened checkouts. This client behavior was reported to `gpt-collaborators`;
  the home tooling backlog records it in `c8c26f56`.
- **An external Git removal occasionally fails during the Windows integration fixture.** On 22 November,
  plain `git worktree remove` returned 255 with “Permission denied” for the open sibling directory in
  `royder-on-demand-mrmv80mi`. Git had forgotten the sibling by final inspection. The full repeated run
  passed both removal orders and same-path reuse. The process holding the directory at failure is unknown.

### Headless usage reports resolved on 22 November 2026

- **Two-second requests with desktop Rider closed.** The ordinary endpoint's loopback connect took 2.00 s from
  the .NET socket start event to refusal. The standalone primary now checks the OS listener table for its IPv4
  loopback endpoint on each request. It sees a desktop Rider appear on the next request. Five production samples
  after deployment gave median latencies of 12.68 ms for `/health`, 14.38 ms for `tools/list` and 12.26 ms for
  `list_solutions`; warm `get_symbol_source` on ClaudeTooling took 4.61–14.76 ms. Earlier, each was about 2.01 s.
- **Cold-start discovery.** The standalone handshake, tool description and `list_solutions` reply explain absolute
  `filePath` and full solution paths in `solutionName`. The listing continues to describe only the solutions
  actually open. Both symbol-linker consumers ignore the additional `hint` field.
- **Repeated instructions and source excerpts.** The first shortened standalone handshake was 156 characters, down from 1,852.
  Codex has been observed to repeat the guide on tool descriptions. Quota effects were not measured.
  `go_to_definition` now defaults to 200 source characters plus an ellipsis in text mode. On
  `ProcessTypingIntoASession.LoggingWhatStopsIt` the default matched explicit 200; explicit 2,000 returned the
  full 1,238 characters. The JSON declaration shape is unchanged.
- **Choosing a tool before a checkout is open.** The shared agent guidance now explains when text search and
  Royder each help. The standalone handshake explicitly covers desktop Rider being closed. Each headless analysis
  tool's `solutionName` description explains how to open the target checkout directly. An idle `/health`
  snapshot only counts projects open at that instant. Session records later that evening showed a successful
  Cloyd specification lookup by symbol and a ClaudeTooling inspection of 17 changed files.

## Finding what agents lack, from their real work (under way)

Decided with Magnus on 2026-11-23 ("That sounds a lot better to me yes"), in place of the proposed whole-task trial
of text tools against text and Royder. That trial would answer whether Royder helps overall, from one or two noisy
runs a side, and not what to change. The four-run code-reading pilot showed it: both sides scored 15.5 of 16, and
what was worth changing came from reading the runs (seven full tool descriptions printed, 16,458 characters; a whole
class fetched where one member would do). Agents keep their free choice of tools; we see what they choose, and what
that costs them. `optimize-royder`, the Claude session in this checkout, owns this since taking the work over from
`codex-optimize-royder` (earlier `codex-headless-royder`) that day.

1. **Royder's call log:** every call, its tool, its arguments' shape, its time, its answer's size, its error, whether
   it opened a checkout cold; and a command that sums it up. *Moved after the first fixes (2026-11-24):* the miner
   already sees every Royder call from the agents' side, with its answer and its time. Only cold opens and the
   primary's own failures need the log.
2. **A miner over the sessions' records,** Claude Code's transcripts and Codex's rollouts. It finds C# work in three
   kinds of episode, ranked by how often times what they cost, and samples of the costliest are read:
   - **Royder fell short:** a call failed, or was followed by a text search or read for the same thing.
   - **Royder would have done better:** an identifier searched across files and its hits read, a rename by hand, a
     whole file read for one member.
   - **No Royder:** the server was down, or the agent didn't know of it.

   *Built 2026-11-24:* `tools/agent_sessions/mine.py`. Its method, its limits and the first ranked list are in
   `dev_docs/what-agents-lack.md`. At the top: agents look up 96–100% of symbols as text, and Claude sessions rarely
   load Royder's deferred navigation tools.
3. **Fix from the top of the list:** a tool's answer, a missing capability, or the instructions and descriptions.
   First: the instructions and the loading of the navigation tools. The rule involved is in `~/.claude`, with
   `cloyt-owner-rep`. `mine.py daily` measures the effect.

   *The first fix went live on 2026-11-24, from 00:20 to 00:26 local time.* Royder's handshake instructions name the
   tool for each kind of lookup, Claude Code loads the four navigation tools at a session's start, and the
   always-loaded tool-use rule says what each C# lookup returns. `dev_docs/what-agents-lack.md` has the timeline.
   Next: read `mine.py daily` for 24–26 November against 0–4% before. If the share stays low, read the new sessions'
   lookups as text to see why. The probes' agents give a first look at that.
   Magnus passed the rule's part on to `optimize-royder` on 2026-11-24 and dropped it from his list: optimize-royder's
   change to the C# paragraph of `~/.claude/rules/030-proactive-tool-use.md` (c35aff8f), and cloyt-owner-rep's trim of
   `rules/claude-tooling/csharp-code-intelligence.md` (10bcc9bd). Judging them by this measurement is optimize-royder's.
   A change to the rules themselves still goes through `cloyt-owner-rep`.
4. **Check each fix:** probes taken from the mined episodes, run by fresh agents with free choice, before and after;
   and the mined figures over the following days. The probes stay, as a guard against regressions.

   *Built 2026-11-24:* `tools/agent_sessions/probe.py`, four probes in `probes.json`, runs in
   `dev_docs/probe-runs.jsonl`. They started after the first fix, so their first runs are its "after". Codex has no
   probe runner yet: `codex exec -s read-only --json` would give one.

Found while doing this, to fix:

- *Done 2026-11-24 (`6fc75c6`):* **a tools change reached the checkouts the primary opened only through a new primary
  package,** and switching to it waited until no managed project was open. The main declaration fix (`1be07a6`)
  waited so, in a background job of `optimize-royder`. The private Rider now serves the newest build in the everyday
  tools folder for its host, swapping between calls as the desktop Riders do, and the primary checks the host's hash
  rather than the exact build. Verified at 01:02 local time: `everyday deploy` swapped the private Rider's
  `ReSharperMcp.sln` to the new build with the desktop Riders', at its next call.
- *Done 2026-11-24 (`0204169`):* **calls that ran 60 seconds answered "The operation timed out."** That is Claude
  Code's: it gives up on an MCP call after 60 seconds (`mine.py failures`: four calls, each after exactly 60 seconds;
  no call through it ever answered after 49). The primary's cold-open wait was 60 seconds too, so its own "still
  opening" answer lost the race; and a call that ran long once the solution was open, the first symbol-wide `find_usages`
  on a worktree the primary had open, had no answer of its own at all. Two agents fell back to grep. The primary now
  answers every call within 55 seconds (`AnswerDeadline`): "still opening", or that Rider is still at the call, which
  goes on.
- *Done 2026-11-24:* **`get_symbol_source` with `allDeclarations: true` returned one overload** of
  `NoteSerializer.Serialize` in JAStudio, which has four. It returns every overload now (`Overloads`), and without
  `allDeclarations` it says how many there are.
- *Done 2026-11-24:* **a member's name stood for one of its overloads, in the tools that take a name:** name lookup
  keeps one candidate per qualified name, and overloads share theirs, so a tool worked on whichever overload ReSharper
  listed first, and said nothing of the others. Now a name stands for every overload (`Overloads.NamedBy`), and a
  position for the one there: `find_usages` (`68e93b1`), then `go_to_definition`, its JSON form included, with a
  `signature` on each declaration for the symbol linker's picker, `get_symbol_info`, `find_implementations` and
  `get_call_hierarchy`. The call hierarchy also told callers, callees and its cycles apart by qualified name, so it
  merged overloads, and never followed one overload's call into another; it uses ReSharper's
  `DeclaredElementEqualityComparer` now, and a node whose member has overloads carries its signature. Its outgoing
  tree also missed every call an expression-bodied member makes: it read the member's block `Body`, which such a
  member hasn't. Deployed and checked on the everyday Royder: `StringBuilder.Insert` by name gives all 18 overloads;
  `cloyt-owner-rep` was told that its C# rule's "Ours shows one overload of a compiled method" is stale. Left open: a
  parameter list in the name doesn't pick one overload, since `SymbolName` strips it.
- *Done 2026-11-24:* **a compiled member's signature lost its arrays, and no signature showed `ref`, `out`, `params`
  or defaults** (seen on `StringBuilder.Insert` while checking the overloads above): `Insert(index:Int32, value:)`
  for the `char[]` overload, so an agent writing a call to one overload went to Sherlock. `Signature.Of` writes
  compiled members' types in C#, a parameter's modifiers before its name, `this` on an extension method's receiver,
  and a default value after its type. `symbol-linker`, whose picker shows the JSON `signature`, was told first;
  `cloyt-owner-rep` is to be told once it is deployed, since its C# rule still sends agents to Sherlock for them.
- *Done 2026-11-24:* **`get_symbol_source` answers in text** ("Next" item 4 above): a declaration's whole lines,
  numbered, under `Name — path:first-last` (`DeclarationSource`), cut at a line past 20,000 characters.
- *Done 2026-11-24:* **`list_symbols_in_file` lost a type's nesting after a generic method:** in Compze's
  `IThreadGate.cs`, the members after `ExecuteWithExclusiveLockWhen<TResult>` came under a "(IThreadGate)" heading.
  ReSharper models a type parameter as a type, and the outline took it for a nested type's heading. Type parameters
  are left out now, as parameters are, unless `includeLocals` asks for them.
- *Done 2026-11-24:* **a position past the end of its line answered "ReSharper failed to resolve the reference at
  56:19 (ArgumentOutOfRangeException)"** (`fix-half-deleted-worktrees`, `get_symbol_source` in `ProcessId.cs`, whose
  method had moved four lines down). The position is checked against the file first now, and the answer quotes the
  line as Rider has it.
- *Done 2026-11-24 (`52d5780`):* **73 specifications failed with "Multiple solutions are open"**, the peer sandbox's
  copy of the fixture solution still registered while other specifications ran. A peer Rider that ends without
  deregistering, crashed or killed, stayed listed until a call to its solution was refused. The server now forgets a
  peer whose port nothing listens on before it routes a request (`PeersThatStoppedListening`).
- *Done 2026-11-24 (`b6adf03`):* **two edits of one file in a row could leave Rider's copy of it at the earlier
  text,** while disk held the later one. `When_moving_the_types_of_a_file_one_after_the_other` failed so in two runs of
  four on 2026-11-24, and once on 2026-11-15: the second move answered "The file wasn't moved: Rider hadn't saved it".
  The cause, from the sandbox's logs and `tests/live_edit_race.py`, which reproduces it with renames: Rider takes in
  its own save as a change on disk (102 of 104 saves; it skipped the other two as its own), and at times its copy then
  goes back to the text before the edit (`ApplyEXTERNALDocumentChange` by `FileSystemDocumentSynchronizer`, some 30 ms
  after the save), as if it had read the file before the frontend wrote the new text; that part is inferred. The save step after
  an edit now reconciles a copy that went back while its file holds the edit's text, and logs "went back to an older
  text" each time. Left open: a copy that goes back before the save step first looks counts as saved, and stays so
  until the next call's disk sync reconciles it.
- *Done 2026-11-24:* **"Royder took most of an hour to open a worktree's solution"** (`unanswered-in-cloyd`, a
  worktree of `~/.claude`). It opened in 28 to 56 s each time, six times between 09:34 and 11:05: the private Rider
  closed after 10 idle minutes, and the agent called every 11 to 17 minutes, so nearly every call was a cold start.
  Two answered "still opening": one open ended 1 s past the 55 s deadline, and one call came 4 s into an idle close,
  waited for it, and then started a new Rider. The agent took "still opening" as a reason to fall back to grep. Now:
  30 idle minutes (`idleSeconds`), and the answer says opening takes about a minute and to retry in half a minute.
  Left open: a call that comes during an idle close waits for the close and then a cold start.
- *Done 2026-11-24 (`3225eb8`, `c89f915`, `c46c236`, primary `c46c236` installed 15:10):* **every managed worktree
  answered "still opening" for 10 to 40 minutes, then "Access is denied"** (compze-agent-rep, a JAStudio worktree,
  tessaging-and-taggregates, surrogate-session-ids). Three faults:
  - **An open waited for every sibling backend** in `RiderBackendCluster.WaitForRouting`. Two couldn't be verified: a
    worktree `git worktree remove` had unregistered while its backend held the folder, and one deleted while open. So
    each open ran out its four minutes though Rider had the solution ready in seconds. Now an open verifies its own
    backend only, and the timeout names the backends it couldn't verify.
  - **`close_worktree` refused a worktree Git no longer lists** (from cloyt-owner-rep): "Expected a configured main
    checkout or one of its linked worktrees.". Now it closes what Royder has open for the solution;
    `verify_on_demand.py --check-unregistered-close` checks it.
  - **`RiderProcessIdentity.IsAlive` threw "Access is denied"** for a reused PID now held by a process this user may not
    open: the maintenance loop's warnings all day, and after the private Rider's processes were ended, the primary
    failed to start until `current.json` of the dead run was moved aside (`current.json.dead-150546`). Now such a
    process counts as not ours.
  Learned restarting it: `Stop-ScheduledTask RoyderPrimary` ends the console wrapper and leaves `Royder.Primary.exe`
  running; end the process itself. `verify_on_demand.py` left its private Rider running after a failed run, holding
  its ports; end it before the next run. Its calls now retry "still opening", as an agent does.
- *Done 2026-11-25:* **Severities in Compze's managed worktrees that Magnus's Rider doesn't show** (from
  xunitbdd-scenario-once, twice: `get_diagnostics` reported `ReplaceWithPrimaryConstructorParameter`, which Compze's
  settings hide, `InconsistentNaming` at warning, which they lower to suggestion, and `DateTimeCE` against the `CE`
  abbreviation; once it made the agent revert a correct rename). First thought to be the private Rider ignoring the
  layers a solution injects; it applies them. Two other causes:
  - **Compze's solution settings inject a file that isn't there.** ReSharper resolves a relative injection path from
    the hosting settings file itself, as if it were a folder, and prefers it to the absolute path
    (`RegisterInjectedMounts.SynchronizeHostLayer_ReadCurrent` in `JetBrains.Platform.Shell`). Rider writes a sibling
    as `..\X`: Magnus's global file injects `..\..\..\Shared\vAny\MyResharperSettings.DotSettings`. Compze's
    `edcfb17e4` (2026-06-22), moving the solutions to the repository root, wrote `CompzeResharperSettings.DotSettings`
    where `..\CompzeResharperSettings.DotSettings` was needed, in all 18 `*.slnx.DotSettings`. So the layer has applied
    in no Rider since. Magnus's to fix in Compze. In the probe, the fixture solution injecting `..\ProbeLayer.DotSettings`
    hid `ConvertToPrimaryConstructor` in the private Rider, and `ProbeLayer.DotSettings` without `..\` did not.
  - **The private Rider had none of Magnus's global settings**: not his `Rider2026.3/resharper-host/GlobalSettingsStorage.DotSettings`,
    nor the `MyResharperSettings.DotSettings` it injects, which hold the same three settings and hide the Compze bug in
    his Rider. Since `7557016`, `New-HostPlan` injects the everyday global file and the files it injects into the private
    profile's own global file, in Rider's order, the global file over its injections. `verify_on_demand.py
    --check-global-settings` checks it with an everyday APPDATA of its own.
  - Learned: the first diagnosis compared the private Rider with the sandbox Rider, whose global settings file holds a
    copy of Magnus's settings, 395 KB, so the sandbox showed the same severities without the layer. A backend log records
    an injected file it loads as `SettingsStorage(UserInjected::File::<path>)`. `ilspycmd` (a global tool now)
    decompiles ReSharper's assemblies when sherlock's connection drops.
- *Done 2026-12-07 (`ceede9b`), by the fix of its cause, "Closing one worktree's project in the private Rider cut the
  calls in flight" under Known bugs: no backend holds the private Rider's base port any more.*
  **A call in the window after the private cluster's primary backend closes gets "Solution … not found"** (from
  optimize-royder, 2026-11-25 00:05: `get_symbol_info` with its absolute `ReSharperMcp.sln` answered "not found.
  Available solutions: 'ClaudeTooling'", the next call "still opening" for over two minutes). When the backend on the
  cluster's base port closes, a peer takes the port, and the other peers' registrations are restored only by
  `RiderBackendCluster.WaitForRouting`'s repair at the end of that close. A call forwarded before then gets the new
  cluster primary's refusal verbatim, and the primary, finding no health row, invalidates the worktree: the next call
  closes a healthy backend and opens it cold. On 2026-11-24 the repair never ran at all, since its sibling check waited
  for a backend the primary could not identify (fixed in `72f6d97`); the window remains. Again at 02:18 the same night:
  `get_symbol_source` with the main checkout's absolute `ReSharperMcp.sln` answered "not found. Available solutions:
  'ReSharperMcp'", and the next call "still opening". Better: on that refusal for
  a live backend, repair the registration and forward once more, instead of invalidating.
- **The private Rider's JVM ended while closing one worktree with two others open** (found 2026-11-25, 04:22). The
  primary logged "Worktree maintenance: The private Rider JVM stopped while closing a project with open siblings"
  (`SharedRiderHost`) while closing `surrogate-session-ids`. In run `5bdae639…`, `idea.log` shows the closing backend
  "exited by request with exit code 0" at 04:22:10.057 and ends 100 ms later, with no shutdown of the JVM's own logged.
  There was no Windows Error Reporting event and no `hs_err` file, so it was ended or exited quietly. A new run started
  at 04:24, and every worktree that was open in it was reopened cold. Not known yet: what ended it. Look first at what
  the supervisor recorded of the JVM's exit at 04:22.
- **The supervisor's record of the private Rider's processes grows without bound** (found 2026-11-25). `Supervise.ps1`
  keeps every process ever seen in the job in `observed` and writes all of it to `state.json` at each change of
  membership; the primary parses that file every 150–250 ms while a close waits for workers. After 90 minutes: 23,628
  processes, 2.9 MB, mostly `git` (14,275) and `conhost` (8,768) that the private JVM starts, about 2.6 a second.
  Serializing it takes 100 ms in PowerShell now; a day would make it about 30 MB. Only live members and their
  ancestors are needed (`RiderGeneration.Unreleased` walks up from live members): prune the rest at each enumeration.
- *Done 2026-11-25:* **every close in the private Rider took four minutes and failed** (finding-holders-cheaply and
  tooling-with-magnus, 23:47 to 23:52 on 2026-11-24: `close_worktree` answered "The operation timed out." though the
  backends had exited). The primary told which backend served which solution from two lines of each backend's log.
  The backend that opened `~/.claude` at 22:38 logged its solution but not its port, so the primary never identified
  it: its own open waited out four minutes and failed, cleanup failed too, and from then on every close waited four
  minutes for that sibling to route, failed, and was refused at each retry, "Unassigned backend PIDs: 196328". The
  closed worktrees stayed in the primary's list for good. Rider also keeps a backend's log, verbose in the private
  Rider, in seven files of 50 MB, and one backend wrote 150 MB in 90 minutes: its first lines would have gone in about
  three and a half hours. Now each backend says who it is: `internal/status` gives its process ID and marks its local
  solutions, and the primary asks the ten ports of the private cluster. `close_worktree` answers by the deadline,
  `Closed` only once the backend and its workers have exited, else `Still closing`; the maintenance loop takes each
  worktree on its own; each close is logged with its duration. The third fault of the log-reading identity, after
  rotation (below) and the missing line.
- *Done 2026-11-24 (`4400e24`, installed 19:41):* **a busy backend's rotated log hid what it served** (tessaging-and-
  taggregates, all evening). The primary read only `backend.….{pid}.log` for a backend's solution and port; after
  rotation they were in `.1.log` and on. The backend was the private cluster's primary, so every open waited out its
  four minutes, and a close refused, "Cannot identify the current backend … Unassigned backend PIDs: 96428". Now
  all of a backend's logs are read, oldest first. To install it, the primary was restarted to clear a journal the bug
  had stuck.
- *Done 2026-11-24 (`2f2fd8e`):* **a Compze worktree answered "still opening" for 20 minutes** (state-store-in-tables,
  through optimize-royder). A build in the worktree made the private Rider reload all 117 of its projects in the
  middle of the warm-up (19:59:30 to past 20:02), and its source generators, which the warm-up waits for, waited for
  that. The four-minute deadline, counted from the first call and covering the time queued behind another worktree's
  open, failed the warm-up twice and closed the project; each next call opened it cold again. Once the build had
  ended, it was ready in 2 minutes. Now Rider gets 4 minutes to open the solution, counted once nothing is in its
  way, then 15 minutes to load, index and generate it, and "still opening" says how long the warm-up has run and what
  it waits for (`WarmUp`). Left open: serving a call before the source generators have run, with a note, which would
  have answered sooner; unsafe while Rider reloads its projects, as it did here, with indexing reported done. The
  primary's own log lines carried no time, so the timeline had to come from the backends' logs: they do since
  `9a00ffd`. Installing it met a third fault, fixed in `5eb7e8d`: the private Rider reset a `/health` connection
  under load, the primary's own `/health` answered 500, and the update gave up; the warm-up polls the same health.
- *Done 2026-11-24 (primary `b6daf05` installed 22:00; `41cc064`, `5f7c8b4`):* **a Rider update stopped every on-demand
  open** (surrogate-session-ids, "Private Rider start failed: Staged tools or Rider version does not match the
  configured pin"). Magnus let a security update force-close Rider at 21:39, 263.7307.325 to .355. The management
  plugins were pinned to .325 in three places by hand. Installing the rebuilt package then met two more faults: every
  call's failed open left a journal entry, and the dead run stayed 'Failed', so the update waited for projects open
  nowhere. Now the build stamps the Rider it compiles against into both plugins, the update counts a dead private
  Rider's projects as closed, and the start failure says Rider was updated and what is needed. Left open: on-demand
  opens still stop at each Rider update until a package is built, verified and installed: about 20 minutes by hand.
- *Done 2026-11-24 (`7a916f5`):* **`inspect_code` with `changedSince` failed on "git rev-parse timed out after 15s"**
  under heavy load (tessaging-and-taggregates); a retry ran into the 55 s answer deadline, and folders in `filePaths`
  worked. The rev-parse only found the work tree's root, which `SolutionRoot` knows: gone. A git timeout now says to
  retry or name the folders.
- *Installed 2026-11-24 18:09, primary `f9318d9`:* `baa5512`, a `solutionName` that isn't the
  worktree's says whether the file is missing or unlisted; and `f9318d9`, the private Rider's worktree identity query
  (fsutil) gets 20 s and a second try, and its failure is logged. Two opens failed with "HTTP 409: Cannot establish
  the worktree's filesystem identity" under load, one a reopen after a `.slnx` edit. A background loop installs it
  once no managed project is open.
- **A primary update waits until no managed project is open,** which on a busy day may not come until evening: at
  15:40 on 2026-11-24 six agents had worktrees open. A fix for two blocked agents then waits on six working ones, or
  closes their projects by force, a cold start each. Better: an update that hands the private Rider, and its open
  projects, over to the new primary, so only the primary restarts.
- *Done 2026-11-24 (`bb98d23`):* **a rename landed at old offsets and corrupted a file** (`unanswered-in-cloyd`):
  `KindOfUnansweredItem WaitingForYourGo` became `KinSuggestionsm WaitingForYourGo`, after a script had rewritten the
  file while the private Rider was opening the solution. Rider's frontend applies the backend's edit at the backend's
  offsets to its own copy: the two copies disagreed. `tests/live_edit_after_disk_change.py` reproduced it in the
  sandbox on its first round, with a rename sent as the file is written. On a desktop Rider a 0.5 s pause was enough to
  avoid it. Now: before an edit, 100 ms for the watcher and a rescan of every suspect. After the save, a WARNING in the
  answer when the file doesn't hold the edit's result. Left open: a file the edit touches that the call doesn't name
  and the watcher didn't report, such as one changed while the private Rider was still opening, isn't rescanned. If
  the warning recurs, rescan every file the edit will change, once the tool knows them.
- *Done 2026-11-24 (`92805e0`):* **a project added to a worktree's `.slnx` left Royder with 2 of its 30 projects**
  (`surrogate-session-ids`). The private Rider reloaded the solution with the projects the edit touched only:
  `rename_symbol` refused, files were "in no project", and `reload_projects` found neither their projects nor the
  `.slnx`. Now the primary reopens a managed project whose solution file changed since it was ready;
  `verify_on_demand.py --check-solution-edit` checks it. Left open:
  - **`reload_projects` refuses a `.sln`/`.slnx`** ("No project found"). It could reload the solution, or say how.
  - **A desktop Rider takes in an edit of the solution file late:** the sandbox did nothing for over a minute, until a
    call named the file and its rescan made Rider reload. `DiskChanges`, in the host, reports source files only; the
    solution and project files could be rescanned as they change.
- *Done 2026-11-24:* **a worktree's solution answered "still opening" for about 40 minutes** (`publish-reuses-a-passed-run`,
  11:28 to past 11:50). The private Rider had it indexed, with its source generators ready, from 11:11. But the
  primary's opens failed, in its log: "Supervisor did not confirm fresh job membership after close", then "Cannot
  confirm removal is safe … 7 dotnet PIDs", each with a conhost. The job's record shows all seven as children of one
  `dotnet` a backend had started: MSBuild's reusable worker nodes, by all signs, which outlive their build by up to 15
  idle minutes. Now: the private Rider runs with `MSBUILDDISABLENODEREUSE=1` (`HostProfile.ps1`). Not understood yet:
  why an open of a solution Rider already had ready went through a close at all. The primary logs only warnings, which
  don't say. The maintenance loop failed with the same "fresh job membership" error meanwhile, under heavy load from
  three specification suites at once.
- *Done 2026-11-26:* **the deletion specifications failed under load,** for two causes, which
  `tests/live_deletion_under_load.py` reproduces with the sandbox's Rider held to two cores shared with four busy
  processes. Rider's frontend answered a rescan and then didn't pass the deletion on before the 10 s wait ended, in 1
  of 40 rounds, or another 1 of 24: the disk sync now asks it again each second, and it passed the deletion on within
  4.2 s in 60 of 60. And the specifications called within a millisecond of the change, before the file watcher had
  reported it, which took 33 to 247 ms under that load (1 to 12 ms idle): they now wait for the watcher's report,
  through `/health`'s `pendingDiskChanges`, as an agent's next call, seconds later, always does. Before that fix:
- **`When_a_file_declaring_a_type_is_deleted_on_disk.find_usages_by_name_reports_the_symbol_was_not_found` found the
  deleted type 10 seconds later,** once, in the runs before the first fix. It recurred on 2026-11-24 at 03:34, in one
  run of three: `search_symbol_by_name_finds_no_declaration` got "DrawingStencil — 1 results" right after the deletion.
  On 2026-11-24 evening `get_file_errors_reports_the_unresolved_type_in_the_referencing_project` failed in one of
  optimize-royder's runs, then twice in a row in royder-agent-rep's, with the machine's CPU at 100%: "0 diagnostics"
  and the note "deleted on disk, still in Rider's project model" after the 10 s wait. It passed the third time.
  On 2026-11-25 at about 01:55 `search_symbol_by_name_finds_no_declaration` failed so twice in a row in
  optimize-royder's runs, in the full run and then with the class alone, with the CPU at 60% (a VBCSCompiler busy),
  and the class passed in the two runs after.
  On 2026-11-26 the linked file's specification failed so too, in a run of the specifications outside Refactoring:
  in `When_a_linked_compile_item_is_deleted_on_disk`, `list_symbols_in_file` on the linked file answered "0 symbols",
  where the specification expects `class StencilPattern`, and two of its facts failed. The class passed 3 of 3 run
  alone.
  On 2026-12-03 it failed so in 3 of 5 runs on indexer-usages merged with main (`84efe59`): once in the full run, and
  in 2 of 4 runs of the class alone. Run alone on main at `26f23b4` it passed, once. Each time one fact failed, the second
  or third, at its first call. In the full run that call, `list_symbols_in_file` on the linked file, came 8 ms after
  the previous fact had restored the file, and answered "0 symbols" in 31 ms: its disk sync found nothing to wait for.
  *Fixed 2026-12-03.* At the bad answer the project item and PSI source file were valid. The document held all 55
  characters of the restored file, the PSI tree held zero, and `IProjectFile.IsMissing` was true. The watcher had
  reported the restore and `DiskSyncState.Absent` still held the settled deletion. Rebuilding the caches before Rider
  registered the restore left the tree empty. Disk sync now rescans and waits for the project item to be present.
  The regression specification restores a linked file in a directory Royder's watcher ignores after a tools
  swap has collected unused documents. Its first named read must find the restored declaration.

The pilot's questions, answers and grading are among Cloyt's measurements of usage, which `codex-tooling-owner`
maintains.

## The rename to Royder

Magnus, 2026-11-19: Royder MCP is the preliminary name (see `CLAUDE.md`). When it is final, everything that isn't hard
to change takes it. Two things keep what they have:

- **The plugin id,** `dev.magnus.dotnet-analysis-and-refactoring-mcp`. The Marketplace knows the plugin by it: a new
  id would be a new listing, which installed copies don't update to.
- **History:** past `CHANGELOG.md` entries and commit messages.

The rest, in this order:

1. **One plugin release:** the assemblies, namespaces and project names, the development tools and specifications
   included, the Kotlin package, the README, the Marketplace display name in `plugin.xml`, and the status-bar widget.
   The host's assembly name changes with it, so it takes a restart of Rider.
2. **The plugin folder,** in step with the symbol linker's session, whose sandbox copies it (see "What the symbol
   linker relies on" in `CLAUDE.md`). First check in the sandbox that Rider cleanly replaces a plugin whose zip has a
   new root folder under the same id. *`%LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp` moved to
   `%LOCALAPPDATA%\Royder` on 2026-12-08* (CLAUDE.md, "Royder's folders"). What is left of that: **delete the
   junction the old folder became** once the symbol linker copies the tools builds from `%LOCALAPPDATA%\Royder\tools`
   and every everyday Rider runs a host from 2026-12-08 or later, which read the primary's settings and the tools
   builds in Royder's folder; and the check in `EverydayRider.InstallThePluginOf`, once the primary on this machine has
   moved.
3. **The `.mcp.json` key,** `dotnet-analysis-and-refactoring` → `royder`, in every project. Both keys reach the same
   URL, so it can roll out project by project. It renames every tool prefix, to `mcp__royder__find_usages` and so on,
   so permission settings, rules and skills that name the tools change with it: cloyt-owner-rep's part.
4. **The port variable,** `DOTNET_ANALYSIS_AND_REFACTORING_MCP_PORT`: a new name, no fallback, and a line in
   `CHANGELOG.md`.
5. **The GitHub repository's name,** on Magnus's word. GitHub redirects the old URLs.
6. **The clone folder, `C:\Dev\resharper-mcp`, and `ReSharperMcp.sln` with it,** when no session runs in it: this
   project's memory and session history are kept under the folder's path, and other sessions name the solution by
   `solutionName`.

## Coordinated Rider restarts

Magnus, 2026-11-19: Claude sessions will survive Rider restarts, and a tool in Cloyt, driven by its hub,
will restart Rider and put its solutions back on their virtual desktops. Agents are told why Royder is gone, and he
gets a prompt he can deny. Restarts can then happen almost any time, and an agent may request one, such as after a host
change. The design is Cloyt's. It reads `/health` before a restart,
for the solutions that were open, and after, for when they are indexed again. The development tools' `Screen/` code
for the virtual desktops, which it might have reused, is gone since 2026-11-26, when the sandbox moved to a desktop
nobody sees; git has it. What it means for Royder, talked over with its session,
`coordinated-rider-restart`:

- **A peer takes over the primary's port slowly.** The primary's server holds port 23751, which every session calls.
  When the primary's solution closes and other solutions stay open, Royder is gone for every session until a peer's
  watchdog finds the port free and takes it over, and it checks every 30 s (`McpShellComponent.TryPromoteToPrimary`).
  The simple fix is a check every few seconds. It doesn't help a restart of Rider, which ends every backend at once.
  It cost on 2026-12-02 in the private Rider: an agent's rename was refused for the 26 s between one worktree's backend
  closing and another taking the port, and the primary closed the agent's project as lost. Since `03c23c5` the primary
  sends a refused call again each second for up to 40 s, so the gap costs a wait, not a failure; the faster check, a
  host change, would cut the wait. Since 2026-12-07 (`ceede9b`) no backend of the private Rider holds its base port:
  the standalone primary does, and calls each backend at its own port. The takeover concerns the desktop Riders only.
- **Holding calls across a restart: not now.** A restart of Rider leaves no backend to hold them in: it would take a
  process outside Rider holding the port. Agents are told and call again; revisit if the failed calls turn out to cost.
- **Revisit what a restart's cost decided.** The host stays minimal (the developing-the-plugin rule) and the tools are
  swapped between calls (`dev_docs/swappable-tools.md`) because a restart was expensive. Once restarts are cheap,
  measure one, from closing a Rider until its solutions answer indexed again, and see whether each still earns its
  complexity. Swapping still saves the edit-and-test loop a restart per change, which is likely to keep it worth having.

## Headless Royder for agents' worktrees: a spike first

Magnus, 2026-11-19: "For tooling-owner and other projects to be able to fire off subagents on worktrees with full
royder support would be a fantastic boon." The aim: an agent in a worktree of its own gets the whole of Royder there,
without a Rider open on his desktop for it, taking memory and processor time. A Rider window per worktree was decided
against for that cost ("An agent Rider", under "Decided against"). The same host would give code intelligence with
Rider closed, in cloud sessions and in CI.

**The private Rider's share of the machine** (tooling-with-magnus, for Magnus's topic 344, 2026-11-29): about 11% of
all processor time from 19:50 to 01:50, while the machine ran at 85–94%; at 02:05 its four backends kept 8.4 of the
32 cores busy. What is done and what is left:
- *Done:* Git integration off (`602fd04`); solutions load with 8 MSBuild nodes rather than 16 (`f592bc8`), which also
  halves the nodes each reload starts anew, as the private Rider runs MSBuild without node reuse. Installed at 02:26 with
  every open solution closed, on Magnus's word forwarded by tooling-with-magnus; machine-steward coordinates the
  machine's load since, and may ask Royder to close solutions.
- *Restarts:* 00:03, 00:07 and 00:39 were the recovery from the heap exhaustion and two packages whose launcher
  changed what the private Rider runs with, which takes a restart; a tools deploy restarts nothing. Packages are
  installed once no project is open (`New-RoyderPrimaryPackage.ps1 -Install`) unless a fix can't wait.
- *Left to weigh:* how many solutions stay open, and for how long: 30 idle minutes since 2026-11-24, as agents called
  every 11–17 minutes and paid a cold start at nearly every call with 10. A cap on solutions open at once, closing the
  one unused longest, would bound memory and processors at the price of cold starts past it.
- *Done 02:55 (`e1a298b`):* no solution-wide analysis in the private Rider. Each solution's first full cycle took 253 s
  and 399 s for two ClaudeTooling worktrees, about 4,200 files, and it ran again after edits: two backends kept about
  2 processors with no call in flight (machine-steward). `inspect_code` leaves its inspections out and says so, and
  `get_diagnostics` lacks the warnings that need usages from the whole solution, such as unused public members.
  Better, when the machine allows: `inspect_code` turns it on for its solution when asked for those inspections, and
  answers that it is running until it completes.
- *To do:* each solution's backend process id in `/health`, for machine-stalls' attribution of load to sessions
  (machine-stalls-agent-rep, 2026-11-29). Until then it reads the primary's journal, `opened-<hash>.json` in the run
  folder the profile's `current.json` names, which is internal.

*Done 2026-11-29 (`602fd04`, installed at 00:38):* **the private Rider runs without Rider's Git integration**
(tooling-with-magnus, for Magnus's topic 341 on the git processes always running). In the recorder's log of process
starts, from 20:30 to 23:25 on 2026-11-28, the private Rider's Git4Idea ran 6,161 of the machine's 40,640 git
processes, up to 984 in ten minutes, mostly `rev-list`, `config`, `log`, `status`, `worktree`, `for-each-ref`,
`reflog` and `stash`; in the first minutes after the install, with two worktrees opening there, none. The launcher
writes `Git4Idea` into the profile's `disabled_plugins.txt`; IntelliJ leaves out the optional modules that need it.
`verify_on_demand.py` passed on its second run; its first failed as `git worktree remove` of a worktree open in the
private Rider couldn't delete the folder ("Invalid argument"), which nothing held a moment later.

**Next, a refactoring (royder-agent-rep, 2026-11-28): the private Rider's two management plugins move out of
`experiments`, as its launcher did to `src/Royder.Primary/Hosting/Launcher` on 2026-11-28.** Every primary package
builds and ships `experiments/RemoteCloseWorktree`, the lifecycle plugin, and `experiments/RemoteRoslynPatcher`, the
Roslyn patcher (`Stage-SharedRider.ps1`), so they are product code too. Their folders mix what the package ships with
the experiments' checks and findings (`Check.py`, `CheckProjectStores.ps1`, the READMEs' results): split those, and
decide whether `RemoteCloseWorktree`, which opens worktrees too, keeps its name, plugin id and Java package. The
fixtures `verify_on_demand.py` and `verify_source_generator_readiness.py` read from
`experiments/HeadlessRoslynPatcher/FixtureChecks` go to `tests/headless` with them.

What is known (2026-11-19):

- **Rider's lightweight backend is no way to it.** `Rider.LightweightBackend.exe`, new in 2026.3, runs beside each
  solution's backend with 66 of the full backend's 143 zones, no `DaemonZone` and no `SweaZone`. It holds only the
  documents open in editors, which the frontend sends it, and no projects. `ZoneMarker` keeps the host out of it.
- **ReSharper's command line tools ship the platform.** The `jb` global tool (2026.3.0.1, installed here) is the whole
  engine on .NET 10, 648 MB, inspections included, with the framework InspectCode and CleanupCode are built on,
  `JetBrains.CommandLine.Products`. `jb inspectcode --eXtensions` loads extensions, but InspectCode does one job and
  exits: a server needs a host program of its own on that platform.
- **What it would save, and what not:** the window, the desktop, the frontend's work, and the lightweight backend's
  300–400 MB. Not the solution: a loaded, indexed one likely weighs what a `Rider.BackendHost.exe` does, 1–1.5 GB
  here. Unmeasured.
- **What the tools would need a second way of doing:** what goes through Rider's frontend, such as the rescans
  (`Disk/Rescans.cs`), the saves after an edit (`Disk/UnsavedDocuments.cs`) and the main-thread tools' dispatch. With
  no editors, the disk sync may get much simpler.
- **The license: no concern for our own use** (Magnus, 2026-11-19): his JetBrains subscription covers every tool they
  make. Publishing the headless mode is another matter: the command line tools are free, so it would give anyone the
  whole of Royder without a JetBrains license. Their terms get checked before it is ever published.

cloyt-owner-rep's requirements for the design (2026-11-19). Its subagents in worktrees build with `dotnet build`
today, and go without Royder:

1. **The same tools, routed by path.** A subagent calls the same `mcp__dotnet-analysis-and-refactoring` tools with a
   file in its worktree, and the call reaches that worktree's host. No second MCP server per worktree to configure: an
   agent can't add one to its own session. The routing that exists may carry it: a call that names files already goes
   to the solution holding them most closely, and a headless host could register with the primary as a peer does.
2. **Started on demand.** The first call that names a file in a worktree with no host starts one, and says it is
   indexing until it's ready, rather than failing. An explicit start as well, to warm one up before a subagent begins.
3. **Stopped when unused,** after some minutes with no call, and at once when its worktree is removed. A host must
   never outlive its folder, holding files that block `git worktree remove`.
4. **Machine-wide memory decisions belong to the human or agent coordinating the machine.** Magnus revised the
   original spike request on 2026-11-22. Royder owns the lifetime of its private projects and processes. Its clients
   can request a warm-up or close a worktree. It releases idle projects automatically.
5. **Separate from Magnus's Rider.** A host never writes into the solution's `.idea` folder or the user settings his
   Rider reads, so the two don't fight over the main checkout.

It offers the hub, Cloyt's resident server, which already runs long-lived processes for agents such as
session hosts, as the owner of the hosts' lifecycle: ours to weigh against Royder owning it. It matters most when no
Rider is open, and so no primary to route through.

The spike, before any design:

1. A console host on the `jb` package's platform that opens one worktree's solution headless and answers
   `search_symbol` and `find_usages` over HTTP.
2. Measured on this repository and on a large solution, such as JAStudio or Compze: the time from start until indexed,
   cold and with caches, and the memory it holds.
3. A report to Magnus, with what a design would be: how agents start and stop a host, which port each gets, how a
   call reaches it, how it meets cloyt-owner-rep's requirements, and what of the tools moves behind a seam between
   the two hosts.

The spike's first round, 2026-11-22, by the Codex helpers, each on an independent
question, as gpt-collaborators advised; `headless-royder` coordinates, reviews and merges. Each experiment's README says
how to run it and what it found:

- **Our own program boots the engine headless** (`experiments/HeadlessHost`, royder-codex-2). It calls
  `CommandLineProductMain.Main` with `isLiveSession: true`, owns the dispatcher and the solution's lifetime, and its
  find-usages answer matched Rider's. A second query in the same process: 34 ms. Loading and indexing, cold and
  warm, on a quiet machine (about 40% processor use): this repository 13 s and 11 s; a copy of Compze.AllProjects
  (125 projects) 40 to 46 s cold, at 72 to 83% processor use, and 28 s warm. On a busy machine, near 90%, warm took
  19 s and 49 s. Memory once indexed: the engine 0.7 to 1.2 GB private; with the MSBuild and .NET workers it starts while
  loading projects, 1.27 GB on Compze, so a budget counts the process tree. An edit on disk is seen only after
  `IFileSystemTracker.CommitChanges()`, even with the tracker enabled. Loading projects with `--no-build` still writes
  `obj\**\*.assets.cache` in the checkout, so a host only loads its own worktree.
- **Royder's unchanged host loads in `jb`'s engine** (`experiments/HeadlessExtension`, royder-codex-3): as an
  InspectCode extension from a local feed, on .NET 10 and 11, with its components constructed and
  `list_symbols_in_file` answering. An extension can't add a `jb` command of its own, and in an InspectCode run file
  tracking is off, so the route stays a reader: our own program is the host for editable worktrees.
- **What only Rider gives** (`dev_docs/headless-royder/rider-dependencies.md`, royder-codex-1): every ReSharper type
  Royder uses ships in `jb`. Rider alone gives the frontend's rescans and saves, its document operations and project
  reload executor, and the text controls `complete_at` and `apply_quick_fix` use; `jb` has a candidate for each.

**The design, as decided so far** (headless-royder, 2026-11-22, on royder-codex-1's proposal,
`dev_docs/headless-royder/design-proposal.md`, which gives the alternatives and their tradeoffs):

- **Deployed on Magnus's machine, 22 November 2026.** `RoyderPrimary` starts the standalone primary at sign-in.
  Agent clients and the symbol linker use port 23751. Ordinary Rider serves its solutions on the cluster at
  23761. The private shared Rider has a separate cluster for managed checkouts. The coordinated cutover restored
  and indexed all seven ordinary solutions. An existing agent then opened its worktree on demand through the
  original URL. [Setup, operation and verification](headless-royder/standalone-primary.md)
  - The symbol linker now waits for its first solution when the primary is cold (`a2a37a4` in ClaudeSymbolLinker).
    Its isolated sandbox still uses 23861.
- **Routing by the worktree** precedes the only-solution shortcut for calls naming files. An absolute path in a
  trusted main checkout or its linked worktree can start its project in the private Rider. Ordinary Rider takes
  precedence when it has the same checkout open.
- **Starting on demand:** one start, deduplicated by worktree and solution, from a call's first file or an explicit
  start. The call that starts a host waits for it up to about a minute, and answers that it is indexing, with the
  solution's path, past that; no edit is queued. Agents handle "retry" poorly, so most first calls should just take
  longer.
- **Stopping:** after ten idle minutes, counted from real calls, and at once when the worktree goes. A plain
  `git worktree remove` failed once the solution had loaded, on the Roslyn worker's working directory; with the
  worker's directory patched, it succeeds on its first try (royder-codex-1, below). The removal ends nothing by
  itself: an engine went on to announce its solution indexed after the worktree was gone, so the host must notice
  and stop.
- **Resource ownership.** One private Rider JVM shares its frontend across managed worktrees. Each worktree owns
  a backend and workers that can be released independently. Machine-wide scheduling belongs to the human or agent
  deciding which work should run. The recorder-based policy investigated in round 4 was superseded on 2026-11-22.
- **Files.** The private host uses the real solution, project and source paths, including for edits and MSBuild's
  `obj` files. Its IDE project stores, caches, settings, temp and logs live outside the checkout. This also covers
  trusted main checkouts, requested by Magnus on 2026-11-22 so ordinary Rider windows can be closed when he is
  not looking at the code. Only linked worktrees can be removed by `remove-worktree`.
- **The host is Rider's own headless server,** `remote-dev-server.exe`'s JVM, started directly through Java with a
  private profile, and no client ever connected (Magnus, 2026-11-22, on the recommendation from its rounds 6 to 8:
  "Sounds good. Let's do it."). Royder's plugin runs in it unchanged, the editing tools included, so the tools need no
  second implementation, and it runs under his Rider license. Its backend registers with the primary as a peer.
  - **One shared server for agents' worktrees** is the direction Magnus chose on 2026-11-22. This machine has
    repeatedly run short of memory with 96 GB installed. A separate server for this repository used about 4.3 GiB
    of private memory after indexing, including 1.8 GiB for its JVM. In a shared server, each worktree still has
    its own .NET backend and workers. On this repository, closing the second worktree released those processes
    while the first kept serving. The measurements and the remaining external-removal issue are below.
  - What it needs is in "Rider's own headless host" below: the Roslyn worker out of the worktree
    (`experiments/RemoteRoslynPatcher`), no tracked file changed in the worktree, nothing listening beyond loopback.
- **Our own program on `jb`'s engine** (`experiments/HeadlessHost`) leaves the design, decided with the host above:
  kept as an experiment for cloud sessions and CI, where no Rider is installed. With it go the four abstractions the
  tools would have chosen between per host; they come back if that host does.
- **Royder owns the hosts' lifecycle;** the hub may ask it to warm one up or stop one, as any client may.

The second round, under way:

- **royder-codex-2, done:** its program hosting Royder's unchanged host and tools, on port 23910
  (`experiments/HeadlessHost`, "Serving the unchanged Royder plugin", with `Check.py`, which repeats every case).
  - **Between calls:** an edit to a file is seen on the next call, through `DiskSync`'s reconcile. A new file, a
    deleted one and a moved one are not: the rescan's `RdCall` is unbound headless, and a new file costs the call
    `DiskSync`'s 10 s wait. `IFileSystemTracker.CommitChanges()` drops a deleted or moved file's symbols but leaves an
    empty project item; `reload_projects` on the owning project, 0.3 to 0.6 s, makes each case right. The same held
    in a project of this repository's solution, with Magnus's Rider open on it beside the host, and Rider had each
    case right afterwards (`Check.py all --paired`).
  - **The proposed headless way, unbuilt:** keep the reconcile; for files added, deleted or moved, commit the tracker,
    reload each owning project once, and check its items before answering; skip the rescan.
  - **Edit tools:** `fix_usings` works, and the engine's own transaction saves the file, before Royder would ask a
    frontend to. `rename_symbol` answers `UnsupportedLanguage` and `move_type_to_namespace` fails to initialize, both
    changing nothing: the C# refactorings' zone marker needs `ICodeEditingZone`, absent headless, so the base helpers,
    which support no language, are chosen. InspectCode's daemon logs "Unexpected transaction in command line" at an
    edit: a host that edits needs another daemon.
  - **The zones, its round 3** (`Check.py zones`): asked for through the SDK's zone activator
    (`IActivateDynamic<T>`), `ExternalSourcesZone` runs headless, and `get_symbol_source` then gives a compiled type's
    metadata view. `ICodeEditingZone` doesn't: the platform's `ZoneLicenseChecker` refuses it in the command line's
    product, so rename and move stay unsupported. The check is never to be bypassed.
  - **The daemon and the edit tools, its round 3, done** (0f84a91, `experiments/HeadlessHost`, "Editing tools on
    the fixture" and "Choosing the daemon for an editing host"). An editing host uses the platform's ordinary
    `DaemonImpl` and `DaemonThread`, chosen over InspectCode's with `IHideImplementation<T>` and no overrides: the
    same `get_diagnostics` and edited bytes as InspectCode's daemon, without its "Unexpected transaction" log, and
    with solution-wide analysis completed, which InspectCode's hadn't after 15 s. `generate_members` and
    `format_file` save real edits headless. Rename and move (refused before any change), the quick fixes (none listed,
    none applied, by either tool) and completion (no candidates: its providers need `ICodeEditingZone`) don't. No
    supported way was found to give the command line's product a license for the editing zone; nothing was signed in
    to, contacted or written. The update check is off in its launcher (`JETBRAINS_NO_CHECK_FOR_UPDATES`).
  - **The Roslyn worker's patcher, loaded by default, its round 4, done** (9ba4edd, `Check.py worktree-removal`):
    a plain `git worktree remove` of a worktree a host serves succeeded on its first try, while indexing (1.3 s,
    finishing 4 s before the host reported it indexed) and while idle after a real query (0.7 s), with the Roslyn
    worker alive across it. The host's binaries, caches and the caller must be outside the worktree.
  - **Which product can take a real license, done** (eb07e99, offline, `experiments/HeadlessHost`, "Which product can
    use a real license?"). InspectCode's licensed entity has no account, license-server or key source, and its options
    none either. ReSharper for Visual Studio's registers all three, and Rider's frontend has them in Manage Licenses;
    Rider's .NET backend has none, as its license is the frontend's. Nothing found lets the command line borrow a
    running Rider's or Toolbox's license. So the editing zone headless takes either a product that holds the license,
    such as Rider's `remote-dev-server` (royder-codex-1's round 6), or an integration JetBrains supports.
- **royder-codex-3, done:** every read tool's answer headless against Rider's
  (`experiments/HeadlessExtension/read-tool-results.md`): 18 of 30 cases the same, 10 different, 2 failed. The
  navigation, search, hierarchy, flow and file-error tools match. Missing headless: quick fixes, completion items, a
  compiled type's decompiled source (no C# metadata translator) and rename (`UnsupportedLanguage`), because
  InspectCode's composition leaves out `ICodeEditingZone` and `ExternalSourcesZone`, though their assemblies ship.
  Severities differ (UnusedMember a warning in Rider, a suggestion headless), and `changedSince` took 10 s headless
  against 0.4 s, waiting on the Rider-only rescan.
- **royder-codex-3, done:** settings parity (`experiments/HeadlessExtension/settings-results.md`, with
  `Check-Settings.ps1`, which repeats it).
  - **The severities come from Magnus's personal settings.** Rider's global settings file injects
    `%APPDATA%\JetBrains\Shared\vAny\MyResharperSettings.DotSettings`, which raises `UnusedMember.Global` and
    `MemberCanBeInternal` to warnings. This repository has no solution or project settings files.
  - **How a host should get them:** a private global settings file of its own that injects the personal file, as
    Rider's does; an injected file is mounted read-only. The experiment injected a copy. Not `--profile`: InspectCode mounts a profile above everything, so a personal indent
    overrode the repository's `.editorconfig`; injected, the repository's won, as in Rider.
  - **Not all explained:** with the personal settings, a headless `inspect_code` gave Rider's three warnings and three
    findings more, which its solution-wide analysis had stored and Rider's didn't report for that file.
  - **EditorConfig** applies the same headless and in Rider. **Line endings:** headless gives disk's, CRLF included;
    Rider turns them to LF in its documents (`RiderDocumentOperationsImplCore`).
- **royder-codex-3, round 3, done:** routing between two headless hosts, with Royder unchanged, on worktrees of one
  repository (`experiments/HeadlessRouting`, with `Check.py`, which repeats it, and `answers.txt`, the answers as an
  agent reads them).
  - **What works today:** both register and `list_solutions` tells them apart by segment; a call naming an absolute
    file reaches that worktree's host, and an edit through the primary changes the peer's file only. A relative path
    two solutions hold is refused as ambiguous, and one outside every solution is refused by the router.
  - **What the design must change:** with one solution open, every call goes to it, a file in another worktree
    included: after `DiskSync`'s 10 s wait it answers that the file is in no project, with `isError` false. A
    worktree nested in another's folder, as Claude Code's `.claude/worktrees/` are, gets the same answer from the
    outer one's host: safe here, since no project of the outer one took its files in, but wrong. Routing by the
    worktree a path is in, before the shortcut, is what the design has.
  - **A dead peer stays registered:** seen with a killed host; a replacement on the same port registered and
    answered, and a host that exits normally deregisters at once.
- **royder-codex-3, round 4, done:** the dead peer is forgotten (7aad054, deployed 2026-11-22). `PeerSolution.Call`
  recognises CoreCLR's refused connection, and removes every solution on the port; the specification registers two
  on a socket that is bound and not listening. Its first version also changed the host, to close the race now under
  "Known bugs": held back, since a host change makes every later tools build wait for a restart of all the Riders.
- **royder-codex-1, done:** the engine's footprint, on a private copy of the fixture solution
  (`experiments/HeadlessFootprint`, with the scripts that measured it).
  - **A plain `git worktree remove` succeeds only before the solution loads.** From indexing on, git deletes every
    file, forgets the worktree, and fails on the empty folder that is left (exit 255). The Roslyn worker holds it:
    `RoslynExternalProcess` sets its working directory to the solution's folder. Ending that worker alone released it.
  - **The fix, built and tested in its round 3** (`experiments/HeadlessRoslynPatcher`): a headless subclass of the
    public `CommandLineSolutionProcessStartInfoPatcher` that gives the Roslyn worker alone a private working
    directory, loaded as a package as Royder's host is. A plain `git worktree remove` then succeeded on its first
    try, during indexing and idle, with the worker running. A source generator's member, a Roslyn analyzer's warning,
    the projects and the team settings were the same as without it. The fallback it no longer needs, a private copy
    of the solution file, would have changed the solution's identity, which its settings and Royder's routing hang
    on.
  - **What it writes:** 7 files in each project's `obj`. `DisablePackageAssetsCache=true` stops the `assets.cache`
    one, with the same usages found; 18 remain. Nothing in Magnus's JetBrains folders, and existing settings files
    untouched. The caches, settings, temp and logs go where they are redirected.
  - **What outlives it:** nothing, whether the engine exits or is killed. Two loopback listeners per host, for the
    MSBuild and Roslyn workers, and nothing listening outside the machine.
- **The engine's connection to JetBrains is its update check** (royder-codex-1, 2026-11-22, round 3). About 2 s after
  start, before loading projects, `UpdatesManager.CheckForUpdatesImpl`, on a thread of its own, fetches
  `https://www.jetbrains.com/dotnet/updates/dotnet.Updates.xslt` (served through Amazon CloudFront). The request may
  carry license details, but the answer it reads is the update list: not a license check, nor feature flags or usage
  statistics. With it failing, a host indexed and answered `find_usages` as before; held unanswered, it gave up
  after 10 s while the projects went on loading. `UpdatesManager` honours `JETBRAINS_NO_CHECK_FOR_UPDATES`, which
  stopped the request: a headless host is to set it.
- **Rider's own headless host, `remote-dev-server.exe`** (royder-codex-1, round 5, read only,
  `dev_docs/headless-royder/rider-remote-dev-server.md`). A licensed route to the whole of Royder, editing included,
  with Royder's plugin unchanged, if a host with no client allows the editing zone. Its `run` opens a project with no
  client connected. Its license is checked on the client at connection, so what a never-connected host allows takes a
  run to see. Its starter can hold several projects in one JVM; whether each solution gets a backend of its own, and so
  what a worktree costs, takes a run too. Magnus, 2026-11-22, on whether a trial may use his license: "Of course you
  can use my license."
  - **Its round 6, done** (89f2dc6, "Round 6" in the same document): **a host that no client ever connected to runs
    Royder with the editing zone.** Both backends ran `ICodeEditingZone`, and a dry-run `rename_symbol` gave the right
    change. It ran on this machine, isolated as the sandbox Rider is, with Royder its own primary on 24941. A second
    solution joined the same JVM with a full backend of its own, as a peer of the first. Memory: 3.3 GiB for the
    first small solution, the JVM's 1.8 GiB included, and 0.66 GiB more for the second. One `stop` ended both. Not
    contained by the four IDE folder overrides: status files in the real `%LOCALAPPDATA%\JetBrains\RemoteDev`, which
    it moved out, and touched timestamps on `PermanentUserId` and `PermanentDeviceId`, which it restored.
  - **royder-codex-1's round 7, done** (8e08c5a, "Round 7" in the same document): the same host serving a worktree
    of this repository. Every editing tool worked as in Rider:
    - a committed rename across two files;
    - a namespace move with its file;
    - a quick fix and suggestions;
    - completion, with the same 134 items;
    - project reload, and the disk sync of an edit and of new files.
    The exceptions:
    - **A deleted file lingered** 12 s or more. Its build predated 4a3cd7f.
    - **A plain `git worktree remove` failed** on the Roslyn worker's working directory, and the host wrote
      `.idea` files back into the emptied tree.
    - **Memory:** 4.4 GiB for the host once indexed, its JVM 2.1 GiB of that, in 21 s cold.
  - **royder-codex-3's round 8, done** (a829dbf, "Round 8" in `remote-dev-server-lifecycle.md`):
    - **Starting Java directly keeps the host's profile private.** The argument file is built from
      `product-info.json`'s Windows entry, with private `APPDATA`, `LOCALAPPDATA` and the four `idea.*.path` folders.
      The status files and both ID files were written only there, and nothing in Magnus's profile changed.
    - **A deleted file is gone at the first call,** by name, in all four trials, with the build of 4a3cd7f. The JVM
      received Royder's rescan of its folder during that call.
    - **The heap cap barely matters:** at `-Xmx768m` and `-Xmx1024m`, 4.26 and 4.28 GiB private for the whole host,
      the JVM 1.8 GiB in both, with no full collection. About 1 GiB of the JVM is not heap.
    - **What outlives the JVM:** a private `jetbrainsd.exe`, ended by the job. The host also changed the worktree's
      tracked `.idea/.idea.ReSharperMcp/.idea/vcs.xml`.
  - **royder-codex-2's round 6, read-only, done** (9cfc8f5,
    `dev_docs/headless-royder/remote-dev-server-closing-one-project.md`):
    - **No stock request lets a .NET backend close its own project.** `Solution.CloseRequested` goes from the JVM to
      the backend.
    - **The route:** a JVM `RestService` on IntelliJ's built-in HTTP server, called by Royder's primary with the
      solution's absolute path and a per-host token, which calls `ProjectManager.closeAndDispose`. Closing a project
      releases its backend's protocol, which should end that backend alone: inferred from the code, not run.
    - **Opening another solution in a running server is supported:** `run` with the same config and system folders
      hands the path to the running JVM, which opens it in a new frame.
  - **royder-codex-1's round 8, done** (ad80651, `experiments/RemoteRoslynPatcher`, "Round 8" in
    `rider-remote-dev-server.md`): the patcher, as a plugin of its own for agents' servers, built and not run. `.idea`
    is beside the solution, in the worktree, with no setting to move it, and is written on project save and close.
  - **The shared-server experiment:**
    - **royder-codex-3's launch harness is on main** (4239f08, `experiments/RemoteDevHost`). The private JVM keeps
      the tracked `vcs.xml` intact with `vcs.root.auto.add=false`. The supervisor ends the private
      `jetbrainsd.exe` that waits for another IDE after Java exits. A host in the smoke test returned the right
      declaration from its own checkout after six hours. Shutdown left no job members or reserved listeners.
    - **royder-codex-2's round 7, done** (7d2b496, `experiments/RemoteCloseWorktree`): its close request, built as a
      plugin of its own for agents' servers, not in Royder's jar, which every Rider of Magnus's would load. The Plugin
      Verifier found it compatible. On RD-263.7307.325 the primary's authenticated loopback request with neither
      Origin nor Referer passes the trust check without a dialog. The scheduled close receives the required write
      intent. Both findings came from the installed code.
    - **royder-codex-1 measured two real worktrees in one JVM** with both plugins. The first used 4.02 GiB
      private. Opening its sibling brought the total to 6.25 GiB, then 5.82 GiB on reopening it. Closing the
      sibling brought the total back to 4.05 and 4.02 GiB. File-path requests found the right worktree and the
      first kept serving after both closes. Both plain Git removals succeeded on the first attempt. [Round 9 measurements](headless-royder/rider-remote-dev-server.md#round-9--two-worktrees-in-one-rider-jvm-22-november-2026)
    - **First-call readiness:** the reopened backend reported `indexing=false` while a source-generated symbol
      still failed to resolve. The Roslyn-dependent probes passed 6.5–7.9 seconds after the first probe on two
      openings. On-demand startup needs a readiness check that covers those calls.
    - **Managed removal should close the project before Git removes its worktree.** A third cycle tested the
      reverse order. Git removed the still-open sibling, with Roslyn running. Rider recreated
      `projectSettingsUpdater.xml` and `workspace.xml` under `.idea` on project close. External removal still
      needs a way to prevent or safely clear those writes, including when another checkout has reused the path.
    - **Two network-access prompts from Windows' firewall** (Magnus, 2026-11-22): waiting when he came back to the
      machine after a night of these runs. The Windows Firewall log identifies the two programs he allowed at 08:19
      as `remote-dev-server.exe` and Rider's bundled `java.exe`. Which sockets prompted the approvals remains open.
      The agent server's listeners should stay on loopback.
    - **Later:** measure what disabling unused bundled plugins saves in the JVM.
  - **royder-codex-3's round 7, read-only, done** (0cc8a05,
    `dev_docs/headless-royder/remote-dev-server-lifecycle.md`):
    - **The status files can't be redirected with the stock launcher:** it resets `APPDATA` and `LOCALAPPDATA` to
      the real folders before starting the JVM. The JVM's ID files are always under `APPDATA\JetBrains`, and are
      rewritten unchanged. Untested candidate: starting Java directly, as `rider.bat` does, with private folders.
    - **`stop` ends the whole JVM,** whatever solution it names. Only a connected client can close one project. So
      a host per worktree, in a JVM of its own, is what stops one worktree's host alone.
    - **No idle exit** for a host no client connected to: the primary has to stop it.
    - **Several JVMs at once:** distinct config and system folders and `--port` values.
    - **Royder's rescans and saves have their handlers in the host's JVM**
      (`FileSystemModelProtocolListener`, `DocumentHostHelper.saveFiles`), as in the desktop frontend.
- **What the primary's specifications don't cover yet** (royder-primary-checks, 2026-12-03). Since 644acb0 they wire the
  primary as it serves (`PrimaryServices.AddPrimary`), with stand-ins for the Riders, so each of these is a
  specification or two:
  - `ManagedWorktrees`' two reopen triggers: `cachesCorrupted` in the private Rider's row, and a changed solution file.
  - A worktree whose open the private Rider refuses: that it leaves `worktrees.json` and its siblings go on serving.
    Rider refused with HTTP 400 a solution reached through a junction. royder-codex-3 found the case on 2026-11-22, and
    its fix, 52bd04e, written against the hosting of then, was dropped unmerged on 2026-12-08: whether
    `SharedRiderHost.CloseAsync` now releases such a worktree is unchecked.
  - `ToolCatalogEvents`' event streams.
  - The transport: the public port's hand-over and `PrimaryControlPipe`, which only `watch_public_port.py` exercises,
    by hand.
  - A small race: the stand-ins' ports are probed free and then bound, and the desktop stand-in binds later, on
    demand, so another process could take its port meanwhile.

## Reading dotTrace snapshots without desktop Rider

Asked by testrun-performance, 2026-11-23: it needed a sampling snapshot's (`.dtp`) call tree with Rider closed after a
reboot, and fell back to dotTrace's `Reporter.exe`, which gives each function's total and own time and callers but no
tree to drill into and no filters by thread or time. Rider's dotTrace tools (`dotTraceGetCallTree`,
`GetSnapshotInfo`, `GetSnapshotFilters`, `GetTimeline`, `GetTimelineEvents`) are `DotTraceMCPToolset` in Rider's bundled
`dotTrace.dotMemory` plugin (`lib/modules/intellij.rider.plugins.dotTrace.dotMemory.mcp.jar`), served by JetBrains'
built-in MCP server, with dotTrace's engine (`JetBrains.DotTrace.Dal` and others in the plugin's `DotFiles`) in the .NET
backend.

- **The route, decided:** forward those tools to the private Rider the primary already runs, which disables no plugins.
  A spike first: does the private Rider load the dotTrace plugin, and can its built-in MCP server run there? About a
  day with specifications if both hold. It starts the private Rider when none runs: about 4 GB, some tens of seconds.
- **If the MCP server can't run headless:** Royder's tools in that backend call dotTrace's components themselves.
  Internal API, days of work, at risk at each Rider release.
- **Not:** reading snapshots in the primary's own process through `JetBrains.DotTrace.Dal`, which needs JetBrains'
  component container.

## Warnings: the rules off until fixed (done)

Royder builds at `latest-all` since 2026-12-09 (CLAUDE.md, "Warnings"). The temporary exceptions for the 603 warnings
across 38 rules went from `.editorconfig` as the warnings were fixed or Magnus decided against a rule. The last to go
were the host's on 2026-12-17.

- **Done on 2026-12-09, outside the host: the disposal and async rules,** CA2000, CA2213, CA1001, CA2016, CA2027,
  CA1849 and CA1068. No `dispose_ownership_transfer_*` settings. The analyzer doesn't see a
  disposal inside a lambda, and CA1001's `excluded_type_names_with_derived_types` filters by the field's type, not by
  its owner's. A local handed to a constructor or a method is a warning unless it is set to null right after, in a
  `try` whose `finally` disposes of it: `SandboxTurn.TryToTake` does so; a suppression says why where that can't be.
- **Done on 2026-12-09: CA2007, 179.** The standalone primary's 165 and its 43 `ConfigureAwait`s await through
  Compze's `caf()`: it moved to .NET 11 for it, and Compze.Threading 0.22.0-alpha. `src/Royder.Primary`'s
  `BannedSymbols.ConfigureAwaitThatCafReplaces.txt`, copied from Cloyt's, bans the `ConfigureAwait`s it replaces, an
  error there (RS0030), all but the launcher's `ConnectedRiderRequest.cs`, which Add-Type compiles. The tools' 14, all
  in `DiskSync`, say `ConfigureAwait(false)`, as their other awaits do: nothing after them needs the thread they began
  on. A tool of Cloyt's made the `caf()` fix from the build's CA2007 lines; by hand:
  Program.cs's `await using` names its disposal `appDisposal`, since a `_` declared in a top-level statement takes
  every other file's discards. CA2000 couldn't follow a disposable through `caf()` into a `using` declaration, where it
  follows `ConfigureAwait(false)`: 4 `#pragma`s, until Compze.Threading 0.24.1-alpha's suppressor took that shape too
  (topic 788220def3ec445fb49b0caeae412500).
- **Done on 2026-12-09: string comparisons and culture, 207,** CA1307, CA1310, CA1308, CA1305, CA1820 and CA2249.
  Comparisons are ordinal, ignoring case where the code meant to; numbers are formatted and parsed by the invariant
  culture. The .NET 11 sprojs compare through Compze.Internals.SystemCE's helpers (`StartsWithOrdinal` and the like),
  which the primary, the development environment and both specification sprojs reference directly; the plugin's tools,
  on .NET Framework, write the comparison out. A tool of Cloyt's spelled out
  the flagged calls from the build's warnings, and another then shortened them to
  the helpers. By hand: `using System;` in two of the tools' files, which have no implicit usings. CA1308's
  `ToLowerInvariant`s were all for ignoring case: an agent's word for an argument goes through `EnumArgument.ValueOf`.
  The one suppression: CA2249 in `SolutionLocation.HasPathSegment`, a file both the tools and the primary compile.
- **Done on 2026-12-09: CA1031, 13,** by the code standard "Don't code defensively". Ten boundaries that report the
  failure keep their catch-all, each with a `#pragma` scoped to it whose `//review:` says which boundary and where the
  failure goes: `LocalSolution.Call` (the tool's error, as MCP has a tool report one), `LocalSolution.Health` twice
  (`healthFailed`, `sourceGeneratorHealthFailed`), `PeerSolution.Call` (a forwarded call's error, as the local one's),
  `PeerSolution.Health` (one solution's health in `/health`), `ToolCallRecord.Append` (in a `finally`: nothing waits for the record, so the log), the primary's
  accepting thread in `PublicPortListener` (Kestrel logs it), and the base port's accept loop and answer in
  `PrivateRiderBasePort` (the log), and `HiddenDesktop.Run`'s thread (rethrown on the caller's). Narrowed to what
  closing throws, observed on .NET 11 by `experiments/WhatClosingThrows`: `PublicPort.Accept` (`SocketException` `Interrupted`,
  `ObjectDisposedException`), `PrivateRiderBasePort.Answering` (`ObjectDisposedException`) and `ServerEvents`
  (`OperationCanceledException`). `PeerSolution.Health` reported every failure as `reachable: false`, logged at Verbose:
  now only a `WebException`, the peer not answering, and any other failure is `healthFailed` (royder-agent-rep agreed).
  CA1031 flagged no catch-all with a `when` filter that names its exception, such as `SkippedElements.Guard`'s
  `catch(Exception exception) when(exception is not OperationCanceledException)`, only those that name none: 0
  warnings doesn't mean every general catch was looked at.
- **Done on 2026-12-09, outside the host: the collections and the small rules, 71,** CA1002, CA2227, CA1819, CA1851,
  CA1834, CA1829, CA1725, CA1051, CA1861, CA2234, CA1869, CA1065, CA5394 and CA5392 (haigent
  `royder-collections-and-small-rules`). What took judgment:
  - **The lists the tools build piece by piece** (the call and type hierarchy trees' nodes) are a private `List<T>`,
    exposed as `IReadOnlyList<T>`, with an `Add` method each (`AddCaller`, `AddCall`, `AddOverrider`,
    `AddTypeUnderIt`). The JSON form's shapes take and expose `IReadOnlyList<T>`: `JsonOf` writes any `IEnumerable` as
    an array, whatever its type, so their JSON is unchanged.
  - **CA2227's protocol types** are set as they are made: `JsonRpcRequest` has a constructor, as do `ToolsListResult`
    and `CallToolResult`, which `CallToolResult.Answer` and `.Error` make. Incoming JSON fills a request only through
    `JsonRpcRequest.Parse`, never Newtonsoft's serializer, so nothing needed a setter. `SymbolResolveResult` is made
    by `NotFound`, `Found` and `Ambiguous`.
  - **CA1851:** `PsiHelpers.ResolveFile` went through every project file twice, by the path ignoring case and then by
    the end of the path; `ProjectFileComparedIgnoringCase` does both in one pass, with the same result.
  - **CA1725:** `Caller.Equals` and `Callee.Equals` take `obj`, by Magnus's word.
  - **The suppressions, each a scoped `#pragma` with its `//review:` reason:** CA1065 in
    `APeerRiderWithASolutionOpen.Dispose`, whose throw fails the run loudly, since every specification after it would
    find two solutions open, and which the test framework reports as a failure of its own; CA5394 in
    `StandInPort.Bind`, whose random start only keeps runs side by side from trying the same port first.
  - **CA5392:** one `DefaultDllImportSearchPaths(DllImportSearchPath.System32)` for the whole primary, an
    `AssemblyAttribute` in its csproj beside `SupportedOSPlatform`, which the rule accepts: its P/Invokes are all into
    kernel32.
- **Done on 2026-12-09: the doc-comment rules, 33,** CS1573 and CS1587 (haigent `royder-doc-comment-warnings`). What
  took judgment:
  - **CS1573, 27:** no doc line only repeats a parameter's name. In methods and constructors the documented
    parameters' text moved into the summary, linked with `<paramref>` (`DiskSync`, `McpToolExecution`,
    `InspectCodeTool.Answer`, `SearchSymbolTool`'s `SearchMembers`, the tools' `ToolCallRecord`); `DiskSync.Run`'s
    `beforeAnEdit` is a remarks paragraph. `GitChanges.Since`'s `reference` got a tag of its own, which forms git takes.
    A positional record's parameters are its properties: each got a tag saying what it holds (`PortHandOver`, the
    development environment's `ToolCallRecord`, the specification's `Observed`).
  - **CS1587, 6:** doc comments on local functions of `PrimaryRequests.Call`, which closed over the call's id, tool,
    arguments, `_meta`, deadline and cancellation. That is one concept, now `ReceivedToolCall`
    (`src/Royder.Primary/Transport`), and each of the six is a method whose doc comment works: five private methods of
    `PrimaryRequests`, and `RoutedCall` as `ReceivedToolCall.RoutedTo`. None became an ordinary comment.
- **Outside the host, the list is empty since 2026-12-10:** CA1826 went off for good by Magnus's word (84efc91).
- **Done on 2026-12-10: the general catches with a `when` filter, 18,** outside the host, which CA1031 doesn't flag,
  by the same code standard (haigent `royder-general-catches`). Four were "just in case", and went:
  `Reconciliation.Reconcile` and `Rescans.Request`, which logged and went on, the rescan as `Rescan.NotAsked`, gone with
  it; `PsiHelpers.ResolveAt`'s fallback by name and `ResolveReferences`' node stepped over, both for the NRE in
  `GetRuntimeFeatures` whose causes v0.12.0 removed. The Riders' logs kept on 2026-12-10, the everyday, private and
  sandbox ones, showed none of the four catching anything, over about 1,600 rescans and 90 reconciles after a save:
  their failures are the call's error now, or a batch rename's. Fourteen stay, each a place where a failure is surfaced:
  the guard of one unit of a walk or batch, `SkippedElements` three times, `ToolBatchItem.Isolated`,
  `PreparedRename.Run`, `ApplySuggestionsTool`'s fix type and `GetFileErrorsTool`'s file and node; a request's handler,
  the primary's `PrimaryControlPipe.Answer`, `PrimaryRequests.Answer` and `.WithLateEditOutcomes`; a loop that logs,
  `ToolCatalogEvents`' refresh and `ManagedWorktrees`' cache check and worktree maintenance. None narrowed: no log had
  a failure to narrow to. What took judgment:
  - **`SkippedElements.SafeLabel`** swallowed a label's own failure as `<unnamed>`, a guard reporting nothing: it lists
    it now, `<its name failed too: ExceptionType>`.
  - **After an edit's work,** a failure in the save or the file moves answered a single edit's call with the tool's
    error alone, though the edit landed, as every failure there already did, and the reconcile and the rescan added two
    ways there. By royder-agent-rep's decision, `ToolCall.SavedAndMoved` is now the one boundary there: the answer is
    the edit's result with a WARNING that names the failure and the files to check on disk (`FailureAfterTheEdit`), and
    a batch learns of it through `IBatchedEdit.AfterSave` (`SavedEdit.Verified`), attempting no rename after it. A
    fault for specifications fails the save (`dev.magnus.royder/failTheSave`), for a single rename and a batch's.
  - **`SharedRiderHost.OpenAsync`'s `catch when(newlyLaunched)`** cleans up and rethrows: no catch-all.
- **Each rule still off has a topic of its own, "Fix: <rule>: <its description>",** with what is to happen to its
  warnings, the host's included (Magnus, 2026-12-09, on topic af736f0aad084f69a4f84bfacd553e37, which they replace).
  CA1724, CA1720 and CA1003 are off for good by his word (1da5a64). CA1830 had no warnings left once the string rules
  were fixed, and is on. His go for the rest, as their topics say, with these of his: CA1725's two `Equals` take `obj`,
  as .NET's own does; CA1826 is put to him to turn off for good, a micro-optimization that reads worse. Queued at
  machine-manager, one after the other:
  - **`royder-collections-and-small-rules`:** done, above.
  - **`royder-doc-comment-warnings`:** done, above. After its merge, one primary package
    for both haigents' changes to the primary, none of which a caller sees, and the deploy of 6b4448f's tools change,
    which its specification run covers.
- **Done on 2026-12-17, the host's 28 warnings across eight rules.** The count before the fixes included three
  warnings for disposables leaving scope, one more than the comment in `.editorconfig` listed.
  - **Disposal.** The shell disposes its HTTP server when it closes or promotes a peer. A queued restart or recovery
    can no longer reopen the port after disposal. A watcher that fails to start or finishes starting after the
    solution closes is disposed on the starting thread. Rider's lifetimes already dispose the two timers and the
    solution's `DiskChanges`. Each registration has a local exception explaining it.
  - **General catches.** Of 17 findings, 13 report the failure to the caller or log it at a callback or thread
    boundary. The watchdog reports failed takeovers. The silent catch around reporting a lost watcher event is gone.
    On .NET 10 a disconnected event stream threw `HttpListenerException`, and shutdown threw
    `ObjectDisposedException`. Closing the response succeeded in both cases. Other failures reach the request handler.
  - **The other six warnings** concerned the disk sync's three fields, the host hash, failure text and the watchdog.
    The disk sync's shared state uses properties, the host hash uses invariant hexadecimal,
    the line breaks for failure text are shared and the watchdog passes a `Uri`.
- **Central package management,** a `Directory.Packages.props`, so that every sproj resolves each Compze package at one
  version. The sprojs that reference Compze name its versions themselves, and the `upgrading-compze-packages` skill
  raises every Compze line of every `Directory.Packages.props` together: until then each sproj's versions are raised
  by hand.
  Transitive pinning with it is Magnus's to decide: recommend it then. With the next haigent that upgrades Compze.

## Windows-only code behind interfaces, with Cloyt's

Magnus, 2026-12-09, topic b7375a8876954e3baa78bcde50765b69: Cloyt is "NOT intended to be windows only.
Eventually I want it to run on linux and macs", so Windows-specific code goes behind replaceable interfaces in cfprojs,
and is avoided where it isn't needed. Royder's part (topic 56b7e081e45a40879b18a96b3b33535f): the standalone primary's
job objects, port owners, file replacement, file identity, socket hand-over, http.sys port and sign-in task, and the
development tools' hidden desktops and sandbox turn. tooling-with-magnus's census of every Windows call by concept,
which has Royder's list, settles where the shared pieces live (its `cfprojs/OperatingSystems`, `WindowsFacilities`,
`WindowsJobs` overlap ours). Then Royder's go behind the same interfaces. Running on Linux and macOS is a port after
that: an implementation of each, and a Rider and machine to test on. The Rider plugin itself probably runs there
already, unverified.

## Decided against

- **An agent Rider,** a Rider of its own per solution for the agents, so that a host change needs no restart of
  Magnus's (2026-11-15). He has five or six Riders open: one more for each would cost a lot of processor time and memory,
  be a hassle to handle, and break his workflow. That the agent works in the window he works in, and sees what he sees,
  is worth more.
- **Specification runs without restarting the sandbox,** when only the tools changed (2026-11-15). Measured: a run is
  67 s, and stopping and starting the sandbox, with the fresh copy's restore, about 20 s of it. It would add a second
  way to run, and weaken the check that ReSharper keeps nothing of the tools build that first ran each feature, which
  takes a fresh process.
- **A Windows Job Object that ends a killed specification run's sandbox Riders with it** (proposed 2026-11-18; Magnus
  asked on 2026-11-28 whether it was still relevant). A run killed before its `Dispose` leaves the sandbox, and the
  peer if its collection was running, open until the next run's setup stops them, holding gigabytes; since 2026-11-26
  on a hidden desktop, where nobody sees them. The logs show no such leftover: from 11-21 to 11-28 the sandbox
  started 114 times, each start followed by a clean `IDE SHUTDOWN` before the next, and only two lived over 15 minutes
  (21 and 20, on 11-24 and 11-26). The peer started 88 times; 5, all on 11-24, logged no shutdown, and each stopped
  logging within 30 seconds of its start: most likely ended then, though an idle Rider may log nothing. Reopen it when a sandbox Rider is found
  running with no run holding the sandbox turn: `sandbox status` and `peer status` show them, and the machine stall
  recorder's log of the processes' starts and exits (since 2026-11-27) shows whether their test host had exited.
- **Hobbling the private Rider to cut its load:** solution-wide analysis off there, and at most about four managed
  worktrees open (2026-11-24). Magnus, through tooling-with-magnus: "Royder is NOT our performance problem do not go
  hobbling it when it is not our problem please :)". The measurement that settled it, at 23:26 with the 16 cores
  saturated most of the evening and six ClaudeTooling solutions open, all idle: 52 processes, 11.6 GB, of which each
  worktree's backend 0.3–1.5 GB, its Roslyn worker 0.4–1 GB and its MSBuild node about 0.1 GB, and the JVM 1.5 GB.
  Solution-wide analysis makes a full pass over about 2,600 files at each open, roughly 3 processors for 1–2 minutes.
  Over the evening the whole private Rider averaged about 1.3 processors. A shorter idle close is no answer either:
  10 minutes gave agents a cold start nearly every call. The stall recorder's log confirmed it on 2026-11-25 (asked by
  cloyt-owner-rep): from 11-24 16:00 to 11-25 06:40 the private Rider averaged 0.3–1.3 of the 32 logical processors per
  hour, and 0.5–1.3 in the ten-second lines with the machine at 90% or more, when builds and test hosts held 2–9.
  Worked out by matching the recorder's busiest process ids to the process ids in Rider's backend and Roslyn worker log
  file names: the desktop Rider's log folder, the private Rider's `runs/*/log`, the sandbox's.
- **Solution-wide analysis on demand in the private Rider, and solution-wide cleanup** (deferred, Magnus, 2026-12-11,
  topic ff89f87a73d34abba9c36d71285a2c88). Royder has `inspect_code` over the solution, `apply_suggestions` at
  `scope: solution` and `format_file` in `cleanup` mode, with three gaps: the private Rider runs no solution-wide
  analysis (`HostProfile.ps1`'s `AnalysisEnabled`), `apply_suggestions` can't apply its inspections' fixes (Known bugs),
  and `format_file` takes files only and runs ReSharper's built-in Full Cleanup, not the solution's own profile. The
  first could be closed in the tools: an `inspect_code` argument setting `AnalysisEnabled` back for its one solution, in
  memory, unverified whether ReSharper starts the pass without a reopen. Deferred because no aigent has asked for any of
  it: one report, on 2026-11-17, before the analysis went off, and none in the 12 days since; `format_file` had no call
  in the 30 days to 2026-12-11. A first pass costs about 3 processors for 1 to 7 minutes per solution; its memory
  wasn't measured. Reopen when an aigent asks for solution-wide inspections, or for cleanup beyond a list of files.
