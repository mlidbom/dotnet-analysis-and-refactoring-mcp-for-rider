#requires -Version 7.4
<#
.SYNOPSIS
   Runs the standalone primary's checks that need no Rider and take seconds, and throws when one fails.
.DESCRIPTION
   New-RoyderPrimaryPackage.ps1 runs them before it packages, and packages nothing when one fails. Until 2026-12-03 they
   ran only when someone thought to: tests/headless/verify_cold_discovery.py failed on every run from 2026-11-22 to
   2026-11-29, and nobody noticed.

   - tests/Royder.Primary.Specifications: the primary wired as it serves, with stand-ins for the Riders: such as how
     /health merges the Riders' rows, which checkouts it opens, and its worktrees' lifecycle.
   - tests/headless/verify_cold_discovery.py: with no Rider, the primary answers discovery at once, notices a desktop
     Rider's port opening and closing, sends a call again while the port changes hands, and stops gracefully.
   - tests/headless/verify_answer_deadline.py: a tool call is answered by the deadline while a slow Rider goes on.
   - tests/headless/verify_record_replacement.ps1: the private Rider's launcher replaces its records while readers have
     them open.
   - tests/headless/verify_profile_lock.ps1: the launcher takes the private Rider's profile for locked only while the
     JVM that locked it may still run, not when another process has its id.

   The two Python checks run the primary built from the working tree, with stand-ins for desktop Rider, serving the
   pinned catalog that -Settings names. The checks that need a Rider, such as verify_on_demand.py, take minutes and stay
   out: see dev_docs/headless-royder/standalone-primary.md. Each check's output goes to a log in a folder of the run's
   own under $env:TEMP, which a failure names.
#>
[CmdletBinding()]
param(# Settings naming a pinned catalog and its tools build, which the Python checks serve cold: the installed primary's
      # unless given.
      [string]$Settings)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RoyderFolders.ps1"
if (!$Settings) { $Settings = Get-InstalledPrimarySettings }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$Settings = (Resolve-Path -LiteralPath $Settings).Path
$logs = [IO.Directory]::CreateDirectory((Join-Path $env:TEMP "royder-primary-checks-$(Get-Date -Format yyyyMMdd-HHmmss-fff)")).FullName
$specifications = Join-Path $root 'tests/Royder.Primary.Specifications'
$primary = Join-Path $root 'src/Royder.Primary/bin/Release/net11.0/Royder.Primary.dll'
$headless = Join-Path $root 'tests/headless'

function Invoke-Check([string]$Name, [scriptblock]$Check) {
   $log = Join-Path $logs "$Name.log"
   $timer = [Diagnostics.Stopwatch]::StartNew()
   & $Check *> $log
   if ($LASTEXITCODE) {
      Get-Content -LiteralPath $log -Tail 40 | Write-Host
      throw "The standalone primary's check '$Name' failed with exit code $($LASTEXITCODE): see $log"
   }
   Write-Host ([string]::Format([cultureinfo]::InvariantCulture, 'Passed {0} in {1:0.0} s', $Name, $timer.Elapsed.TotalSeconds))
}

# The specifications' build builds the primary that the Python checks run.
Invoke-Check 'build' { dotnet build $specifications -c Release -maxCpuCount:8 --nologo -v:q }
Invoke-Check 'specifications' { dotnet test $specifications -c Release --no-build --nologo }
Invoke-Check 'cold-discovery' { python -B (Join-Path $headless verify_cold_discovery.py) --primary $primary --settings $Settings }
Invoke-Check 'answer-deadline' { python -B (Join-Path $headless verify_answer_deadline.py) --primary $primary --settings $Settings }
Invoke-Check 'record-replacement' { pwsh -NoProfile -File (Join-Path $headless verify_record_replacement.ps1) }
Invoke-Check 'profile-lock' { pwsh -NoProfile -File (Join-Path $headless verify_profile_lock.ps1) }
Write-Host "The standalone primary passed the checks that need no Rider. Logs: $logs"
