#requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory,
      # The installation's settings: in Royder's folder unless given. An installation from before 2026-12-08, in
      # %LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp, moves there with this update (Move-RoyderOutOfItsOldFolder.ps1).
      [string]$SettingsFile,
      # A folder of tools builds for the private Rider to serve the newest of, such as the everyday Riders'. An update
      # keeps the one the settings name.
      [string]$ToolsFolder,
      # Where the primary has projects open, close them as it stops, once the calls in flight are answered, instead of
      # refusing until they have closed by themselves. Their agents' next calls open them again, cold.
      [switch]$CloseOpenProjects,
      # The sign-in task that runs the primary. Another one for a scratch installation, which mustn't touch the everyday one.
      [string]$TaskName = 'RoyderPrimary',
      # How long to go on trying, every 30 seconds, while the primary refuses for projects open or not yet closed, which
      # close after 30 idle minutes. 0, the default, tries once.
      [int]$MinutesToWaitForTheManagedProjectsToClose = 0)

$ErrorActionPreference = 'Stop'
if ($MinutesToWaitForTheManagedProjectsToClose -gt 0) {
   $until = (Get-Date).AddMinutes($MinutesToWaitForTheManagedProjectsToClose)
   $once = @{} + $PSBoundParameters
   $once.Remove('MinutesToWaitForTheManagedProjectsToClose')
   while ($true) {
      try { & $PSCommandPath @once; return }
      catch {
         # A primary before 2026-11-24's answered its /health with a 500 when the private Rider's reset the connection.
         if ($_.Exception.Message -notmatch 'managed projects open|has not drained|HttpClient.Timeout|500 \(Internal Server Error\)' -or (Get-Date) -gt $until) { throw }
         Start-Sleep -Seconds 30
      }
   }
}
. "$PSScriptRoot/RoyderFolders.ps1"
$package = (Get-Item -LiteralPath $PackageDirectory).FullName
if (!$SettingsFile) {
   $SettingsFile = Join-Path $RoyderFolder 'primary\settings.json'
   $installed = Get-InstalledPrimarySettings
   # The update installs into Royder's folder from settings there, which name the old folder's package until it is done.
   if ($installed -ne $SettingsFile) { [IO.File]::Copy($installed, (Join-Path ([IO.Directory]::CreateDirectory((Split-Path -Parent $SettingsFile)).FullName) settings.json)) }
}
$settingsPath = (Get-Item -LiteralPath $SettingsFile).FullName
$installation = Split-Path -Parent $settingsPath
$original = [IO.File]::ReadAllText($settingsPath)
$current = $original | ConvertFrom-Json
$publicUrl = "http://127.0.0.1:$($current.port)/health"
$taskName = $TaskName

# The private Rider's profile of the primary the settings name. Settings from before 2026-12-08 name it; since then the
# primary takes it in its temporary folder, unless they do.
function Get-PrivateRiderProfileOf($Settings) {
   if ($Settings.rider.PSObject.Properties['profileDirectory']) { return $Settings.rider.profileDirectory }
   Get-PrivateRiderProfile (Split-Path -Leaf (Split-Path -Parent $Settings.catalogFile))
}

function Get-Listener {
   # .NET's table of listeners has the port also once the process that bound it has ended, after a hand-over, which
   # Get-NetTCPConnection leaves out: on 2026-12-03 an update refused, finding no listener while the primary served.
   $listening = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() |
      Where-Object { $_.Port -eq $current.port -and $_.Address.Equals([Net.IPAddress]::Loopback) }
   if (!$listening) { return }
   # The TCP table names the process that bound the port first, also once that primary has handed the port over and
   # ended. A primary that hands its port over names its own process in its health; one before 2026-11-28 doesn't.
   $serving = (Invoke-RestMethod $publicUrl -NoProxy -TimeoutSec 15).primary
   Get-Process -Id ($serving ? $serving.processId :
      (Get-NetTCPConnection -LocalAddress 127.0.0.1 -LocalPort $current.port -State Listen).OwningProcess)
}

function Stop-Primary([string]$Executable) {
   # Its repeating trigger would start the stopped build again. Registering the task anew enables it.
   Disable-ScheduledTask -TaskName $taskName -TaskPath '\' | Out-Null
   $listener = Get-Listener
   if ($listener) {
      if ($listener.Path -ne $Executable) { throw "The public port belongs to $($listener.Path)." }
      $null = $listener.Handle
      & $newExecutable stop $settingsPath
      if ($LASTEXITCODE) { throw 'The running primary did not accept graceful shutdown. Its settings have been preserved.' }
      if (!$listener.WaitForExit(190000)) { throw 'The primary is still draining. Its settings have been preserved.' }
   }
   $until = [datetime]::UtcNow.AddSeconds(8)
   do {
      if ((Get-ScheduledTask -TaskName $taskName -TaskPath '\').State -ne 'Running') { return }
      Start-Sleep -Milliseconds 150
   } while ([datetime]::UtcNow -lt $until)
   if (Get-Listener) { throw 'The scheduled task still owns a public listener.' }
   Stop-ScheduledTask -TaskName $taskName
}

function Set-Configuration([string]$Json) {
   $temporary = $settingsPath + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
   try {
      [IO.File]::WriteAllText($temporary, $Json)
      [IO.File]::Move($temporary, $settingsPath, $true)
   } finally { [IO.File]::Delete($temporary) }
}

function Start-Primary([string]$Executable) {
   Register-Primary $Executable
   Start-ScheduledTask -TaskName $taskName
   Wait-ForPrimary $Executable
}

# The running primary hands the public port to the new one, which a start of the task runs beside it, and stops once its
# clients have let go of it, closing its projects and stopping its private Rider. The port refuses no connection.
function Switch-Primary([string]$Executable) {
   Register-Primary $Executable -HandOver
   try {
      Start-ScheduledTask -TaskName $taskName
      Wait-ForPrimary $Executable -Replacing
   } finally { Register-Primary $Executable }
}

function Register-Primary([string]$Executable, [switch]$HandOver) {
   & "$PSScriptRoot/Register-RoyderPrimaryAtLogon.ps1" -PrimaryExecutable $Executable -SettingsFile $settingsPath -TaskName $taskName -HandOver:$HandOver | Out-Null
}

function Wait-ForPrimary([string]$Executable, [switch]$Replacing) {
   $until = [datetime]::UtcNow.AddSeconds(35)
   do {
      $listener = Get-Listener
      if ($listener.Path -eq $Executable) { return }
      if ($listener -and !$Replacing) { throw "Unexpected public listener: $($listener.Path)" }
      Start-Sleep -Milliseconds 200
   } while ([datetime]::UtcNow -lt $until)
   throw "The scheduled primary did not start. Check $installation/logs."
}

$newExecutable = (Get-Item -LiteralPath (Join-Path $package 'Royder.Primary.exe')).FullName
$newCatalog = (Get-Item -LiteralPath (Join-Path $package 'catalog.json')).FullName
$assets = Join-Path $package RiderHost
$manifest = Get-Content -Raw -LiteralPath (Join-Path $assets package.json) | ConvertFrom-Json
$catalog = Get-Content -Raw -LiteralPath $newCatalog | ConvertFrom-Json
if ($catalog.build -cne $manifest.build -or $catalog.host -cne $manifest.hostHash) { throw 'The catalog and the staged Rider assets differ.' }

$task = Get-ScheduledTask -TaskName $taskName -TaskPath '\'
if ($task.State -notin 'Running','Ready') { throw 'Expected an enabled everyday primary task.' }
$oldExecutable = (Get-Item -LiteralPath (Join-Path (Split-Path -Parent $current.catalogFile) 'Royder.Primary.exe')).FullName
$oldListener = Get-Listener
if (($oldListener -and $oldListener.Path -ne $oldExecutable) -or (!$oldListener -and $task.State -eq 'Running')) {
   throw 'The public listener differs from the installed primary.'
}
if ($oldExecutable -eq $newExecutable) { throw 'Stage the updated primary in a new package directory.' }

# The private Rider runs nothing once its run has stopped or failed and no process of its job is left. Its journal's
# projects are then open nowhere. On 2026-11-24 a Rider update closed it, the old package could no longer start one, and
# every agent's call left an entry behind: the journal never emptied, and the run stayed 'Failed'.
# The primary and the private Rider's supervisor replace these records while this script reads them. A reader that
# doesn't share delete, as Get-Content's, keeps them from replacing it: a supervisor that couldn't publish its state
# failed a private Rider's start on 2026-11-27.
function Read-RiderRecord([string]$Path) {
   $stream = [IO.FileStream]::new($Path, 'Open', 'Read', [IO.FileShare]'ReadWrite,Delete')
   try { [IO.StreamReader]::new($stream).ReadToEnd() | ConvertFrom-Json } finally { $stream.Dispose() }
}
$currentProfile = Get-PrivateRiderProfileOf $current
$runFile = Join-Path $currentProfile 'current.json'
# A run's state says it runs until its supervisor records it stopped. A restart of the machine ends the supervisor
# first: on 2026-12-07 an update that followed one found the run 'Running', its processes long gone, and failed.
# So a run runs only while a process it records is alive: the same process ID, started at the same time.
function Test-PrivateRiderRuns {
   if (!(Test-Path -LiteralPath $runFile)) { return $false }
   $run = Read-RiderRecord $runFile
   $state = Read-RiderRecord (Join-Path $run 'state.json')
   $recorded = @($state.supervisor, $state.hostProcess) + @($state.jobRemaining) + @($state.survivors) | Where-Object { $_ }
   $alive = @($recorded | Where-Object { Test-ProcessAlive $_ })
   ($state.phase -notin 'Stopped','Failed' -or $state.jobRemaining.Count -or $state.survivors.Count) -and $alive.Count
}
function Test-ProcessAlive($Identity) {
   $process = Get-Process -Id $Identity.pid -ErrorAction SilentlyContinue
   $process -and $process.StartTime -and $process.StartTime.ToUniversalTime().Ticks -eq $Identity.started
}

function Wait-ForPrivateRiderToDrain {
   $until = [datetime]::UtcNow.AddSeconds(120)
   while ((Test-PrivateRiderRuns) -and [datetime]::UtcNow -lt $until) { Start-Sleep -Seconds 2 }
}

$health = if ($oldListener) { Invoke-RestMethod $publicUrl -NoProxy -TimeoutSec 15 }
# A primary that hands its port over to the next one names its own process in its health. One before 2026-11-28 is
# stopped first, and the port refuses connections until the next one has started.
$handsOver = [bool]$health.primary
if ($CloseOpenProjects -and $oldListener -and !$handsOver) {
   # A graceful stop returns once the calls in flight are answered; the private Rider then closes its projects.
   try {
      Stop-Primary $oldExecutable
      Wait-ForPrivateRiderToDrain
   } finally { Enable-ScheduledTask -TaskName $taskName -TaskPath '\' | Out-Null }
   $oldListener = $null
   $health = $null
}
$riderRuns = Test-PrivateRiderRuns
$journal = Join-Path $currentProfile 'worktrees.json'
$projectsOpen = ($health -and @($health.openingWorktrees).Count) -or
                ($riderRuns -and (Test-Path -LiteralPath $journal) -and @(Read-RiderRecord $journal).Count)
# One that hands its port over closes its projects as it stops after the hand-over.
if ($projectsOpen -and !($handsOver -and $CloseOpenProjects)) {
   throw 'The primary has managed projects open or opening. Switch after they close, or close them with -CloseOpenProjects.'
}
if ($riderRuns -and !$handsOver) { throw 'The private Rider job has not drained.' }

$updated = $original | ConvertFrom-Json
$updated.catalogFile = $newCatalog
$updated.rider.assetsDirectory = $assets
$updated.rider.toolsBuild = $manifest.build
if ($ToolsFolder) { $updated.rider | Add-Member -Force -NotePropertyName toolsFolder -NotePropertyValue (Get-Item -LiteralPath $ToolsFolder).FullName }
elseif ($current.rider.toolsFolder -and [IO.Path]::GetFullPath($current.rider.toolsFolder).TrimEnd('\') -eq (Join-Path $RoyderFolderBefore20261208 tools)) {
   # The everyday Riders' tools builds, which the old folder held until 2026-12-08.
   $updated.rider.toolsFolder = Join-Path $RoyderFolder tools
}
$label = Split-Path -Leaf $package
# The primary takes its private Rider's profile in its own temporary folder. One from before 2026-12-08 needs the
# settings to name it: the same folder.
$updated.rider.PSObject.Properties.Remove('profileDirectory')
if (!$manifest.profileInTheTemporaryFolder) { $updated.rider | Add-Member -NotePropertyName profileDirectory -NotePropertyValue (Get-PrivateRiderProfile $label) }
$backup = Join-Path $installation ("settings.before-" + $label + "-" + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + ".json")
[IO.File]::Copy($settingsPath, $backup)
$previous = $oldListener
if ($previous) { $null = $previous.Handle } # Its exit stays observable once it has ended.
try {
   if ($handsOver) {
      Set-Configuration ($updated | ConvertTo-Json -Depth 8)
      Switch-Primary $newExecutable
   } else {
      # A successful stop returns only after the primary has drained.
      Stop-Primary $oldExecutable
      Set-Configuration ($updated | ConvertTo-Json -Depth 8)
      Start-Primary $newExecutable
   }
} catch {
   $failure = $_.Exception.Message
   $remaining = Get-Listener
   if ($remaining -and $remaining.Path -eq $oldExecutable) {
      # A new primary that hasn't taken the port over by now never will.
      Get-Process -Name Royder.Primary -ErrorAction SilentlyContinue | Where-Object Path -eq $newExecutable | Stop-Process -Force
      Set-Configuration $original
      Register-Primary $oldExecutable
      throw "Update stopped before cutover: $failure. The previous executable still holds the public port. Previous settings: $backup"
   }
   try {
      Stop-Primary $newExecutable
      # One that handed the port over goes on stopping, and holds its profile until it has.
      if ($previous -and !$previous.WaitForExit(190000)) { throw "The previous primary, PID $($previous.Id), is still stopping." }
      Set-Configuration $original
      Start-Primary $oldExecutable
   } catch { throw "Update failed: $failure. Rollback also failed: $($_.Exception.Message). The $taskName task stays disabled until it is registered again. Previous settings: $backup" }
   throw "Restored the previous primary after the update failed: $failure"
}
Write-Output "Active primary: $newExecutable on $($current.port). Previous settings: $backup."
if ($handsOver) {
   # The new primary opens no project until the previous one has stopped, and with it its private Rider.
   if (!$previous.WaitForExit(190000)) { throw "Installed, but the previous primary, PID $($previous.Id), is still stopping: the new one opens no project until it has." }
   Wait-ForPrivateRiderToDrain
   if (Test-PrivateRiderRuns) { throw "Installed, but the previous primary's private Rider is still running: see $runFile." }
}

# The previous primary and its private Rider have stopped: nothing runs from Royder's old folder any more.
$previousPackage = Split-Path -Parent $current.catalogFile
if (Test-RoyderStillInItsOldFolder) { & "$PSScriptRoot/Move-RoyderOutOfItsOldFolder.ps1" -PreviousPackage $previousPackage }

# The new package runs, and the previous one is what a rollback uses: the others are deleted, with their private Riders'
# profiles, about 2 GB of packages, caches and indexes each, and the settings' backups but the newest, which names the
# previous package.
$kept = $label, (Split-Path -Leaf $previousPackage)
foreach ($other in Get-ChildItem -LiteralPath $installation -Directory | Where-Object { $_.Name -notin $kept -and (Test-Path -LiteralPath (Join-Path $_.FullName Royder.Primary.exe)) }) {
   foreach ($folder in $other.FullName, (Get-PrivateRiderProfile $other.Name)) {
      if (!(Test-Path -LiteralPath $folder)) { continue }
      try { Remove-Item -LiteralPath $folder -Recurse -Force }
      catch { Write-Warning "$folder, of an old package, was not deleted: $($_.Exception.Message)" }
   }
}
Get-ChildItem -LiteralPath $installation -File -Filter 'settings.before-*.json' | Sort-Object LastWriteTimeUtc | Select-Object -SkipLast 1 | Remove-Item -Force
