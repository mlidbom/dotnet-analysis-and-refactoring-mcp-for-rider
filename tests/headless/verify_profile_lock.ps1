#requires -Version 7.4
<#
.SYNOPSIS
   Checks that the private Rider's launcher takes a profile for locked only while the JVM that locked it may still run.
.DESCRIPTION
   The JVM that takes a Rider profile writes its process id into the profile's config/.lock, and the launcher refuses
   to start another JVM on it while that JVM runs. The file outlives a JVM that was killed, as at the machine's restart,
   and Windows then gives its id to other processes. On 2026-12-11, after a restart, a Peers.exe had the id of the JVM
   the restart killed, and the launcher refused every private Rider start. Test-ProfileLockedByAJvm counts only a
   process started before the file was last written.
   Exits 0 when it passes; prints what failed and exits 1 otherwise.
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../src/Royder.Primary/Hosting/Launcher/Common.ps1')

$folder = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) "profile-lock-$([guid]::NewGuid().ToString('N'))")).FullName
$failures = [Collections.Generic.List[string]]::new()
function Write-Lock([string]$Text) { [IO.File]::WriteAllText($lock, $Text) }
function Confirm-Locked([bool]$Expected, [string]$Case) {
   if ((Test-ProfileLockedByAJvm $lock) -ne $Expected) { $failures.Add("$Case is taken for $(if ($Expected) { 'unlocked' } else { 'locked' }).") }
}
try {
   $lock = Join-Path $folder '.lock'
   $running = Get-Process -Id $PID
   Confirm-Locked $false 'A profile with no lock file'

   Write-Lock ([string]$running.Id)
   Confirm-Locked $true 'A lock naming a running process that started before the lock was written'

   [IO.File]::SetLastWriteTime($lock, $running.StartTime.AddSeconds(-5))
   Confirm-Locked $false 'A lock naming a running process that started after the lock was written, as a reused id does,'

   $ended = [Diagnostics.Process]::Start([Diagnostics.ProcessStartInfo]@{ FileName = 'cmd.exe'; Arguments = '/c exit'; UseShellExecute = $false; CreateNoWindow = $true })
   $ended.WaitForExit()
   Write-Lock ([string]$ended.Id)
   Confirm-Locked $false 'A lock naming a process that ended'

   Write-Lock 'not a process id'
   Confirm-Locked $true 'A lock that names no process id'
} finally { Remove-Item -LiteralPath $folder -Recurse -Force }

if ($failures.Count) { $failures | ForEach-Object { Write-Output "FAIL: $_" }; exit 1 }
Write-Output 'PASS: a profile is taken for locked only while the JVM that locked it may still run.'
