#requires -Version 7.4
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Windows' TCP table, each row with its process, for the checks that a port or a connection is the private Rider's.
function Get-TcpTable {
   if (!('Royder.Primary.Hosting.Launcher.TcpTable' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot TcpTable.cs) }
   [Royder.Primary.Hosting.Launcher.TcpTable]
}

function Write-HostJson($Path, $Value) {
   $pending = "$Path.$([guid]::NewGuid().ToString('N')).tmp"
   if (!('Royder.Primary.Hosting.Launcher.FileReplacement' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot FileReplacement.cs) }
   [Royder.Primary.Hosting.Launcher.FileReplacement]::WriteThroughToTheDisk($pending, [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $Value -Depth 12)))
   try {
      # Readers that share delete keep their snapshot through the replacement; one that doesn't briefly prevents it.
      $until = [datetime]::UtcNow.AddSeconds(2)
      while ($true) {
         try { [Royder.Primary.Hosting.Launcher.FileReplacement]::Replace($pending, $Path); break }
         catch {
            $cause = $_.Exception.GetBaseException()
            if (($cause.HResult -band 0xffff) -notin 5,32,33 -or [datetime]::UtcNow -ge $until) { throw }
            Start-Sleep -Milliseconds 30
         }
      }
   } finally { [IO.File]::Delete($pending) }
}

function Read-HostJson($Path) {
   # Allow the supervisor to replace the file while a caller reads its previous snapshot.
   $stream = [IO.FileStream]::new($Path, 'Open', 'Read', [IO.FileShare]'ReadWrite,Delete')
   try {
      $reader = [IO.StreamReader]::new($stream)
      try { $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable } finally { $reader.Dispose() }
   } finally { $stream.Dispose() }
}

function Get-ProfilePath([string]$Path, [switch]$Managed) {
   $tempRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
   $full = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Path))
   if (!$Managed -and !$full.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
      throw "Choose a profile below $tempRoot."
   }
   if ($Managed) {
      if ($full -eq [IO.Path]::GetPathRoot($full)) { throw 'Choose a dedicated managed profile directory.' }
      foreach ($real in @($env:APPDATA, $env:LOCALAPPDATA)) {
         $jetbrains = [IO.Path]::GetFullPath((Join-Path $real JetBrains))
         if ($full -eq $jetbrains -or $full.StartsWith($jetbrains + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'The managed profile must be outside the JetBrains user directories.' }
      }
   }
   for ($dir = [IO.DirectoryInfo]::new($full); $dir -and $dir.FullName -ne $tempRoot; $dir = $dir.Parent) {
      if ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
         throw "Profile path crosses a link: $($dir.FullName)"
      }
   }
   return $full
}

function Get-ListeningPorts {
   [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
}

function Get-LiveIdentity($Identity) {
   $process = Get-Process -Id $Identity.pid -ErrorAction SilentlyContinue
   if ($process) {
      $started = $process.StartTime
      if ($started -and $started.ToUniversalTime().Ticks -eq $Identity.started) { $process }
   }
}

function Get-ProcessIdentity([Diagnostics.Process]$Process) {
   $started = $Process.StartTime
   if ($started) { @{ pid = $Process.Id; started = $started.ToUniversalTime().Ticks; name = $Process.ProcessName } }
}

# Whether a JVM may still hold the Rider profile whose config/.lock is at $LockPath: the JVM that takes a profile writes
# its process id there. The file outlives a JVM that was killed, as at the machine's restart, and Windows then gives
# that id to other processes: only one started before the file was last written can be the JVM that wrote it. On
# 2026-12-11, after a restart, a Peers.exe with the id of the JVM the restart killed refused every private Rider start.
function Test-ProfileLockedByAJvm([string]$LockPath) {
   if (![IO.File]::Exists($LockPath)) { return $false }
   $lockingPid = 0
   if (![int]::TryParse([IO.File]::ReadAllText($LockPath).Trim(), [ref]$lockingPid)) { return $true }
   $process = Get-Process -Id $lockingPid -ErrorAction SilentlyContinue
   [bool]($process -and $process.StartTime -and $process.StartTime -le [IO.File]::GetLastWriteTime($LockPath))
}

function Get-ExperimentPorts($Plan) {
   @([int]$Plan.remoteDevPort) + @($Plan.royderPort..($Plan.royderPort + 9))
}

# The ports the Rider listens on itself. A packaged Rider's Royder base port is the standalone primary's, which runs it:
# the primary holds it as the cluster's primary, so that each backend serves its own solution at a port of its own.
function Get-PortsOfTheRider($Plan) {
   @(Get-ExperimentPorts $Plan | Where-Object { !$Plan.Contains('managedAssets') -or $_ -ne $Plan.royderPort })
}

# A packaged Rider starts only while the primary that runs it holds its Royder base port. A backend that found the port
# free would take it, and relay the other backends' calls: until 2026-12-07 one did, and closing its worktree cut every
# call it relayed.
function Assert-BasePortHeldBy($Plan, $Owner) {
   $base = "http://127.0.0.1:$($Plan.royderPort)/"
   try {
      $reply = Invoke-RestMethod $base -NoProxy -TimeoutSec 5 -Method Post -ContentType 'application/json' -Body '{"jsonrpc":"2.0","id":1,"method":"internal/status","params":{}}'
   } catch {
      throw "Royder's base port $($Plan.royderPort) doesn't answer: the primary that starts this Rider must hold it first. $($_.Exception.Message)"
   }
   if ($reply.result.role -ne 'primary' -or $reply.result.pid -ne $Owner.pid) {
      throw "Royder's base port $($Plan.royderPort) is held by process $($reply.result.pid), not by the primary that starts this Rider, $($Owner.pid)."
   }
}

function Assert-PortsFree($Plan) {
   $reserved = @(Get-PortsOfTheRider $Plan)
   $taken = @(Get-ListeningPorts | Where-Object { $_ -in $reserved } | Sort-Object -Unique)
   if ($taken.Count) { throw "Requested ports already listening: $($taken -join ', ')" }
}

function Get-RunState([string]$Run) {
   $path = Join-Path $Run state.json
   if ([IO.File]::Exists($path)) { Read-HostJson $path }
}

function Request-HostStop([string]$Run) {
   [IO.File]::WriteAllText((Join-Path $Run stop.request), '')
}

function Get-AdvertisedPort([string]$Run, [switch]$IfStarted) {
   $cache = Join-Path $Run builtin-port.json
   if ([IO.File]::Exists($cache)) { return [int](Read-HostJson $cache) }
   foreach ($log in (Get-ChildItem -LiteralPath (Join-Path $Run log) -File -Filter 'idea*.log' | Sort-Object LastWriteTimeUtc -Descending)) {
      $announcement = Select-String -LiteralPath $log.FullName -Pattern '^\d{4}-\d{2}-\d{2} .* INFO - #o\.j\.i\.BuiltInServerManager - built-in server started, port (\d+)\s*$' | Select-Object -Last 1
      if ($announcement) {
         $port = [int]$announcement.Matches[0].Groups[1].Value
         Write-HostJson $cache $port
         return $port
      }
   }
   if (!$IfStarted) { throw "The private JVM has not announced its IntelliJ built-in HTTP port in $Run/log." }
}
