# On-demand Royder for trusted Git checkouts

The standalone primary serves the ordinary MCP tools when every IDE is closed. An absolute file argument opens the
owning solution in a shared private Rider JVM. This works in each main checkout listed in `repositories`, in every
main checkout directly in a folder listed in `repositoryFolders`, such as `C:/Dev`, and in their registered linked
worktrees. Both lists are read from the settings file at each call, so a repository cloned into such a folder, or
added to a list, is trusted from the next call, with no restart. A call on a checkout outside them is refused with
what is trusted. Calls for a checkout open in ordinary Rider go to that Rider, including its unsaved-document
handling.

The private JVM starts without opening a solution. For each request to open one, it creates an IntelliJ project
with its own settings directory in the private run folder and initializes Rider's backend with the real solution
filename. Navigation and edits use the original checkout. The headless project saves its own workspace state;
the desktop's tabs, workspace and project settings stay in the checkout.

The private Rider's ReSharper settings are the everyday Rider's, so that a severity is the same whichever Rider
answers. Each start injects the everyday global settings file, `%APPDATA%/JetBrains/<Rider>/resharper-host/GlobalSettingsStorage.DotSettings`,
and the files it injects, such as Magnus's `MyResharperSettings.DotSettings`, into the private profile's own global
file, in Rider's order. Injected, they are read where they are, not copied.
A solution's and a project's settings files apply from the checkout, as in any Rider.

## Prepare an installation

On Windows with the installed Rider, Royder plugin, .NET SDK and PowerShell 7.4+, build a fresh package.

~~~powershell
./tools/Build-HeadlessRoyder.ps1 -OutputDirectory C:/Royder/packages/current-build
~~~

Use a new directory for each build. Its `RiderHost/package.json` names the pinned tools build. Put the following
settings in a JSON file, substituting the local paths, **the exact build string from that manifest**, and available
ports.

~~~json
{
  "port": 24930,
  "desktopPort": 23751,
  "maxPrivateWorktrees": 9,
  "repositories": ["C:/Users/magnu/.claude"],
  "repositoryFolders": ["C:/Dev"],
  "catalogFile": "C:/Royder/state/catalog.json",
  "rider": {
    "riderHome": "C:/Users/magnu/AppData/Local/Programs/Rider",
    "assetsDirectory": "C:/Royder/packages/current-build/RiderHost",
    "toolsBuild": "<build from package.json>",
    "toolsFolder": "C:/Users/magnu/AppData/Local/Royder/tools",
    "remoteDevPort": 24931,
    "backendMcpPort": 24941
  }
}
~~~

The private Rider's profile, about 2 GB of caches, indexes and packages, is in the primary's own temporary folder,
`Royder/private-rider/<package>`, named after the folder the primary runs from: the user's temporary folder, for a
primary the sign-in task runs. The private Rider builds it anew, with a cold start, when it is gone, so cleaning out the
temporary folder is safe. `rider.profileDirectory` names another, as the checks and the catalog capture do, each with
a profile of its own. A package from before 2026-12-08 needs it named: its manifest lacks
`profileInTheTemporaryFolder`, and the update names the folder the primary would have taken.
Keep a profile's path short: in `verify_update.ps1`'s first layout, a profile at 124 characters made the private
Rider's first open fail within 5 seconds of its start, "Private Rider stop failed: Cleanup verification failed", and
the same package opened at 96 (2026-12-08). Most likely one of its own paths, deeper in the profile, passed Windows'
260 characters: the cause wasn't recorded. The everyday profile's path is 62 characters long, and 85 until then.

`toolsFolder` is optional. It names a folder of tools builds, here the one `everyday deploy` deploys to: the private
Rider serves its newest build for the packaged host, and swaps to a newer one between calls, as the desktop Riders
do. A tools change then reaches the checkouts the primary opens without a new package. The pinned build is served
while that folder has none for the host, such as after a host change the package doesn't have yet. Without
`toolsFolder`, the private Rider serves the pinned build only, which is what capturing a catalog and the verification
below need.

Choose a restored solution in a trusted main checkout or linked worktree. Preparing the catalog briefly
opens that solution, captures its real MCP handshake and tool definitions and shuts the private JVM down. If ordinary
Rider already owns that checkout, capture uses its endpoint and verifies the build there. A matching
catalog can also be captured from a running sandbox with `capture-catalog <port> <build> <catalog-file>`.

~~~powershell
$primary = 'C:/Royder/packages/current-build/Royder.Primary.exe'
$config = 'C:/Royder/state/primary.json'
& $primary prepare-catalog $config C:/Dev/my-agent-worktree/ReSharperMcp.sln
& $primary serve $config
~~~

The listener binds only `127.0.0.1`. Keep the existing MCP server key and use the primary's URL. The example puts
the primary next to the everyday Rider endpoint so it can be tried without restarting an IDE. For an everyday rollout
on the existing public port, install `%LOCALAPPDATA%/Royder/primary/settings.json` with
`port` set to 23751 and `desktopPort` set to 23761. At startup the Rider plugin reads the desktop port from that
file (`RoyderFolder.InstalledPrimarysSettings`), and a host from before 2026-12-08 from
`%LOCALAPPDATA%/DotNetAnalysisAndRefactoringMcp/primary/settings.json`, which the junction there leads to.
An explicit `DOTNET_ANALYSIS_AND_REFACTORING_MCP_PORT` still takes precedence for isolated Riders. Each backend
cluster reserves ten consecutive MCP ports. Omit `desktopPort` on an installation with no ordinary Rider.

The primary holds `rider.backendMcpPort` and each private backend needs one of the next nine ports. Set
`maxPrivateWorktrees` at the top level to limit how many worktrees the private Rider can serve at once.
It accepts 1 through 9 and defaults to 9. A lower value reduces the number of backends that can use memory.
Worktrees open in desktop Rider use a separate cluster.

To run the primary at Windows sign-in, register the task under the current user's account. The command leaves
the task ready. For a cutover on 23751, start the task after the old ordinary Rider releases that port.

The task runs the primary in a console with no window: `conhost.exe --headless`. A console program the task
starts otherwise gets its console from the default terminal, Windows Terminal on Magnus's machine, whose window
`-WindowStyle Hidden` only minimizes. On 23 November 2026 that window, titled with `powershell.exe`'s path, was
closed as a stray one, twice, and closing it ended the primary with `0xC000013A`, leaving every session without
Royder.

The task also starts the primary again within a minute whenever it has ended, while the user is signed in: a
second trigger fires every minute, and does nothing while the primary runs. Task Scheduler's restart settings
cover only a start that fails. To keep the primary stopped, `Disable-ScheduledTask -TaskName RoyderPrimary`
first. `Stop-ScheduledTask` ends only the task's console host and leaves `Royder.Primary.exe` running: end
that process to stop it (2026-11-24). Each run's log, under `logs/`, starts with the time the task started it and the time the machine started,
and ends with the primary's exit code, which the headless console host doesn't pass on to the task.

~~~powershell
./tools/Register-RoyderPrimaryAtLogon.ps1 -PrimaryExecutable $primary -SettingsFile $config
Start-ScheduledTask -TaskName RoyderPrimary
~~~

For subsequent local updates, stage the new package and its verified `catalog.json` together in a new
directory. `tools/Update-InstalledRoyderPrimary.ps1 -PackageDirectory <directory>` writes the new settings and starts
the new primary beside the running one, which hands it the public port's listening socket and the MCP session its
clients hold (`Transport/PublicPort.cs`). The port refuses no connection meanwhile: until 2026-11-28 an update stopped
the primary first, and Claude Code drops a server's tools at a refused connection. The previous primary goes on serving
the connections it had for 5 seconds, each answer closing its connection, then answers the calls in flight, closes its
projects, stops its private Rider and exits. The new one opens no project before then, since that Rider holds the ports
its own listens on, and takes the private Rider's base port only then: the old one holds it until its private Rider has
stopped, so that no backend finds it free while a private Rider runs. The update waits for that, and keeps the old settings for rollback. A primary from before
2026-11-28, whose health names no `primary`, can't hand its port over: the update stops it gracefully first, and the
port refuses connections until the new one has started. Earlier packages that lack the `stop` command require a
coordinated stop first.

During a hand-over the sign-in task runs two instances: the update registers it with parallel instances and no
repeating trigger, starts it, and registers it as usual once the new primary serves. Windows' TCP table goes on naming
the process that bound the port first, also once it has handed the port over and ended: the update asks the primary's
health which process serves it.
Each package's private Rider has a profile of its own, `Royder/private-rider/<package>` in the primary's temporary
folder, about 2 GB. Once the new primary answers, the update deletes every package but the new one and the previous
one, which a rollback uses, each with its profile, and the settings' backups but the newest. It finds the profiles in the
user's own temporary folder, `TMP` in the user's environment, which the sign-in task gives the primary: not in its own,
since an agent's process has `C:\Dev\AgentTMP`. To roll back, run the update with the previous package's folder.

**The first update from an installation in `%LOCALAPPDATA%/DotNetAnalysisAndRefactoringMcp`,** from before
2026-12-08, moves it to Royder's folder ("Royder's folders" in the airule `Fprojs/Royder/CLAUDE`). It copies the
settings to `%LOCALAPPDATA%/Royder/primary` and installs from there, with the tools folder there too. Once the previous
primary and its private Rider have stopped, `tools/Move-RoyderOutOfItsOldFolder.ps1` renames the old folder aside and
puts a junction to Royder's folder in its place, for the desktop Riders started before their host moved, which read the
settings and the tools builds there, and for the symbol linker. It moves the tools builds, the call records, the logs
and the previous package into Royder's folder, and deletes the rest: the private Riders' profiles and the old packages.
While nobody holds the sandbox turn, it also moves the sandbox's history into Royder's folder and deletes the sandbox
Riders' old folders. What is in use stays, with a warning, and the next update moves it. It does nothing once done.

A new package is needed for a change to the primary, the host or the management plugins, not for a tools change.
`-ToolsFolder <folder>` adds `toolsFolder` to the settings; an update keeps the one they name.

On this machine, `tools/New-RoyderPrimaryPackage.ps1 -Install` does all of it, from the checked-out commit:

~~~powershell
./tools/New-RoyderPrimaryPackage.ps1 -Install
~~~

It first runs the checks that need no Rider, `tools/Test-RoyderPrimaryWithoutRider.ps1` (see Verification), and
packages nothing when one fails. Without `-Install` it builds the package and captures its catalog, and installs nothing.
It stages the package in its own temporary folder, `Royder/packaging`, and moves it into
`%LOCALAPPDATA%/Royder/primary/<commit>`, then captures the catalog with a settings file in
`Royder/catalog-capture-<commit>` in its temporary folder. That file has no `desktopPort`, so the capture opens its own
private Rider rather than verifying the desktop's build. It uses ports other than the running primary's (24930, 24931
and 24941) and a profile directory of its own beside the settings, about 600 MB, deleted afterwards with them. `catalogFile`,
`assetsDirectory` and `toolsBuild` are the package's, and it names no `toolsFolder`, so the capture checks the
package's own build. The update refuses while the primary has a managed project open; `-Install` has it retry until
they have closed, which they do after 30 idle minutes (`idleSeconds`), for an hour at most. A package built before
installs the same way: `Update-InstalledRoyderPrimary.ps1 -PackageDirectory <package>
-MinutesToWaitForTheManagedProjectsToClose 60`.
`Update-InstalledRoyderPrimary.ps1 -CloseOpenProjects` doesn't wait: the previous primary closes them as it stops,
once the calls in flight are answered, and their agents' next calls open them again, cold. Projects in a journal
whose private Rider runs nothing any more, its run stopped or failed with no process left, count as closed.
Shutdown cancels any warm-ups still in progress and waits for them to close their projects and finish writing
the worktree journal before it recovers that journal and releases the profile.

**When the running primary can't close its projects,** as on 2026-11-24 when every close failed, the update would
wait out its hour. Stop it by hand first, then update: `Disable-ScheduledTask -TaskName RoyderPrimary`, end
`Royder.Primary.exe`, write an empty `stop.request` into the run folder that the profile's `current.json` names (the
profile: `%LOCALAPPDATA%/Temp/Royder/private-rider/<package>`), and
wait for that run's `state.json` to say `Stopped` with no survivors (10 seconds then). A graceful `stop` would try the
failing closes again. `Enable-ScheduledTask -TaskName RoyderPrimary`, since the update expects the task enabled, and
run `Update-InstalledRoyderPrimary.ps1 -PackageDirectory <package>` straight after.

**When Rider updates,** the private Rider no longer starts: its two management plugins use Rider's internals and are
pinned to the Rider build their package was built against, and every on-demand open answers that Rider was updated.
Build a package on the new Rider, verify it with `tests/headless/verify_on_demand.py`, and install it, as above:
`New-RoyderPrimaryPackage.ps1` stamps the new build into both plugins. On 2026-11-24 a security update from
263.7307.325 to .355 stopped on-demand opens from 21:39 to 22:00.

## Call and removal behavior

- A cold `tools/list` works immediately. File tools open a trusted main checkout or linked worktree on first use: of
  the solutions Git lists there, the one that fits the files best, as for open solutions (`SolutionFit`, under
  "Multi-solution support within a Rider plugin cluster" in the airule `Fprojs/Royder/CLAUDE`). Use an absolute `.sln`
  or `.slnx` in `solutionName` when solution discovery is ambiguous. Use `warm_worktree` with `solutionPath` to start it
  explicitly. Concurrent callers share one open. Tool calls, including edits, are dispatched once.
- **The private Rider serves one solution per worktree** (`OpenOrOpeningSolution`). A call naming files and no solution
  goes to the one the worktree has open or opening when that one lists the projects of the files, before
  `.royder.json` and the rest of `SolutionFit`'s ranking (`ManagedWorktrees.SolutionFor`). A call for another of the
  worktree's solutions, named or chosen, is refused at once, saying which solution the worktree serves, or is opening,
  and to pass that one as `solutionName`, or to `close_worktree` it first to open the other. Switching would have a main
  checkout whose agents name different solutions, such as Compze's 20, open them one after the other again and again.
  Until 2026-12-10 a call for another solution closed the one open whenever Rider hadn't made it ready and opened its
  own, and otherwise waited for the open and was refused with "This worktree already serves …": on 2026-12-09 a call
  for a file of a cfproj of `~/.claude` replaced its worktree's opening `ClaudeTooling.slnx` with the cfproj's own
  solution, whose folder holds the file more closely, and the calls naming `ClaudeTooling.slnx` were refused.
- Every tool call is answered within `answerWithinSeconds`, 55 by default, since Claude Code gives up on an MCP call
  after 60 seconds and then tells the agent only "The operation timed out.". A cold open still running by then answers
  that the solution is still opening, how long the warm-up has run and what it waits for, such as Rider indexing it,
  and only the warm-up continues. A lookup Rider is still working on answers that it goes on in Rider. The 60 seconds
  is Claude Code's default per-request limit for an HTTP server; `MCP_TOOL_TIMEOUT`, or a `timeout` on the server's
  entry in `.mcp.json`, raises it. cloyt-owner-rep kept the default (2026-11-24): "still opening, retry" tells an
  agent more than a long wait.
- An edit is never answered as failed, or unanswered, while it can still land (since 2026-12-03; "An edit that
  runs out of time" in the airule `Fprojs/Royder/CLAUDE`). The primary gives the tools what is left of its deadline in
  the call's `_meta`, and they cancel an edit Rider hasn't begun by then, which never begins, and say so. An edit they
  haven't answered by the deadline Rider has begun: the answer says it may still land, and where: the files the call
  names, and any other it changes, such as those that use the symbol it renames. An edit tool's definition says it is
  one, in its `_meta`. An edit is not sent with less than half a second of the deadline left, as after a warm-up that
  took nearly all of it: the answer says so, and that nothing was changed.
  - **If the frontend answers no rescan** while the edit waits to begin, the tools cancel the edit and set
    `dev.magnus.royder/frontendNotAnswering` to true beside `dev.magnus.royder/unfinishedEdit` in the answer's
    `_meta`. The primary ends its private Rider at once and says that nothing was changed. While it ends, the primary
    refuses new calls to it. Each worktree opens again, cold, at its next call. Even one answer, including a late one
    during a retry, keeps that Rider running. A desktop Rider stays open and the answer suggests checking for a dialog.
  - **In an ordinary Rider,** which the primary never ends, an edit already begun may land at any time.
  - **In the private Rider,** the tools answer at 120 seconds that Rider is still applying it, and the primary then
    ends the private Rider at once, `abandon.request`, its supervisor ending every process of its job: none of the
    edit can land later. Not the JVM's exit, `stop.request`, which saves the documents Rider holds unsaved, part of
    the edit among them; nor ending the one backend, which on 2026-12-02 left every later close in the private Rider
    timing out for 16 minutes. Every worktree it had open opens again, cold, at its next call. The primary also ends
    it for an edit the private Rider doesn't answer at all, by its HTTP client's 150 seconds.
  - **How it ended** is told once, in a text block of its own after the next answer for the worktree, whatever tool
    that is of, but for one in the JSON form, which programs such as the symbol linker read (`LateEditOutcomes`):
    Rider's answer, or that the primary ended the private Rider, with the files in the worktree written since the edit
    was sent, by `git ls-files --modified --others` and their write times.
    A late rename batch over 1,500 characters gets a file of its own in `late-renames` beside `settings.json`.
    The next text answer gives the absolute path. Read it for every success, refusal, retry and the timing.
    If writing fails the whole answer goes inline. A single edit can list hundreds of files, so only its
    first 1,500 characters go inline. Cutting a batch there used to lose the retries at the end.
    On 2026-12-20 one rename froze the frontend for 16 seconds and saving took 13 seconds. The usage
    search cannot predict either delay. Deferring a large rename on that basis could keep it from ever
    running, so the batch still decides when to stop between edits.
  - **A narrower end, of the one stuck backend,** was not found: in the incident the frontend itself didn't answer,
    and every close goes through it.
- On the first private open, `PrivateProjectStore.open` starts the application service `remotecloseworktree.ModalDialogs`.
  Its listener stays until application disposal. It logs the title and read-only message of a modal
  prompt to the run's `log/idea.log` and gives it Cancel. On 2026-12-17 the "Cannot Save Files" prompt blocked
  every worktree in that Rider. Cancel lets Rider save the unsaved edits later. The other choice reverts them.
  Progress windows are left to finish. The desktop plugin has no such listener.
- A call the desktop Riders' port refuses is sent again each second, for up to 40 seconds: a refused connection
  delivered nothing. The port is served by the first of their backends, and when its solution closes, another backend's
  watchdog takes it over up to 30 seconds later. Until 2026-12-02 the agent got "No connection could be made because the
  target machine actively refused it", and the primary closed its project as lost, so that its retry waited for a cold
  open. A backend of the private Rider whose own port refuses a call has gone: its worktree opens again at the next call.
- **Each call for a worktree the private Rider has open goes straight to that worktree's backend,** at the port it
  answered on as Rider opened the solution. The primary holds the private Rider's base port itself
  (`Hosting/PrivateRiderBasePort.cs`), through http.sys as a backend's server listens, from before the private Rider
  starts until the primary's process ends. It answers a peer's `internal/status`, `internal/register` and
  `internal/deregister` there, so every backend is a peer and none takes the port over, and a close ends only its own
  backend. The launcher starts the private Rider only while the primary that starts it answers on the base port. Health,
  readiness, the cache checks and the private Rider's tools are read from each worktree's backend. Until 2026-12-07 a
  backend held the base port and relayed every call: closing its worktree cut the calls it relayed. On 2026-12-07 an
  `apply_suggestions` over 64 files landed and was answered "An existing connection was forcibly closed by the remote
  host", and the base port changed hands 12 times that day.
- **A call whose connection to its backend is cut** may still run there. While the backend still serves the worktree,
  the worktree stays in use, and the answer says so, and for an edit that it may have landed or still land, and where.
  The worktree isn't closed for 130 seconds, the tools' 120 and a margin, and a close meanwhile says why. A backend that
  no longer answers takes its worktree out of use: a call before the 130 seconds are up is told until when the lost call
  may run, and the first after them opens the worktree again. Until 2026-12-07 every such worktree was taken out of use
  for the 130 seconds, refusing calls with "has active calls or is closing", and then opened again cold.
- `list_solutions` lists solutions open at the time of the call. Its `hint` explains how to open another trusted
  checkout, including when the list is empty. The primary checks the local TCP listener table before contacting
  ordinary Rider, so a closed desktop endpoint adds no connection-refusal wait.
- **At the private Rider's worktree limit**, the primary closes the least recently used idle worktree before
  opening another, even before `idleSeconds` elapses. It logs which solution closed and why. A worktree
  counts from the start of its open until its close succeeds. Opening, indexing, a call still taking its
  lease and a call that may still be running all protect a worktree from this close. When all are in use,
  the primary rejects the request and lists the solution paths. Retry in a minute or use `close_worktree`
  on one you own. A request for an already open worktree needs no extra capacity.
- Before asking Rider to open a solution, the primary checks whether it can register a backend's HTTP
  prefix on any of the nine ports. If another program has taken the remaining ports, the request fails
  immediately with the port range. The check releases the prefix, so another process can still take it
  before Rider does. For a failed bind, look in the run's `log/idea.log` for `Failed to bind any port`.
  Rider's Projected Logger recorded the last attempt there on 2026-12-20 and suppressed a repeat.
  The backend log showed only the earlier attempts.
- A newly opened solution must report finished indexing and source generator synchronization or confirmed
  non-applicability. The primary checks that the staged tools are serving. Rider gets 4 minutes to open a solution,
  counted once no other worktree's open or close is in the way, and then 15 minutes to load, index and generate it;
  past either, the warm-up fails and its project is closed. Until 2026-11-24 the 4 minutes covered all of it, and a
  build in a Compze worktree, which made Rider reload all 117 of its projects mid-warm-up, had it fail twice and
  start over cold each time. Its health response also lists the
  worktrees currently opening.
- If the private Rider opened a solution but its backend never answered, the primary asks the JVM for
  the backend PID of the original open instance. It checks the PID and start time against the live
  processes in that JVM's Windows job and refuses a process serving another solution. Only the original
  ETag can close the instance. Guessing from idle ports could mistake a busy sibling for the failed open.
  A close that cannot be confirmed stays pending. Maintenance retries after 15 seconds, doubling the
  interval up to five minutes, and logs a repeated failure once. An explicit `close_worktree` retries
  immediately. On 2026-12-20 one failed open kept a 1.8 GB backend running and logged 141 retries.
- **The private Rider restores no NuGet packages** (since 2026-12-08): its profile's own `NuGet.Config`, in the
  `APPDATA` it runs with, turns `packageRestore`'s `automatic` off, which Rider asks both as it opens a solution
  (`RiderNuGetStartupRestore`) and when a project's restore inputs change (`NuGetListener.RunRestore`). Its restores
  rewrote each project's `project.assets.json`, `*.nuget.g.props` and `*.nuget.g.targets` as it opened a solution, and
  again seconds after a build's own restore changed them, while that build read them: on 2026-12-08 a gate's build in a
  ClaudeTooling worktree failed with "xUnit.net v3 test projects must build an app host", having read a project's
  `nuget.g.targets`, which imports xunit's targets, and not its `nuget.g.props`, which imports the props that set
  `UseAppHost`. So the checkout's builds write those files, and Rider takes them in as it watches them. Before the
  private Rider opens a solution of which some project has no `obj\project.assets.json`, the primary restores it once,
  with `dotnet restore` (`Hosting/FirstRestore.cs`), and the warm-up says it waits for that; a failed restore fails the
  open, with dotnet's last lines. `verify_on_demand.py` checks both.
- `close_worktree` closes an agent project and waits for its workers: it answers `Closed` once the project's backend
  and the processes that backend started have exited, so the folder is free. By `answerWithinSeconds` it answers
  `Still closing` instead, and the close goes on; a second call answers once it is done. Unused agent projects close after 30 minutes (`idleSeconds`), and the private Rider with the last of them: an agent calling every 10 to 20 minutes otherwise met a cold start nearly every time.
  Cloyt's `worktree remove` calls it and tells its answers apart by how they begin, `Closed:`, `Still closing`
  and `Nothing to close`, so a rewording breaks the removal until the answer carries its state as structured content.
  A close of a worktree still opening cancels the open, waits until it has ended, and answers `Closed:` when its cleanup
  closed the project it had opened (`PendingWorktree.CancelledForAClose`). Until 2026-12-10 it then looked for a
  project open, and answered `Nothing to close` when the cleanup had closed it first.
  A solution open in a desktop Rider it never closes: it answers an error, `This solution belongs to an ordinary
  Rider.`, after closing the private Rider's copy of that worktree if it had one. Another solution of a trusted worktree
  in which a desktop Rider has a solution open gets `An ordinary Rider owns this worktree: <root>`.
- Each row of `/health`'s `solutions` says which Rider has the solution open, in `openIn`: `desktopRider` or
  `privateRider` (since 2026-11-29). The hub's review of a worktree for removal reads it, and tells Magnus to close in
  his Rider what is open there, rather than say the removal has Royder close it.
- When an agent project's solution file changes, such as by a project added to it, the primary closes the project
  once it is idle, or at the next call, and that call reopens it with the whole solution. The private Rider's own
  reload took in only the projects the edit touched and dropped the rest (2026-11-24).
  Ordinary Rider stays running.
- When the private Rider's caches of a solution are corrupted, as its health says (`cachesCorrupted`), the primary
  closes the project as soon as no call uses it, and the next call opens it again with new caches: closing deletes the
  corrupted ones. It checks every 15 seconds. Meanwhile every answer from the solution carries a WARNING, and
  `inspect_code` runs the file daemon rather than take solution-wide analysis's results. On 2026-11-28 two ClaudeTooling
  worktrees' caches failed within three minutes of opening, when another process held a table file their database had
  just written. Which process held it is unknown.
  To close and remove a worktree under the same lifecycle operation, run
  `Royder.Primary remove-worktree <settings.json> <absolute-worktree-root>`. The command uses a Windows named pipe restricted to the current user. Git uses its ordinary clean-worktree
  checks. This command refuses a main checkout, an untrusted repository, a changed registration and a worktree
  open in ordinary Rider.
- External Git removal is observed from the registered worktree identity. The manager discards the old private
  project's settings when closing it after removal or replacement. A persistent journal associates the private
  projects with the original Git registrations across primary restarts. Shutdown never recursively deletes a
  checkout or sweeps a recreated directory.

[Shared-JVM measurements](rider-remote-dev-server.md#round-9--two-worktrees-in-one-rider-jvm-22-november-2026)

## Verification

**The checks that need no Rider** run before every package, in about 30 seconds: `tools/Test-RoyderPrimaryWithoutRider.ps1`,
which `New-RoyderPrimaryPackage.ps1` runs first, and which runs alone too. Until 2026-12-03 nothing ran them:
`verify_cold_discovery.py` failed on every run from 2026-11-22 to 2026-11-29, and nobody noticed.

- `tests/Royder.Primary.Specifications`: the primary wired as it serves (`PrimaryServices.AddPrimary`), with stand-ins
  for the desktop Riders and the private Rider, and real Git repositories, in seconds. How `/health` merges the Riders'
  rows, how `tools/list` merges the Riders' tools and the pinned catalog's, what a call is told while the private Rider
  warms up its worktree, which checkouts it opens and which it refuses, the worktrees' lifecycle (opening once,
  `warm_worktree`, `close_worktree`, yielding to a desktop Rider, closing when idle, reopening a worktree Git replaced),
  late rename batches, failed cleanup and retries, and the settings and pinned catalogs the primary refuses.
  The assembly creates the Git repositories once. A specification that changes them sets
  `ChangesTheRepositories` to take a private copy. Git's
  `worktree add --relative-paths` keeps the linked worktree registered with the main checkout in that copy.
- `tests/headless/verify_cold_discovery.py`: with no Rider, discovery is answered at once, a desktop Rider's port
  opening and closing is noticed at the next request, a call is sent again while that port changes hands, and a stop
  waits for the call in flight.
- `tests/headless/verify_answer_deadline.py`: a tool call is answered by the deadline while a slow Rider goes on, and a
  call Rider answers in time passes its answer on.
- `tests/headless/verify_record_replacement.ps1`: the private Rider's launcher replaces its records while readers have
  them open.
- `tests/headless/verify_profile_lock.ps1`: the launcher takes the private Rider's profile for locked only while the JVM
  that locked it may still run. On 2026-12-11, after the machine's restart, another process had the id of the JVM the
  restart killed, and the launcher refused every private Rider start.

The two Python checks run the primary built from the working tree against stand-ins for desktop Rider, with the
installed settings' pinned catalog (`-Settings` names others).

**The checks that need a Rider** take minutes and are run by hand: before installing a package built on a new Rider,
and after a change to how the primary opens, routes or closes solutions. With a built package, the following test
creates a disposable repository and exercises the public HTTP endpoint.
It checks two racing first calls, generated source references in each worktree, independent removal and replacement,
and release of the final idle host. Include `--main-checkout` to exercise a real rename in the main checkout, check
its existing project settings byte-for-byte and timestamp-for-timestamp, and verify that a removal request leaves
it open. Run with `--check-timeout` to verify a timed-out cold edit never executes, and that an edit the private Rider
is still applying past its timeout ends with the private Rider, lands nowhere, and is told of in the next answer: its
primary runs with `DOTNET_ANALYSIS_AND_REFACTORING_MCP_FAULTS_FOR_SPECIFICATIONS=allowed`, which the private Rider
inherits, so that the call can hold Rider's main thread and shorten its timeout by its `_meta`. `--check-solution-edit` verifies that a project added to an open solution's file
joins the others. `--check-global-settings` verifies, with an everyday APPDATA of its own, that the private Rider
applies the everyday global settings over the file they inject. `--check-close-during-call` verifies that a call in
flight in one worktree gets its real answer while another worktree's project closes: a rename that holds its backend's
main thread while `close_worktree` closes the worktree opened first, whose backend relayed every call before 2026-12-07.

Run `--check-dialog` separately to show a modal prompt like "Cannot Save Files" in the private Rider, check its
message in `idea.log`, verify Cancel and open and close worktrees in that same JVM. It then withholds all rescan
answers for a rename and checks that the primary ends the JVM, leaves the file alone and reopens the worktree.

Run `--check-failed-open` separately to keep one solution serving while a second tries to reopen with no MCP port
available. It first checks the immediate rejection. Then it takes the last free port between the primary's
check and the JVM opening the solution. Once the JVM has opened it, `close_worktree` cancels the wait for its backend just as the four-minute
deadline does. The check verifies the close receipt, the backend's exit, the sibling answering from the same
process and a successful reopen in the same JVM.

~~~powershell
python -B tests/headless/verify_on_demand.py --primary C:/Royder/packages/current-build/Royder.Primary.dll --assets C:/Royder/packages/current-build/RiderHost --check-replacement --check-idle
~~~

**After a change to the update, `tests/headless/verify_update.ps1`** installs a scratch primary from a package beside
the everyday one, with a sign-in task of its own, `RoyderPrimaryScratch`, and ports of its own, updates it to each
further package given, and checks which primary serves, its settings and task, the packages and profiles kept. With
`-OpenAProject` the private Rider has a project open at each update, which the update closes; `-OldLayout` starts from an
installation as it was before 2026-12-08 and checks the move into Royder's folder. A package given twice is a rollback.

~~~powershell
pwsh tests/headless/verify_update.ps1 -Packages <old package>, <new package>, <new package>, <old package> -OldLayout -OpenAProject
~~~

The ordinary Rider regression suite is `dotnet test tests/DotNetAnalysisAndRefactoringMcp.Specifications`.
With an ordinary Rider running, `tests/headless/verify_ordinary_routing.py` compares the two endpoints'
solution lists and JSON declarations for a specified solution and symbol. `tests/headless/verify_source_generator_readiness.py`
checks, with the installed Rider, that `/health` reports source generators' readiness on a cold open, and
`tests/headless/watch_public_port.py` calls the installed primary throughout an install and says whether any call failed.
