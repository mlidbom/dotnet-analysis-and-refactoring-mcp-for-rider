#requires -Version 7.4
<#
.SYNOPSIS
   Moves what Royder kept in %LOCALAPPDATA%\DotNetAnalysisAndRefactoringMcp until 2026-12-08 into Royder's folder,
   %LOCALAPPDATA%\Royder, deletes its caches, and leaves a junction to Royder's folder in its place. Does what is left
   of it, and nothing once it is done.
.DESCRIPTION
   Update-InstalledRoyderPrimary.ps1 runs it once it has installed a package in Royder's folder and the previous primary
   has stopped, with its private Rider: nothing then runs from the old folder.

   Moved into Royder's folder: the everyday tools builds, the records of the calls, the primary's logs, and the previous
   package, which a rollback uses. Deleted: the private Riders' profiles, 2 GB and more of caches each, which the
   primary now keeps in its temporary folder, the other packages, and the settings and their backups: the update wrote
   the installation's settings in Royder's folder.

   The junction serves what still reads the old paths: the desktop Riders started before their host moved to Royder's
   folder, which read the primary's settings and the tools builds there, and the .NET Terminal Symbol Linker's sandbox,
   which copies the tools builds from there.
   todo: (Magnus, 2026-12-08) delete the junction once the symbol linker reads Royder's folder and every everyday Rider
   runs a host from 2026-12-08 or later (dev_docs/backlog.md, under the rename to Royder).

   The sandbox Riders' old folders too, while nobody holds the sandbox turn, which this then holds: their history, the
   specification runs' log and the records of the calls, goes into Royder's folder's sandbox, and the rest is deleted.
   The sandbox Riders build it anew in the temporary folder of whoever starts them. A checkout from before the move
   creates the old folders again when it runs the sandbox, and the next update moves them again.
#>
[CmdletBinding()]
param(# The package the primary ran from before this update, in the old folder, which a rollback uses.
      [Parameter(Mandatory)][string]$PreviousPackage)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RoyderFolders.ps1"

# Records of calls are read from calls.1.jsonl, then calls.jsonl. Those from $From are older than any in $To, so they
# go before them, in $To's calls.jsonl, which is held as the tools' writers hold it to append a line: one waits for it
# up to a second, and then appends after them.
function Move-CallRecords([string]$From, [string]$To) {
   if (!(Test-Path -LiteralPath $From)) { return }
   [IO.Directory]::CreateDirectory($To) | Out-Null
   $current = Join-Path $To 'calls.jsonl'
   $file = $null
   for ($attempt = 1; !$file; $attempt++) {
      try { $file = [IO.FileStream]::new($current, 'OpenOrCreate', 'ReadWrite', [IO.FileShare]'Read,Delete') }
      catch [IO.IOException] { if ($attempt -ge 200) { throw }; Start-Sleep -Milliseconds 5 }
   }
   try {
      $newer = Join-Path $To 'calls.1.jsonl'
      $records = [IO.MemoryStream]::new()
      foreach ($older in (Join-Path $From 'calls.1.jsonl'), (Join-Path $From 'calls.jsonl'), $newer) {
         if (Test-Path -LiteralPath $older) { $bytes = [IO.File]::ReadAllBytes($older); $records.Write($bytes, 0, $bytes.Length) }
      }
      $file.CopyTo($records)
      $file.SetLength(0)
      $records.Position = 0
      $records.CopyTo($file)
      $file.Flush()
      if (Test-Path -LiteralPath $newer) { Remove-Item -LiteralPath $newer -Force }
   } finally { $file.Dispose() }
   Remove-Item -LiteralPath $From -Recurse -Force
}

# Each file and folder in $From that $To lacks, moved there; those of the same name in both are left out.
function Move-Missing([string]$From, [string]$To) {
   if (!(Test-Path -LiteralPath $From)) { return }
   [IO.Directory]::CreateDirectory($To) | Out-Null
   foreach ($item in Get-ChildItem -LiteralPath $From -Force) {
      $target = Join-Path $To $item.Name
      if (Test-Path -LiteralPath $target) { continue }
      if ($item.PSIsContainer) { [IO.Directory]::Move($item.FullName, $target) } else { [IO.File]::Move($item.FullName, $target) }
   }
}

# Renames the old folder aside, unless it is the junction already, and puts the junction in its place. Retries for a
# minute: the previous primary's console host and runner, whose working folder is in it, end a moment after it, and an
# everyday Rider appending a record of a call holds that file for a moment. An everyday Rider that appends one between
# the rename and the junction creates the folder again, which is moved aside in turn.
function Move-TheOldFolderAside {
   $asides = @()
   $until = [datetime]::UtcNow.AddMinutes(1)
   while (Test-RoyderStillInItsOldFolder) {
      $aside = "$RoyderFolderBefore20261208.moving-$([datetime]::Now.ToString('yyyyMMdd-HHmmss-fff'))"
      try { [IO.Directory]::Move($RoyderFolderBefore20261208, $aside); $asides += $aside }
      catch [IO.IOException], [UnauthorizedAccessException] {
         if ([datetime]::UtcNow -gt $until) {
            Write-Warning "Royder's old folder, $RoyderFolderBefore20261208, is in use, and stays where it is: $($_.Exception.Message) The next update moves it."
            return $asides
         }
         Start-Sleep -Milliseconds 500
         continue
      }
      try { New-Item -ItemType Junction -Path $RoyderFolderBefore20261208 -Target $RoyderFolder | Out-Null }
      catch { if (!(Test-Path -LiteralPath $RoyderFolderBefore20261208)) { throw } }
   }
   $asides
}

function Move-TheEverydayData {
   [IO.Directory]::CreateDirectory($RoyderFolder) | Out-Null
   $previousName = Split-Path -Leaf $PreviousPackage
   $movedAside = @(Move-TheOldFolderAside)
   # And those a run that stopped part way left.
   $asides = @(Get-Item -Path "$RoyderFolderBefore20261208.moving-*" -Force -ErrorAction SilentlyContinue | ForEach-Object FullName) + $movedAside |
      Sort-Object -Unique
   foreach ($aside in $asides) {
      Move-Missing (Join-Path $aside tools) (Join-Path $RoyderFolder tools)
      Move-CallRecords (Join-Path $aside calls) (Join-Path $RoyderFolder calls)
      Move-Missing (Join-Path $aside primary/logs) (Join-Path $RoyderFolder primary/logs)
      $package = Join-Path $aside "primary/$previousName"
      $kept = Join-Path $RoyderFolder "primary/$previousName"
      if ((Test-Path -LiteralPath $package) -and !(Test-Path -LiteralPath $kept)) { [IO.Directory]::Move($package, $kept) }
      Remove-Caches $aside
   }
}

# Deletes $Folder, what Royder builds again or no longer uses, unless a process holds a file in it: then it says so, and
# the next update deletes the rest.
function Remove-Caches([string]$Folder) {
   try { Remove-Item -LiteralPath $Folder -Recurse -Force }
   catch { Write-Warning "Part of $Folder is in use, and stays until the next update: $($_.Exception.Message)" }
}

# The sandbox turn, as the development tools' SandboxTurn takes it: SandboxRiders\turn.lock held open for writing, and
# shared only for reading, with a line saying who holds it. Null while another process holds it.
function Get-SandboxTurn {
   $file = Join-Path $env:LOCALAPPDATA 'SandboxRiders/turn.lock'
   [IO.Directory]::CreateDirectory((Split-Path -Parent $file)) | Out-Null
   try { $turn = [IO.FileStream]::new($file, 'OpenOrCreate', 'ReadWrite', [IO.FileShare]::Read) }
   catch [IO.IOException] { return $null }
   $line = [Text.Encoding]::UTF8.GetBytes("moving the sandbox Riders' old folders to Royder's, process $PID, since $([datetime]::Now.ToString('yyyy-MM-dd HH:mm:ss'))")
   $turn.SetLength(0)
   $turn.Write($line, 0, $line.Length)
   $turn.Flush()
   $turn
}

# Whether the sandbox Rider of the folder still runs, as the development tools' SandboxRider records it: a crashed run
# can leave it so. Its process ID and start time, in ticks.
function Test-SandboxRiderRuns([string]$Folder) {
   $record = Join-Path $Folder 'running-process.txt'
   if (!(Test-Path -LiteralPath $record)) { return $false }
   $processId, $started = (Get-Content -Raw -LiteralPath $record).Trim().Split(';')
   $process = Get-Process -Id $processId -ErrorAction SilentlyContinue
   [bool]($process -and $process.StartTime.Ticks -eq [long]$started)
}

function Move-TheSandboxesData {
   $folders = @('DotNetAnalysisAndRefactoringMcpSandbox', 'DotNetAnalysisAndRefactoringMcpSandboxPeer' |
      ForEach-Object { Join-Path $env:LOCALAPPDATA $_ } | Where-Object { Test-Path -LiteralPath $_ })
   if (!$folders) { return }
   $turn = Get-SandboxTurn
   if (!$turn) {
      Write-Warning "The sandbox Riders' old folders stay where they are, since another process holds the sandbox turn. The next update moves them."
      return
   }
   try {
      $sandbox = Join-Path $RoyderFolder sandbox
      foreach ($folder in $folders) {
         if (Test-SandboxRiderRuns $folder) {
            Write-Warning "A sandbox Rider still runs from $folder, which stays where it is. Stop it, and the next update moves it."
            continue
         }
         $log = Join-Path $folder 'specification-runs.log'
         if (Test-Path -LiteralPath $log) {
            $kept = Join-Path ([IO.Directory]::CreateDirectory($sandbox).FullName) 'specification-runs.log'
            $newer = if (Test-Path -LiteralPath $kept) { [IO.File]::ReadAllText($kept) } else { '' }
            [IO.File]::WriteAllText($kept, [IO.File]::ReadAllText($log) + $newer)
            Remove-Item -LiteralPath $log
         }
         Move-CallRecords (Join-Path $folder calls) (Join-Path $sandbox calls)
         Remove-Caches $folder
      }
   } finally { $turn.Dispose() }
}

Move-TheEverydayData
Move-TheSandboxesData
