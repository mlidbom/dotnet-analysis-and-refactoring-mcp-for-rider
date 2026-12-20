# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project aims to follow
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

Versions up to 0.12.0 are Joshua Light's MCP Server for Code Intelligence (`com.j-light.resharper-mcp`), which this
plugin is a fork of.

## [Unreleased]

### Added

- Edits warn about new syntax, resolve and access errors and new unresolved or ambiguous
  C# crefs that Rider finds in the changed files.
  The check lists up to ten locations, warns when it runs out of time, and runs for each
  rename in a batch. JSON answers include the warnings in `notes`.

- `rename_symbol` accepts up to 100 `renames` per call. Give each symbol or position as it was before the first edit.
  The answer reports each rename, preview or refusal in order, including the files it changed. Each edit uses the
  same disk synchronization and save as a single rename. A batch starts renames until 15 seconds before the caller's deadline,
  about 40 seconds, so that it answers before the MCP client gives up on the call: each rename it didn't start says so, with the item to send it
  again as, at its position after the earlier renames.

- Each tool call is recorded, as a line of JSON in `%LOCALAPPDATA%\Royder\calls\calls.jsonl`:
  its tool and solution, how many files it named, whether it answered with an error, and how long it took, in all and
  in each step: the disk sync, the wait for indexing, the work, the save and the file moves. Not its arguments. The
  records take at most 20 MB.

- `tools/list` now tells MCP clients which tools only read the solution, including code completion, and which can edit files or reload projects. The same annotations reach clients when a peer supplies the tool list.
- The standalone primary, `Royder.Primary`, for Windows: it serves the MCP endpoint on `127.0.0.1:23751` whether or not a desktop Rider runs, and passes a call for a solution open in desktop Rider on to that Rider. An absolute file path, or a full `.sln` or `.slnx` path as `solutionName`, opens the solution in one private Rider that holds every solution the primary opens, in a trusted repository's main checkout or any of its linked worktrees, and the call is served once the solution is indexed and its source generators' output is in. The private Rider keeps its project settings outside the checkout, applies the everyday Rider's global ReSharper settings, and serves the newest tools build deployed, as the desktop Riders do. The settings trust the repositories they list in `repositories`, and every main Git checkout directly in a folder they list in `repositoryFolders`, such as `C:\Dev`; both are read at each call, so a repository cloned into such a folder is trusted from the next one. A call on a checkout of no trusted repository is refused with what is trusted. Building, installing and updating it: `dev_docs/headless-royder/standalone-primary.md`
- The primary answers every tool call within 55 seconds, `answerWithinSeconds`, before Claude Code gives up on it at 60 with only "The operation timed out.": a solution still opening answers how long its warm-up has run and what it waits for, such as Rider indexing it, and a call Rider is still working on answers that it goes on there. Rider gets 4 minutes to open a solution, counted once no other worktree's open or close is in the way, and then 15 to load, index and generate it. A `solutionName` that isn't a solution of its worktree is answered with why, the file missing or not in Git, and with the worktree's solutions
- The primary's `warm_worktree` opens a solution ahead of the first call, and `close_worktree` closes one, answering `Closed` once its backend and the processes it started have exited, so that the folder is free, or else `Still closing`, which a second call waits on; it also closes one whose worktree Git no longer lists. A solution unused for 30 minutes is closed, and the private Rider with the last of them. A solution whose file changes, such as by a project added to it, is reopened whole at the next call. `Royder.Primary remove-worktree` closes and removes a linked worktree, and a worktree that Git removes or replaces is noticed
- The primary installs as a task at Windows sign-in, `tools/Register-RoyderPrimaryAtLogon.ps1`, which runs it in a console with no window and starts it again within a minute of its end; `tools/Update-InstalledRoyderPrimary.ps1` switches to a new package without the port refusing a connection: the running primary hands its listening socket and its clients' MCP session to the new one, answers the calls in flight and stops, and the old settings are kept for a rollback. After a Rider update, each on-demand open answers that Rider was updated, until a package built on the new Rider is installed
- With the standalone primary installed, the plugin takes its port from the primary's settings, `desktopPort` in `%LOCALAPPDATA%\Royder\primary\settings.json`, so that agents and the symbol linker keep the address `127.0.0.1:23751`, which the primary then serves. `DOTNET_ANALYSIS_AND_REFACTORING_MCP_PORT` still comes first
- `find_usages`, `go_to_definition`, `get_symbol_source` and `list_symbols_in_file` carry `_meta: {"anthropic/alwaysLoad": true}`, so that Claude Code 2.1.285 and later loads them at a session's start, rather than leaving them for the agent to find through its tool search
- `/health` says of each solution whether Rider has synchronized its source generators' output, `sourceGeneratorsReady`: `null` for a solution with no source generators
- The primary's `/health` says of each solution which Rider has it open, `openIn`: `desktopRider` or `privateRider`. `close_worktree` refuses to close a desktop Rider's solution
- `rename_symbol` renames a namespace, given by the position of its name in a namespace declaration, as Rider's Rename Namespace does: its declarations, the namespaces nested in it, and the using directives and qualified names, moving no file or folder. A qualified `newName` moves it into another namespace. It refused every namespace, "cannot be renamed: UnsupportedLanguage"
- `rename_symbol` renames a named tuple element, such as `Name` in `(bool Found, string? Name)`, as Rider does, given the position of its name in its tuple type or where code reads it: the tuple type and the code that reads it. It refused every tuple element, as a field of `System.ValueTuple`, "cannot be renamed: UnsupportedLanguage"
- `rename_symbol` lists the crefs it left with the old name, by file and line: those Rider doesn't resolve, such as one naming an interface nested in an interface through a sibling of the type it documents, which the compiler resolves, and those that resolve only to a source generator's code, such as a type named in a JSON source-generation context's doc comment, which names the property the generator writes for it and renames after the rename. The build found them before

### Changed

- `rename_symbol` now renames a parameter at the same position throughout its member's hierarchy, including
  sibling implementations, even when the spelling differs. The answer lists the members and identifies compiled
  ones that stay unchanged. Set `renameParameterInHierarchy` to false on the call or a batch item to rename
  only the selected declaration and its usages.

- What the plugin keeps on disk is in `%LOCALAPPDATA%\Royder`: the tools builds the development tools deploy, in
  `tools`, the call records, and the standalone primary's installation, whose settings give the plugin its port. Until
  now it was in `%LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp`, which the primary's next update moves, leaving a
  junction to the new folder in its place. The primary keeps its private Rider's profile, 2 GB of caches and more, in
  its own temporary folder, which is then safe to clean out.
- `get_symbol_info` and `go_to_definition` write each symbol's access before its signature, such as
  `public static method WaitForMultipleObjects(...)` or `private field _shapes : List<IShape>`, as `get_symbol_info`'s
  member list already did. A compiled method's overloads include its non-public ones, and nothing told them apart.
  The JSON form's `signature` is unchanged.

- An edit is never answered as failed, or unanswered, while it can still land. One Rider hasn't begun by the caller's
  deadline, which the standalone primary gives the tools in the call's `_meta`, is cancelled, never begins, and is
  answered so. One Rider has begun and is still applying is answered as such, with where it may still land: the files
  the call names, and any other it changes, such as those that use the symbol it renames. Until now such an edit was
  answered as having timed out after 120 seconds, and could land minutes later. In the primary's private Rider, an edit
  still being applied at 120 seconds ends that Rider at once, so that none of it can land later; the answer says
  whether any file in the worktree was written since the edit was sent, and the worktree opens again, cold, at its next
  call. In a desktop Rider, which the primary never ends, the answer says the edit may land at any time. How such an
  edit ended is told once, after the next answer for its worktree. The tools that edit files say so in their
  definitions' `_meta`, `dev.magnus.royder/editsFiles`
- Every tool's answer ends its lines with a line feed alone. `find_usages`, `get_symbol_info`, `search_symbol`, `list_symbols_in_file`, `get_file_errors`, `inspect_code`, `flow`, `browse_namespace`, `get_solution_structure`, the edit tools, and every answer in JSON ended them with a carriage return and a line feed; the other tools with a line feed alone
- `get_symbol_source` answers in text: the declaration's whole lines, numbered as a file read shows them, under a `Name — path:first-last` heading. It answered a JSON object holding the source in an escaped string, without line numbers, its first line cut at the declaration's first column. A declaration over 20,000 characters is cut at a line, and the answer says where to read on
- `get_call_hierarchy`'s outgoing tree answers in text, an indented outline of `Type.Member  path:line` with paths relative to the work tree, and in JSON with `format: "json"`. Besides calls through a name, it follows `new`, properties with code, indexers, user-defined operators and methods passed as delegates, and lists an interface, abstract or virtual member's implementations or overrides under a call to it. It shows the solution's own code, counting by assembly the calls into compiled code it leaves out: `namespaces` narrows it, `assemblies` adds compiled assemblies by name. A callee met again points to its calls listed above instead of repeating them. For `GetSymbolSourceTool.Execute` at depth 2 the answer is 36 lines in 4,615 characters, where it was 48 nodes, 32 of them calls into compiled code, in 16,912 characters of JSON
- `get_call_hierarchy`'s incoming tree answers in the same outline, each caller with the lines on which it calls the member above, as `find_usages` shows them, and says when it calls through an interface or base member, or passes it as a delegate; in JSON with `format: "json"`. It finds the calls the outgoing tree follows: `new`, a constructor's base call, properties, through the accessor that runs, indexers and operators, as well as calls through a name; and a property's callers include the code that reads an auto-property. A caller met again points to its callers listed above, and `namespaces` narrows the callers. It answered JSON with each file's full path at every node and no line of code
- `get_call_hierarchy`'s outgoing tree follows a property set in an object initializer
- `get_type_hierarchy` answers in text, the call trees' indented outline: `abstract class Shapes.Drawing.Renaming.Segment  Shapes.Drawing\Renaming\Segment.cs:4`, each type under the one it inherits from or that inherits from it, a supertype with the type arguments its subtype gives it, `System.IEquatable<Callee>`, and a compiled one with its assembly. A type met again points to the types beyond it listed above. It answered JSON with each type's name twice, its file's full path, and an empty `"children": []` at every leaf
- `get_diagnostics` answers in text, as `inspect_code` does: a heading with the file and how many issues at which severity, then a line for each, `9:9 warning NotAccessedVariable.Compiler: Local variable 'neverRead' is only assigned but its value is never used  (quick-fix)`. It answered JSON with ten fields an issue
- A name not found is answered with suggestions whose paths are relative to the work tree, where they were full paths
- `search_symbol`, `go_to_definition`, `get_symbol_info`, `find_implementations`, `get_solution_structure` and `get_file_errors` write paths relative to the work tree, as `find_usages` does, where they wrote each file's full path. `go_to_definition`'s JSON form keeps the full path. `get_file_errors` writes an error as `  6:17 error: Cannot resolve symbol 'DrawingStencil'`, where it was `error :6:17 — ...` after a blank line, and `1 diagnostic`
- `go_to_definition` shows a declaration's doc comment by its summary, `doc: ...`, as `get_symbol_info` does, an `<inheritdoc/>` replaced by what it inherits, and then the declaration's whole lines from after that comment, numbered as `get_symbol_source` numbers them, up to `maxTextLength` characters and the line that says where it goes on. By default it showed the declaration's first 2,000 characters, where its description said 200, cut in the middle of a line and starting with the doc comment's `///` and tags. A compiled member gets its documentation's summary too
- `find_implementations` lists each implementation on a line, `[direct] sealed class Shapes.Circle — Shapes\Circle.cs:4`, by its qualified name and with its modifiers, and under it the summary of its own doc comment, not one it inherits. It named an implementing member by its name alone, `method Execute`, so that only the path told which type it was in, and showed the first 200 characters of each one's source, doc comment first. When `maxResults` stops it, it says `50 implementations, and more past maxResults`, where it said `showing 50 of 50+`
- `rename_symbol` answers in text: a line saying what it renamed, or would rename in a dry run, or refused to, `Renamed method Shapes.IShape.Area to Surface.`; each conflict on a line, `error conflict: Containing type has the same name as the new name`; then the files it changed by their paths in the work tree, a file it renamed by its new path, `Shapes\Disk.cs, renamed from Circle.cs`. A dry run with an error conflict says that the rename would be refused. It answered JSON with each file's full path and then its name again: 6,098 characters for a rename that changes 28 files, now 2,151
- `rename_symbol` refuses a rename for which ReSharper reports an error conflict, such as "Usage of ... cannot be updated correctly", and answers with the conflicts and the files it would change; `applyDespiteConflicts: true` applies it anyway, and warnings don't stop it. It applied the rename, as when a `cref` lost its type qualifier and the build warned CS1574
- `rename_symbol`'s description says what a rename follows, as Rider's Rename does: a member's implementations and overrides, the `<see cref>`, `<paramref>` and `<typeparamref>` tags that name the symbol, a positional record's property with its parameter, and a type's file. It mentioned only the file
- The guide a client gets on connecting is one sentence on which tools to use instead of a text search: `go_to_definition`, `get_symbol_source` and `find_usages` to look up C# symbols, and `list_symbols_in_file` before reading a big file, within the 250 characters Codex shows before it discovers the tools. The primary's adds that an absolute path opens its checkout. It was a heading that said only whose code intelligence it is, and ten usage notes
- A word a tool doesn't know for an argument, such as `get_type_hierarchy`'s `direction` or `apply_suggestions`'
  `scope`, is quoted in the error as the agent wrote it, where it was lower-cased. The words a tool knows are taken in
  any case and with spaces around them, `generate_members`' `kind` and a symbol's `kind` filter too.
- `get_file_errors`' description says that it finds syntax errors and unresolved references, not every compile error,
  and that `get_diagnostics`, or `inspect_code` with `changedSince`, reports those. It called itself a compile check.

### Fixed

- Positions in a file that one sproj holds as a `None` item and another compiles, such as Compze's
  documentation examples, now resolve to the compiled copy, and edits there no longer hang Rider on
  a message box or report the file's other copies as missing the edit.

- `rename_symbol` keeps a cref's parameter list as its author spelled it, for every method it renames:
  implementations, overrides and C# 14 extension methods included. Renaming overloads to one sname
  in a batch used to drop the first one's parameter list, which left its crefs ambiguous (CS0419), and
  expand the other's types. A cref written without a parameter list gets one only where the new sname is
  overloaded.

- When the private Rider is full, the standalone primary closes the least recently used idle worktree
  before opening another. Set `maxPrivateWorktrees` to 1 through 9 (default 9). If every worktree is in
  use or another program has taken the remaining backend ports, the primary rejects the open immediately
  and explains how to retry. Previously a tenth worktree could block other opens and closes for four minutes.

- Renaming a C# 14 extension method parameter now updates named arguments in both
  extension calls and direct static calls, including calls from other sprojs.

- `inspect_code` checks for fresh results after a reload, including changes to access rights
  in an unchanged caller. It falls back to local inspections when solution-wide analysis
  hasn't caught up and lists files to check with `get_diagnostics` if time runs out.

- `rename_symbol` renames an anonymous type property from its declaration or a read,
  including LINQ projections and multiple creations of the same anonymous type.
  At `Name` in `new { x.Name }`, renaming to `Title` gives `new { Title = x.Name }`.

- `rename_symbol` follows tuple labels through LINQ projections, keeps `var` in inferred lists
  and tracks sibling tuple elements in a batch when Rider replaces the return type. A rename
  that changes no source file no longer reports success.
- A batch reports which earlier item already renamed a tuple label, including when a field's
  rename reached the return type of the method that supplied it.

- `rename_symbol` refuses to hide an inherited protected member unless `applyDespiteConflicts` is set.
  When applied, it replaces illegal casts of `this` with `base` and checks the binding. An unsafe
  change of receiver or virtual dispatch rolls back the rename.

- `rename_symbol` keeps an inferred tuple label only when code reads the element by that label.
  Comparisons and positional reads need no label. Dropping inconsistent labels in an implicitly
  typed array also avoids compiler warning CS8123.

- A `rename_symbol` batch keeps later targets in a file when ReSharper commits many edits as a single
  replacement. Renaming a widely used field could previously leave every later item in that file unavailable.

- `rename_symbol` allows two sibling C# lambdas in one expression to use the same parameter sname.
  A duplicate within one lambda still refuses the rename.

- `rename_symbol` updates the uses of C# range variables in later query clauses. It previously changed
  only the declaration in `from`, `let`, `join` and `into`.

- After files move on disk, an edit reloads affected projects if Rider still lists deleted files or hasn't
  picked up new source files. A rename could otherwise report success while missing implementations and callers.
  If a deletion persists or the reload cannot finish, the refusal lists the files and projects for `reload_projects`.
  Files excluded by the project still stay out.

- `rename_symbol` now renames a type's file even when Rider remembers a destination from a previous checkout.
  If a file really exists there and you apply the rename despite conflicts, the answer warns that the file
  kept its old path. Both files stay in place.

- The standalone primary can close a worktree whose backend never answered during opening, leaving other
  worktrees running. Automatic retries of a failed close wait progressively longer and log the same failure once.

- The standalone primary now gives the path to the complete answer when a late rename batch exceeds
  1,500 characters. This keeps the arguments to retry every rename that ran out of time.

- On Windows a file mapped by another process could leave half a rename on disk. Royder now tries
  to finish a failed write if the file still holds the original text. If writing still fails, the answer
  warns which files hold the edit and which do not. A rename batch stops and gives the item to retry.

- When a `rename_symbol` batch stops to answer in time, it keeps the remaining retry positions even if
  Rider temporarily reloads an older copy of the last file saved. Each position is checked against the
  file on disk after the preceding renames.

- When Rider cannot see a friend assembly grant for an `internal` or `private protected` member,
  `get_diagnostics`, `inspect_code` and `get_file_errors` identify the reference to check against the build.
  The access errors and any subsequent errors remain visible.

- `get_diagnostics` and `inspect_code` leave out a spurious CS8714 nullability warning on compiled C# 14 extension
  calls when only the generated static method requires `notnull`. Calling that method directly can still warn.

- `rename_symbol` now warns about unresolved usages of the old name in code, both in previews and after a
  rename. Check the listed files and lines to see which usages belong to the renamed symbol. The warning
  lists up to ten lines and says if the search ran out of time.

- Calls now wait for Rider to reload and index changed NuGet restore outputs, project files,
  `Directory.Build.props` and `Directory.Packages.props`. A rename could miss callers that had just gained
  a transitive reference. A read that runs out of time warns of possibly missing references. An edit that
  cannot start in time is cancelled before it begins. A slow reload continues after a read answers.
  Later calls join it. Shared props changes use Rider's list of affected sprojs and skip content Rider
  already loaded between calls. Royder excludes unloaded and filtered sprojs from the wait. If Rider
  stalls for two minutes, Royder logs a warning and lets calls proceed with possibly stale references.

- Looking up a compiled symbol by `symbolName` prefers the DLLs referenced by the solution's sprojs.
  If several referenced copies of one assembly define the same type, the ambiguity lists their paths.
  A position in the caller picks the one it uses. Previously `get_symbol_source` could silently show an
  older package version. Types such as `System.String` in different framework assemblies still resolve once.

- Royder's private Rider cancels and logs modal prompts such as "Cannot Save Files", which could block every
  worktree. If its frontend answers no rescan while an edit waits to begin, Royder cancels the edit and ends that
  Rider. This includes an edit still waiting for a file to appear in Rider at the deadline. The next call
  opens the worktree again, cold. In a desktop Rider the answer suggests checking for a dialog.

- A read waits up to 2 seconds for Rider's source generators to catch up with a change, and otherwise notes that code
  they generate, such as an Avalonia view's `InitializeComponent`, may be missing or reported unresolved. A new view's
  `InitializeComponent` was reported unresolved with nothing saying why
- The standalone primary's answer to a call Rider hadn't answered by its deadline says, when the call waited half of
  it or more for the private Rider to open its solution, how long that took, that the solution is open now, and to
  retry now. It said to retry in a minute
- The standalone primary refuses a call on a path whose folder doesn't exist, as in a removed worktree, saying so. It
  refused it as in no repository its settings trust
- A batch of `rename_symbol`'s `renames` renames a nested type that a source generator adds to, such as a
  `[MemoryPackable]` record in `AigentInItsRow.StateInItsRow.cs`. It could answer "The previously resolved symbol ...
  is no longer available to rename" for each, having tracked the type in the generated part. A nested type's part in
  the file named after it and its containing types, `Outer.Nested.cs`, is its main declaration in every tool, as a
  type's in `Type.cs` is, and a part in a generated file comes after the parts in the solution's files
- `inspect_code` stops 5 seconds before its caller's deadline, about 50 seconds after the call, and answers what it
  inspected by then. It went on for 100 seconds: an inspection of 270 changed files went past the standalone primary's
  55, which answered only that Rider hadn't answered
- `rename_symbol` wrote the old name out for two elements of one tuple, `Same((Freezing: Frost, Freezing: Frost))`,
  which doesn't compile, when they were named after the renamed symbol, as in `Same((Freezing, Freezing))`. Rider's
  Rename writes the old name out for an element C# names after the symbol, where the tuple's type is inferred, as a
  generic method's type argument is, so that code that reads the element by that name still compiles; but C# names no
  element by a name two have. Those elements are left with no name written now, and the answer lists by file and line
  the elements whose old name the rename did write out.
- `apply_quick_fix` answered `"changedFiles": []` for a fix that changed another file than the one it was found in,
  such as ReSharper's Make public at a call of a private method declared elsewhere, or a Roslyn analyzer's fix that adds
  a line to another file, and for a Roslyn fix that adds a file or removes one, such as one that adds a class in a file
  of its own. It lists every file the fix changed now, and the files it added and removed in `addedFiles` and
  `removedFiles`. `apply_suggestions` counted only the files of its scope, and now counts every file a fix changed,
  added and removed too.
- After the machine crashed, the standalone primary failed to start, and every call was refused, until its private
  Rider's records were moved aside: the crash had left them full of zeros. Each record is now on the disk before it
  replaces the one before it, so a crash leaves the one or the other.
- `rename_symbol` could do only part of a namespace's rename or move after a dry run of it: the move of a namespace
  changed the files that declare it and left the declarations of the two namespaces nested in it, in files of their
  own, as they were, and another such move changed one file of five. The dry run ran ReSharper's refactoring and rolled
  it back, and the rollback could split the namespace in ReSharper's symbol cache, which then listed only some of its
  files; repeated dry runs could break every later rename, with a NullReferenceException, until the solution was
  reopened. A namespace's dry run now runs nothing: its answer lists the files predicted from the namespace's
  declarations and the references to it, and says so, with ReSharper's conflicts. An error conflict refuses the rename
  before it runs. Other renames' dry runs still run and roll back.
- The standalone primary keeps the solution its private Rider has open, or is opening, for a worktree. A call naming
  files and no solution goes to that solution when it lists the files' projects, though another solution of the
  worktree fits the files more closely by where it lies. A call for another of the worktree's solutions is refused at
  once, saying which solution the worktree serves, or is opening, and to pass that one as `solutionName`, or to
  `close_worktree` it first. Such a call closed a solution Rider was still opening and opened its own, after which the
  calls naming the first were refused; once the solution was ready, it waited and was refused with "This worktree
  already serves", saying nothing of what to do. `close_worktree` for a worktree still opening answers `Closed:` once the
  open it cancelled has closed its project, where it could answer `Nothing to close`.
- The standalone primary's private Rider no longer restores NuGet packages itself. It restored a solution as it opened
  it, and again whenever a build's restore changed the restore files, rewriting each project's `project.assets.json`
  and `*.nuget.g.props` while the checkout's own build read them: a build failed so, having read one project's
  `nuget.g.targets` and not its `nuget.g.props`. Only the checkout's builds write those files now. Before the private
  Rider opens a solution of which some project was never restored, the primary restores it, once.
- `rename_symbol` and `move_type_to_namespace` change nothing when ReSharper's refactoring throws partway, and say so.
  They committed and saved what it had changed so far: a move of a partial class with a `[LibraryImport]` method, whose
  source generator writes part of the class, left the class in its new namespace and the files that use it without the
  using they need, and the build broke. Such a move's answer now also says that ReSharper's Move fails so at times on
  such a type, and how to move it by hand.
- `move_type_to_namespace` moves a partial class whose source generator writes part of it, such as a class with a
  `[LibraryImport]` method, in a solution whose code style has namespaces file-scoped. Such a move could fail, dry runs
  too, with an `ArgumentOutOfRangeException`: the tool made the generator's part file-scoped too, which isn't on disk.
  The answer names such a part by its generator, as the other tools do.
- `get_file_errors` gives a cref ReSharper doesn't resolve as a warning, as the compiler's CS1574 is, at the first
  name of it that doesn't resolve, and says when it is one ReSharper is known to get wrong, as `get_diagnostics` does.
  It gave each as an error at the start of its doc comment, the last of them only, so the check of changed files
  listed crefs the build resolves, such as `extension(T).Member` and some to a type nested in the enclosing type.
- `find_usages` and the incoming call tree of `get_call_hierarchy` find the calls of a method declared in a C# 14
  extension block when asked by its name or at its declaration. They found none: a call refers to the static method
  the method compiles to, and only a question asked at a call found the calls.
- The first call after restoring a deleted linked source file waits for Rider to register the restore.
  `list_symbols_in_file` could report zero symbols even when the file on disk and Rider's document both declared the type.

- Edit tools no longer warn that a file on disk doesn't hold the edit's result while Rider is still saving it, and answer
  once Rider has written the files and let go of them. Rider's frontend empties a file before writing it, and began
  writing an edit up to 0.8 s after it, while Rider's copy already agreed with the file on the text before the edit:
  the answer warned that the file differed, "from line 1: \"\" on disk", a batch of renames stopped there, and a read
  right after the answer could find the file empty or fail as "being used by another process"
- `rename_symbol` tries a file Rider refuses to rename again, and a file still refused is a warning in an answer that says what it renamed. Rider's frontend refused 1 of 37 moves in one day's renames, and the call failed with "Can't move file or folder", though the code was renamed
- The primary sends a call again while a Rider's port refuses connections, for up to 40 seconds: when the backend serving the port closes its solution, another takes the port over up to 30 seconds later. The call failed with "No connection could be made because the target machine actively refused it", and the primary closed the solution as lost, so that the retry waited for it to open again
- A C# 14 extension block's property is found by its name in its static class, such as `ShapeExtensions.Diameter`, in every tool that takes a `symbolName`: it was found only by its name alone. The static class lists such a property only as the accessor it compiles to, `get_Diameter`
- A call for a file of a work tree with several solutions goes to one that lists the file's project, and of those to the one in the deepest folder holding the files, then to the one listing the most projects; the standalone primary opens one by the same order. With several solutions in one folder, as Compze has twenty, a call went to whichever open one came first, which might not have the file, and the primary refused to open any. A repository can name the solution for its files in a `.royder.json` at its root, `{"solution": "Compze.AllProjects.slnx"}`, which comes first when it lists the files' projects
- An edit no longer keeps Rider from saving its files. While waiting for Rider's save, Royder read each file in a way that let no one write it meanwhile, and Rider's save of one failed as "being used by another process": a rename was left in its caller and not in the declaration, with Rider's `~` copy of the file beside it
- The JSON form gives a declaration a source generator wrote at its name in its generated file: `file` null, its `line` and `column` there, and `generator` and `hintName`, such as `Shapes.Generators.SwatchGenerator` and `Swatch.g.cs`, in `go_to_definition`'s declarations, `browse_namespace`'s types and `get_call_hierarchy`'s call sites. A member generated into a partial type was at the type's name in the file of its other part, a wholly generated type had no line, and a call in generated code had the file `""`
- `search_symbol` lists each declaration a source generator wrote that it finds: it listed only the first
- Under heavy load, the first call after a file was deleted or added on disk could answer as if it hadn't been, after waiting 10 seconds, with a note that the file was still, or not yet, in Rider's project model: Rider's frontend had taken the request to rescan the file's folder and then not passed the change on. While a call waits for Rider, it now asks again each second
- `find_usages` lists the usages in code a source generator wrote, under the generated file, `[generated by Shapes.Generators.SwatchGenerator] Swatch.g.cs`, and counts them: it left them out
- The text answers name where a source generator's code is by its generated file and the generator, `[generated by Shapes.Generators.SwatchGenerator] Swatch.g.cs:6`, wherever they write a path for any other file: a declaration in `go_to_definition`, `get_symbol_info`, `get_symbol_source`, `find_usages` and the call trees, and a call in the incoming tree. They said `[no source]` or `[generated]`, or put a member generated into a partial type at the type's other part; `get_symbol_info` said nothing of where it is declared, and the incoming tree wrote such a call's line as `:6:`
- `get_diagnostics` and `inspect_code` say, beside a cref to a C# 14 extension block's member, `extension(T).Member`, that ReSharper 2026.3 resolves no such cref and only a build that generates the documentation file checks it. They gave its "Cannot resolve symbol 'extension'" as one more cref to fix, of a comment the compiler accepts
- `rename_symbol` lists only the files whose text it changed. A rename right after a dry run listed every file the dry run had changed as well: ReSharper's symbol cache binds those files' declarations anew in the next transaction, which counted them
- A member's name stands for every overload of it in `find_usages`, `go_to_definition`, `get_symbol_info`, `find_implementations` and `get_call_hierarchy`, and in `get_symbol_source` with `allDeclarations`; without it, `get_symbol_source` says how many overloads there are. Each worked on whichever overload ReSharper listed first. A position still stands for the one there. `go_to_definition`'s JSON form gives a declaration for each overload, each with a `signature`
- A signature, in every tool's text and in the JSON forms' `signature`, writes a parameter's modifiers before its name, `this`, `params`, `ref`, `out`, `in` or `ref readonly`, and its default value after its type, `unit:string = "cm"`: what tells apart overloads such as `TryParse(s:string, out result:int)`. A compiled member's types are written as C# writes them, `int` and `char[]`, where they were `Int32`, and an array's type was left empty
- `get_call_hierarchy` tells overloads apart, and follows calls from one overload into another; its outgoing tree follows the calls an expression-bodied member makes, which it missed
- A type declared in parts is shown by the part in the file named after it, `IThreadGate.cs` rather than `IThreadGate.Implementation.cs`, wherever a tool shows one declaration
- A position past the end of its line answers that the column is outside the line, quoting the line as Rider has it, where it answered that ReSharper failed with an `ArgumentOutOfRangeException`
- `list_symbols_in_file` keeps a type's members under it after a generic method, where they came under a heading named after the type parameter
- `get_call_hierarchy`'s incoming tree no longer takes a doc comment's `cref` or a `nameof` for a call, nor lists an override as calling itself through its own `base` call
- An edit right after a file changed on disk, such as a `rename_symbol` in a file a script had just rewritten, lands where it should: before an edit, the disk sync gives the file watcher 100 ms and asks Rider's frontend to rescan every file it suspects. When one of Rider's two copies of the file hadn't yet taken in the change, the edit's changes landed at the old offsets, turning `KindOfUnansweredItem` into `KinSuggestionsm`. A saved file that doesn't hold the text the edit gave it gets a WARNING in the answer, with the first line that differs
- After an edit, a file whose copy in Rider went back to the text before the edit, as when Rider reads in its own save before the file is written, is reconciled with disk. The edit answered, after a 10-second wait, that Rider hadn't saved the file, and `move_type_to_namespace` left the file where it was
- `get_file_errors` and `inspect_code` with `changedSince` make one git call fewer, the one that timed out on a machine under heavy load, and a git call that takes longer than 15 seconds answers to retry, or to name the folders to cover in `filePaths`. It answered "git rev-parse timed out after 15s"
- A call naming a file in a Git worktree no open solution is in now receives an immediate routing error unless it explicitly selects a solution. Previously the caller could wait 10 seconds for a reply that the file was in no project, with `isError` set to `false`.
- A peer Rider that ended without deregistering, such as in a crash, is now forgotten before the next call is routed, once nothing listens on its port, and otherwise at the first call to it, which answers that the solution is no longer available: `list_solutions` drops every solution registered on its port, and a call that names no solution is no longer refused with "Multiple solutions are open". Until now each call to it failed, and `list_solutions` went on listing it.
- The first call after a file is deleted on disk now sees the deletion: `search_symbol` and `find_usages` no longer find the types it declared, and `get_file_errors` reports their uses as unresolved. Until now Rider could still have the file for some seconds. A file that Rider keeps in its project after deletion, such as a linked one, delays only the first call after it, which says so.
- When Rider's caches of a solution are corrupted, which a desktop Rider shows in a notification asking for a restart, every answer from that solution says so in a WARNING, `/health` says so as `cachesCorrupted`, and `inspect_code` runs the file daemon rather than take solution-wide analysis's results, which then stay as they were for the files that use a declaration that changed. The standalone primary opens such a solution again, with new caches, as soon as no call uses it. In a private Rider whose caches had failed, `inspect_code` answered for half an hour errors from a moment when a file was half written, which the build didn't have
- A call right after a file changed on disk reads the file as it is, where it could read ReSharper's caches of the file as it was: `get_file_errors` answered "{ expected" where a method's body had begun before a comment above it grew, and "Cannot resolve symbol" for a member of a class that a grown comment had moved, of files that built cleanly. ReSharper counts its caches of a file current until Rider's project model registers the change, which the standalone primary's private Rider does every 15 seconds unless asked, while Rider's copy of the file already held the new text. The disk sync now rebuilds ReSharper's caches of each file changed on disk whose change the project model hasn't registered, as ReSharper does when it finds them inconsistent, and asks Rider to rescan it
- A peer's solution in `/health` says why its health failed, as `healthFailed`, when it failed for another reason than
  the peer not answering at once, and the top-level `indexing` then reads true, as for a solution of the Rider's own
  whose health failed. It said only `reachable: false`, and the reason went to the log at Verbose.
- `find_usages` lists the calls the compiler makes to an interpolated string handler for each `$"…"` converted to it:
  its constructor, its `AppendLiteral` and each `AppendFormatted` overload. It found none, as ReSharper's search reads
  only the files that hold the member's name, which no `$"…"` does. A handler member's search now reads the
  interpolated strings of every file that can see it, too.
- `find_usages` gives a usage in a doc comment, such as a `cref`, the line it is on. It gave the line the doc comment
  begins on.

## [0.15.1]

### Fixed

- A rename right after a dry run of it could leave doc comments stale: renaming a type parameter of Compze's `TeventApplyingPart` renamed every use in code, and none of its `<typeparamref>` tags. A dry run's rollback left the file's tree without its doc comments' references; ReSharper now parses the files a dry run changed anew, for `rename_symbol` and `move_type_to_namespace`
- `rename_symbol` failed with "OperationCanceledException: The operation was canceled.", dry runs included, on a type in a project that references ASP.NET Core, whenever ReSharper hadn't yet cached the project's controllers: Rename looks for them, to find the files to rename with the type, with a search on several threads, which can't read while the tool holds the write lock. It now runs as Rider's Rename does, under a read lock, and so does `move_type_to_namespace`

## [0.15.0]

### Added

- A JSON form of `go_to_definition` and `browse_namespace`, for programs to read, such as the .NET Terminal Symbol Linker: `format: "json"` answers one JSON object, with 1-based lines and columns, bare C# names, and kinds from a fixed set of C# words. `go_to_definition` gives every declaration a name stands for, one shape whether found, ambiguous or unknown; `browse_namespace` gives each namespace's types, the types nested in them, and with `includeMembers`, their declared members, extension blocks with their receivers among them. A solution still loading answers an error rather than a partial result
- `browse_namespace` takes `includeMembers`, in the text form too: each type's declared members under it
- `inspect_code` takes `changedSince` (a git ref) or `changed: true`, as `get_file_errors` does: it inspects every source file changed since then, committed or not, and the untracked ones. The guide a client gets on connecting says which tools take it: it read as `get_diagnostics`' before

### Fixed

- Rider 2026.3 started a second MCP server for each Rider, with no solution, on a port of its own: in the lightweight backend it runs beside the solution's. Whenever that one got the base port first, it served as the primary. The plugin now loads only where ReSharper's inspections run
- `get_symbol_info` with `includeMembers` lists a C# 14 extension block as C# declares it, `extension(circle:Circle)`, with its members under it. It listed the block as a class named `$extension`, and each member as the static method the compiler makes of it, such as a property `Diameter` as `get_Diameter(circle:Circle)`. A member's containing type is the block in its class
- A C# 14 extension block's member is named as C# names it, `ShapeExtensions.Grown`, wherever a qualified name is given, and naming it finds it. Its name was ambiguous with the static method it compiles to, and showed ReSharper's `$extension` (`search_symbol` printed `$extension.Grown`)
- A call that reaches a new file's types by name, such as `search_symbol`, finds them right after the file is created on disk in a project's folder. The call waited for a new file only when it named the file, and found nothing until Rider had taken it in
- A delegate's members are no longer listed as declared: its constructor, `Invoke`, `BeginInvoke` and `EndInvoke` are the compiler's
- `get_symbol_info`'s doc lines keep the names a doc comment links to: every `<see cref>`, `<paramref>` and `<typeparamref>` was left out, so "The sum of the areas of `<paramref name="shapes"/>`." read "The sum of the areas of ."

## [0.14.1]

### Fixed

- Rider logged an error at every start, "Unknown element: getting-started": the plugin's descriptor had an element Rider doesn't know. What it held, how to configure an MCP client, is in the README

### Changed

- The plugin's description on the Marketplace lists every tool: `move_type_to_namespace`, `inspect_code` and `reload_projects` were missing

## [0.14.0]

### Changed

- Requires Rider 2026.3 or later: the plugin is built against its SDK, so it no longer bridges API changes between Rider versions by reflection, and every Rider it supports is the one it is tested on. Rider 2025.3 to 2026.2 keep version 0.13.0
- `rename_symbol` renames a type's file named after it, as Rider's Rename does, and lists it in `renamedFiles`; the file kept the old name. A dry run renames no file
- Edit tools save the files they changed before they answer, so that a build started right after the answer builds the edit: Rider saved them a while later. Files with unsaved changes before the edit, such as someone's typing in Rider, are left for Rider to save. A file Rider hasn't saved within 10 seconds is named in a note, which says how the file differs from Rider's copy
- No use of deprecated platform API: the Kotlin compiler no longer generates a forwarding method for the deprecated `StatusBarWidget.getPresentation(PlatformType)` into the status-bar widget, which the Marketplace's verifier reported as two usages of deprecated API

### Added

- `move_type_to_namespace`: ReSharper's Move to Another Namespace, checked: if the declaration didn't move, nothing is changed and the answer says so. Files that call the type's extension methods get the `using` the move gives them no other way. The file moves to the folder of the new namespace, made if missing, once it holds only types of that namespace, and its namespace is made file-scoped again when the code style has it so. A dry run says where the file would go
- `apply_suggestions` takes a `scope`: `file` (the default), or the file's `folder`, `project` or the whole `solution`, as Rider's Fix in folder/project/solution. The file is where the fix is found
- `apply_suggestions` says how many files each fix changed. A fix in a wider scope skips the files in which Rider's solution-wide analysis found no such issue, and those results lag a change of settings, such as a new `.editorconfig`: with no file changed, the answer says so and why
- `inspect_code`: ReSharper's inspections over files, folders, projects or the whole solution, run by the engine of Rider's Inspect Code against its live model, in parallel. With Rider's solution-wide analysis on and complete, its inspections are in too, such as `UnusedMember.Global`: the whole-solution sweep that took `jb inspectcode`. Counts per inspection, then rg-style lines; filters by severity and inspection id
- `reload_projects`: Rider's Reload Project for the projects of the given files, project files or folders, and a wait until Rider has loaded them and ReSharper has indexed the result. For a project whose model in Rider is stale, such as a new view's code-behind that reports `InitializeComponent` unresolved
- The server tells connected clients when its tools change, with `notifications/tools/list_changed` on the event stream they hold open, so a new tool appears without a reconnect

### Fixed

- `rename_symbol` renames a positional record's property, through the record's parameter that declares it, as Rider's Rename does; it answered that the property "has no source file"
- `rename_symbol`'s `changedFiles` left out the files of the implementations and overrides it renamed with the symbol: it is now the files the rename changed
- Answers ended with `(index still building — results may be incomplete)` though the solution was indexed: every edit tool's, as the edit's own changes, and a dry run's rolling them back, set ReSharper indexing the files they changed; and most answers right after a file was edited on disk, as reloading it does too, for tens of milliseconds. The note now says that ReSharper was indexing as the call's work began, for longer than the second the call waits for it
- Failures are reported, not hidden. `get_diagnostics`, `list_quick_fixes`, `apply_quick_fix` and `apply_suggestions` answered an empty or partial list when ReSharper failed to read a highlighting or a fix, or a daemon stage failed; they now say what was skipped, and when the list may be incomplete. `apply_quick_fix`, `complete_at` and `generate_members` answered a failure as an ordinary result; it is now an error, logged
- An edit tool went ahead on a file it couldn't read from disk, such as one another process was writing, as if Rider's copy matched it; such a file now counts as differing, and edits wait for it
- `/health` read as ready when a solution's own health check failed; such a solution now counts as not ready, and says why
- The primary server dropped a peer Rider whose call was slow or answered an HTTP error; it now drops one only when nothing listens on its port
- A line or column outside the file is answered with what's out of range, by every tool that takes a position
- `search_symbol` finds a type by its qualified name, `Shapes.Circle` or `System.IO.MemoryStream`, and a member through a qualified type, `Shapes.IShape.Area`; a qualified name was taken for `Type.Member` and found nothing
- `get_symbol_info`'s member listing says each member's access, `private`, `public` and so on: a compiled type's listing holds its private members too, and nothing told them apart
- `get_call_hierarchy` on an implementation finds the callers that call it through its interface or base member, and says which member each was found through; it found none before
- `get_call_hierarchy` finds callers that are properties, fields or constructors, such as an expression-bodied property; only method callers were found before
- `find_usages` follows the source members a member implements or overrides, through ReSharper's own super-member search instead of a match by name and parameter count, and no longer follows compiled ones: following `IDisposable.Dispose` listed every `using` in the solution. It names the compiled ones it didn't follow
- A position on the variable of a `using var` line resolves to the variable, not to the `Dispose` the `using` calls: `rename_symbol` there renamed the type's `Dispose` method. Generally, only a reference whose own text holds the position counts
- Declaration locations (`get_symbol_info`'s `declared:`, `go_to_definition`, `search_symbol`, `find_usages`, `find_implementations`, `get_type_hierarchy`, `browse_namespace`, `generate_members`) are the line and column of the declaration's name, not the first line of its doc comment

## [0.13.0]

Forked and renamed.

- Forked from Joshua Light's MCP Server for Code Intelligence 0.12.0 as .NET Analysis&Refactoring MCP, with an id, a default port (23751) and a port variable (`DOTNET_ANALYSIS_AND_REFACTORING_MCP_PORT`) of its own, so it can be installed beside the original
- Works on Rider 2026.3: every tool call failed there with a `MethodAccessException`, because `AllDocumentsAreCommittedReadConstraint` became internal
- No more "Multiple solutions are open" for calls that name no file when only one solution is open: Rider 2026.3's lightweight backend registered a solution without a file, which is now skipped
- Type headers in `get_symbol_info`, `go_to_definition`, `list_symbols_in_file` and `flow` say `sealed`, `static` or `abstract` as declared, instead of `static` for every type; an interface no longer lists `object` as its base type

## [0.12.0]

Trustworthy after disk edits.

- Files edited on disk (by scripts, `sed`, heredocs) are synced before every call: the server watches the work tree, reconciles stale documents with disk the way Rider's file watcher does, and asks Rider to rescan new files so they join their project. Documents with unsaved edits in Rider are never touched
- Edit tools (`fix_usings`, `format_file`, `rename_symbol`, `generate_members`, `apply_quick_fix`, `apply_suggestions`) refuse while Rider's copy of a file differs from disk, instead of saving old text over a newer edit. Dry runs are never refused
- One element ReSharper cannot read no longer fails a whole call: solution-wide and file-wide walks skip it and say so in one line, and every batch tool isolates its items
- `go_to_definition` and other position-based tools no longer crash near string literals; when resolution still fails, the identifier is resolved by name
- `get_file_errors`: one error per unresolved reference, inspection failures collapsed into one line, one line for a project that is not loaded, `maxDiagnostics` (errors first), and likely source-generator false positives marked as unverified
- `get_file_errors` `changedSince: "<git ref>"` / `changed: true` checks every changed source file in one call
- Symbols compiled into referenced DLLs resolve by name; `get_symbol_source` and `go_to_definition` return ReSharper's decompiled source; `search_symbol` has `includeLibraries`
- Names like `Type.Member`, `Wait<M>`, `Execute(int)` work in every by-name tool, with a case-insensitive fallback
- Errors name the next step: "did you mean" candidates for unknown symbols, whether a missing file exists on disk, and one-line crash reports (the stack trace goes to the IDE log)
- `find_usages` prints rg-shaped output by default (relative path, then `line: code`), with `mode: "files"`, `pathPrefix`, `excludeTests`, and a top-files summary for popular symbols
- `initialize` returns usage instructions; `GET /health` reports open solutions, indexing and pending disk changes; results note when the index is still building
- With several solutions open, a `filePath` picks the solution that contains it; relative paths may start at the repository root or the solution's folder

## [0.11.2]

- Fix `get_file_errors` failing with an `IndexOutOfRangeException` from ReSharper's injected-language scan: the tool no longer asks string literals for references (an injected regex or HTML is never a compile error), so the scan is not triggered
- `get_file_errors` now isolates failures per node and per file: a node ReSharper cannot inspect is reported as a warning and a file that fails no longer loses the rest of the batch

## [0.11.1]

- Keep Rider navigation responsive during MCP searches and usages by running read operations as interruptible background work
- Prevent daemon analysis under a write lock in `apply_suggestions` and `apply_quick_fix`, addressing the reported navigation deadlock
- Revalidate prepared fixes when IDE writes intervene before application; keep suggestion listing and dry runs read-only
- Use indexed lookup for absolute and solution-relative file paths

## [0.11.0]

- Fix `rename_symbol` failing with a NullReferenceException on newer Rider builds (e.g. 2026.2): the rename machinery reads the ambient `CompilationContextCookie`, which the IDE establishes but a headless caller must set up itself
- Fix `list_quick_fixes` and `apply_quick_fix` on newer Rider builds: expand quick-fixes via the stable `IQuickFix.CreateBulbItems()` instead of an internal API whose signature differs across builds
- `apply_quick_fix` now accepts the `fixId` that `list_quick_fixes` reports (e.g. `OptimizeImportsFix`) as well as the fix's display text — previously the two tools disagreed on what a fix id was
- Better bug reports: tool errors now include the full exception with stack trace, and exceptions crossing from the R# thread keep their original stack

## [0.10.0]

- New `apply_suggestions` tool: apply inspection quick-fixes across a whole file by inspection id — e.g. convert every explicit constructor into a primary constructor. Position-free and file-wide (complements `apply_quick_fix`), driving ReSharper's "Fix all in file" engine headlessly. Filter with `inspectionIds` or pass `all`; preview with `dryRun`; batch via `filePaths`

## [0.9.0]

- Nine new agentic tools for navigation, diagnostics, and refactoring
- Read/navigation: `get_symbol_source` (full declaration source), `get_call_hierarchy` (incoming/outgoing callers), `get_type_hierarchy` (super/subtype tree)
- Diagnostics: `get_diagnostics` (daemon inspections with severity and quick-fix availability), `list_quick_fixes` (available bulb actions at a position), `complete_at` (code completion suggestions)
- Write/refactoring: `rename_symbol` (semantic solution-wide rename with dry-run support), `generate_members` (generate constructors/overrides/etc.), `apply_quick_fix` (apply a bulb action at a position)

## [0.8.0]

- New `flow` tool: describe the control flow of a method or type — execution steps, branch conditions, loops, try/catch paths, inlined call targets (configurable depth), and why-hints from code comments

## [0.7.0]

- Batch mode: most tools now accept multiple inputs in a single call, reducing round-trips when querying several symbols or files at once
- Symbol-based tools (`find_usages`, `get_symbol_info`, `find_implementations`, `go_to_definition`) accept a `symbols` array
- File-based tools (`get_file_errors`, `list_symbols_in_file`, `fix_usings`, `format_file`) accept a `filePaths` array
- `search_symbol` accepts a `queries` array; `browse_namespace` accepts a `namespaceNames` array
- `find_usages` now supports `maxResults` parameter to cap results on widely-used symbols

## [0.6.1]

- Fix deprecated `URL(String)` constructor usage — replaced with `URI(String).toURL()` for Java 20+ compatibility

## [0.6.0]

- New **format_file** tool: format, clean up, or apply code style to files using ReSharper's CodeCleanupRunner
- Peer-to-primary promotion: when the primary Rider instance closes, a peer automatically takes over the primary port
- Watchdog health checks: periodic self-checks detect unresponsive servers and trigger recovery
- find_usages now transitively searches interface/base method usages — finds call sites through abstractions
- find_implementations supports `maxResults` parameter to prevent overflow on widely-implemented interfaces
- Smarter file resolution: relative paths, case-insensitive matching, and suffix/partial path matching
- Better error messages: unresolvable symbols show the reference name; wrong-kind symbols suggest the correct kind
- HttpListener robustness: consecutive errors trigger in-place listener recovery; restart waits for old thread to exit
- Source-generated and sourceless types handled gracefully instead of crashing
- Symbol resolution reordered: references resolved before declarations for correct cursor-on-usage behavior

## [0.5.1]

- Streamable HTTP transport: upgrade MCP protocol from 2024-11-05 to 2025-03-26, enabling compatibility with clients like Codex that use the newer transport
- GET requests now return a valid SSE stream (text/event-stream) instead of 405, so clients that probe with GET during discovery work correctly
- DELETE requests accepted for session termination per Streamable HTTP spec
- Mcp-Session-Id header sent on all responses; mismatched session IDs rejected with 404 per spec
- JSON-RPC notifications (no id) now correctly return 202 Accepted with no body
- Protocol version negotiation: server accepts both 2024-11-05 and 2025-03-26 clients
- Proper Allow header (GET, POST, DELETE, OPTIONS) on 405 responses

## [0.5.0]

- New **fix_usings** tool: automatically adds missing using directives in C# files by resolving unresolved type references against the solution and referenced assemblies
- Unambiguous types (single candidate namespace) are auto-fixed; ambiguous types are reported with candidates
- Interactive disambiguation: call again with `resolutions` parameter to resolve ambiguous imports (e.g. `{"ILogger": "Microsoft.Extensions.Logging"}`)
- First write-capable tool — introduces IMcpWriteTool marker interface and write lock dispatch infrastructure

## [0.4.1]

- Fix symbol-by-name resolution for partially qualified names (e.g. "MyClass.MyMethod") — previously failed when the input wasn't a full namespace path

## [0.4.0]

- Compact text output: all tools now return concise plain-text instead of verbose JSON, significantly reducing token usage for LLM consumers
- New FormatSignature helper produces one-line signatures like "static method DoStuff(x:int) : void"
- Members in get_symbol_info shown as compact signature lines instead of nested JSON objects
- search_symbol, find_usages, find_implementations, list_symbols_in_file, browse_namespace, get_solution_structure, get_file_errors all use compact text format

## [0.3.1]

- Path-segment matching for solutionName: use a unique directory name (e.g. "my-repo") instead of the full path to target a solution
- list_solutions now includes uniquePathSegment hints for solutions with duplicate names
- Increase default snippet length from 200 to 2000 characters for richer context in tool results

## [0.3.0]

- Multi-solution support: multiple Rider instances accessible through a single MCP endpoint using primary/peer architecture
- New list_solutions tool to discover all open solutions
- Optional solutionName parameter on all tools for targeting a specific solution
- Automatic stale peer cleanup when a Rider instance closes or crashes

## [0.2.1]

- Performance: search_symbol and symbol-by-name resolution now use R#'s symbol cache instead of brute-force PSI tree walking — orders of magnitude faster on large solutions
- Fix cascading timeout bug: timed-out requests no longer block the R# thread, preventing snowball failures when parallel tool calls queue up
- Increase tool execution timeout from 30s to 120s to handle queued parallel requests
- Fix macOS plugin install path (plugins/ subdirectory)

## [0.2.0]

- find_usages: results grouped by project and file with counts; excludeDeclarationFile option; per-line deduplication
- find_implementations: direct vs indirect classification with via chain
- get_symbol_info: filter compiler-generated record members (operators, accessors, parameterless ctors)
- search_symbol: dot-qualified queries (e.g. "IProfile.Fake") match by ContainingType.MemberName
- list_symbols_in_file: filter get_/set_/add_/remove_ accessor methods
- browse_namespace: flag generated source files

## [0.1.0]

- Initial release with 9 MCP tools
- Language-agnostic PSI support (C#, F#, VB)
- Symbol resolution by name or file position
- Ambiguity detection with candidate list
