#requires -Version 7.4
<#
.SYNOPSIS
   Installs a scratch standalone primary from the first of -Packages, beside the everyday one, updates it to each of the
   others in turn with tools/Update-InstalledRoyderPrimary.ps1, and checks each update: which primary serves, its
   settings and sign-in task, the packages kept, and the private Riders' profiles.
.DESCRIPTION
   Everything is in a folder of the run's own under $env:TEMP: a %LOCALAPPDATA% of its own, which the install scripts
   are run with, and a small repository with a solution, which the scratch installation trusts. Its sign-in task,
   RoyderPrimaryScratch, runs each primary as the everyday task does, with the user's own environment, so a private
   Rider's profile is in the user's temporary folder, Royder/private-rider/<package>: the run deletes those of its
   packages. The scratch primary serves 24950, its private Rider 24951 and 24960-24969.

   Each package is copied in under a name of the run's own, s<N>-<package>, as a package folder's name names its
   profile. Give a package twice to update to it again, as a rollback does.

   -OldLayout installs the first package as an installation was until 2026-12-08, in DotNetAnalysisAndRefactoringMcp,
   with sandbox folders of then, and checks that the first update moves it into Royder's folder
   (tools/Move-RoyderOutOfItsOldFolder.ps1). -OpenAProject opens the repository's solution in the private Rider before
   each update, which the update then closes (-CloseOpenProjects). -Keep leaves the scratch primary serving, and its folder.

   Each check prints PASS or FAIL; the run fails when one fails.
.EXAMPLE
   pwsh tests/headless/verify_update.ps1 -Packages $env:LOCALAPPDATA/Royder/primary/e36e527, <new package> -OldLayout -OpenAProject
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string[]]$Packages,
      [switch]$OldLayout,
      [switch]$OpenAProject,
      [switch]$Keep)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
. "$root/tools/RoyderFolders.ps1"
$taskName = 'RoyderPrimaryScratch'
$port = 24950
# Short: the private Rider's profile is deep in it, and its own paths deeper still.
$lab = [IO.Directory]::CreateDirectory((Join-Path $env:TEMP "ru-$(Get-Date -Format MMddHHmmss)")).FullName
$local = [IO.Directory]::CreateDirectory((Join-Path $lab local)).FullName
$royder = Join-Path $local Royder
$before = Join-Path $local DotNetAnalysisAndRefactoringMcp
$failures = 0
Write-Host "The scratch installation: $lab"

function Test-That([string]$What, [bool]$Holds) {
   Write-Host "$(if ($Holds) { 'PASS' } else { 'FAIL' }) $What"
   if (!$Holds) { $script:failures++ }
}

function New-Repository {
   $repository = [IO.Directory]::CreateDirectory((Join-Path $lab repository)).FullName
   git -C $repository init -q -b main
   dotnet new classlib -o (Join-Path $repository Library) -n Library --force | Out-Null
   dotnet new sln -o $repository -n Scratch --format sln | Out-Null
   dotnet sln (Join-Path $repository Scratch.sln) add (Join-Path $repository Library/Library.csproj) | Out-Null
   git -C $repository add -A
   git -C $repository -c user.name=check -c user.email=check@localhost commit -q -m 'A solution to open'
   $repository
}

# A copy of the package, named s<N>-<package>, put in where New-RoyderPrimaryPackage.ps1 builds packages,
# Royder's folder, just before the update to it, or the first in the installation's folder.
function Copy-Package([int]$Index) {
   $source = (Get-Item -LiteralPath $Packages[$Index]).FullName
   $parent = if ($Index -eq 0 -and $OldLayout) { Join-Path $before primary } else { Join-Path $royder primary }
   $copy = Join-Path ([IO.Directory]::CreateDirectory($parent).FullName) "s$($Index + 1)-$(Split-Path -Leaf $source)"
   Copy-Item -LiteralPath $source -Destination $copy -Recurse
   $script:copies += $copy
   $copy
}

function Get-Manifest([string]$Package) { Get-Content -Raw -LiteralPath (Join-Path $Package RiderHost/package.json) | ConvertFrom-Json }

function Write-FirstSettings([string]$Package, [string]$Repository) {
   $installRoot = if ($OldLayout) { $before } else { $royder }
   $rider = [ordered]@{
      riderHome = (Get-Content -Raw -LiteralPath (Get-InstalledPrimarySettings) | ConvertFrom-Json).rider.riderHome
      assetsDirectory = Join-Path $Package RiderHost
      toolsBuild = (Get-Manifest $Package).build
      toolsFolder = Join-Path $installRoot tools
      remoteDevPort = $port + 1
      backendMcpPort = $port + 10
   }
   if ($OldLayout) { $rider.profileDirectory = Join-Path $before "primary/everyday-state-$(Split-Path -Leaf $Package)" }
   elseif (!(Get-Manifest $Package).profileInTheTemporaryFolder) { $rider.profileDirectory = Get-PrivateRiderProfile (Split-Path -Leaf $Package) }
   $settings = Join-Path $installRoot primary/settings.json
   [ordered]@{ port = $port; repositories = @($Repository); catalogFile = Join-Path $Package catalog.json; rider = $rider } |
      ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $settings -Encoding utf8NoBOM
   $settings
}

# What an installation had in DotNetAnalysisAndRefactoringMcp until 2026-12-08 besides its package and settings, and
# the sandbox folders of then, with history in Royder's folder too, from a checkout's run since.
function Add-TheOldLayoutsData {
   foreach ($file in 'tools/2026-01-01_00-00-00-0000000/host.sha256', 'primary/s0-old/Royder.Primary.exe',
                     'primary/everyday-state-s0-old/cache.bin', 'primary/logs/primary-20260101-000000-000.log',
                     'primary/settings.before-s0-old-20260101-000000-000.json') {
      New-Item -ItemType File -Force -Path (Join-Path $before $file) -Value 'seed' | Out-Null
   }
   Set-Content -LiteralPath (Join-Path ([IO.Directory]::CreateDirectory((Join-Path $before calls)).FullName) calls.jsonl) -Value '{"seed":"everyday"}'
   $sandbox = Join-Path $local DotNetAnalysisAndRefactoringMcpSandbox
   foreach ($file in 'system/cache.bin', 'calls/calls.1.jsonl', 'calls/calls.jsonl') { New-Item -ItemType File -Force -Path (Join-Path $sandbox $file) -Value "{`"seed`":`"$file`"}`n" | Out-Null }
   Set-Content -LiteralPath (Join-Path $sandbox specification-runs.log) -Value 'run before the move'
   New-Item -ItemType File -Force -Path (Join-Path $local DotNetAnalysisAndRefactoringMcpSandboxPeer/system/cache.bin) -Value 'seed' | Out-Null
   New-Item -ItemType File -Force -Path (Join-Path $royder sandbox/specification-runs.log) -Value "run since the move`n" | Out-Null
   New-Item -ItemType File -Force -Path (Join-Path $royder sandbox/calls/calls.jsonl) -Value "{`"seed`":`"since`"}`n" | Out-Null
}

function Get-Health { Invoke-RestMethod "http://127.0.0.1:$port/health" -NoProxy -TimeoutSec 15 }

function Get-ServingExecutable { (Get-Process -Id (Get-Health).primary.processId).Path }

function Wait-ForServing([string]$Package) {
   $until = [datetime]::UtcNow.AddSeconds(60)
   while ([datetime]::UtcNow -lt $until) {
      try { if ((Get-ServingExecutable) -eq (Join-Path $Package Royder.Primary.exe)) { return $true } } catch { }
      Start-Sleep -Seconds 1
   }
   $false
}

# Opens the repository's solution in the private Rider of the primary that runs from $Package: a call on its file, sent
# again while the primary answers that the solution is still opening, as an agent would. Then checks that its profile
# is where the update looks for it: where the settings name it, or else in the user's temporary folder.
function Open-TheProject([string]$Repository, [string]$Package) {
   $call = @{ jsonrpc = '2.0'; id = 1; method = 'tools/call'
              params = @{ name = 'list_symbols_in_file'; arguments = @{ filePath = Join-Path $Repository Library\Class1.cs } } } | ConvertTo-Json -Depth 5
   $until = [datetime]::UtcNow.AddMinutes(10)
   while ($true) {
      $answer = Invoke-RestMethod "http://127.0.0.1:$port/" -Method Post -ContentType 'application/json' -Body $call -NoProxy -TimeoutSec 90
      $text = $answer.result.content[0].text
      if (!($answer.result.isError -and $text -match 'still opening')) { break }
      if ([datetime]::UtcNow -gt $until) { break }
      Start-Sleep -Seconds 5
   }
   Test-That "$(Split-Path -Leaf $Package)'s private Rider opens the solution: $text" (!$answer.result.isError)
   $settingsFile = Join-Path $royder primary\settings.json
   if (!(Test-Path -LiteralPath $settingsFile)) { $settingsFile = Join-Path $before primary\settings.json }
   $named = (Get-Content -Raw -LiteralPath $settingsFile | ConvertFrom-Json).rider.PSObject.Properties['profileDirectory']
   $profile = if ($named) { $named.Value } else { Get-PrivateRiderProfile (Split-Path -Leaf $Package) }
   Test-That "its profile is where the update looks for it, $profile" (Test-Path -LiteralPath (Join-Path $profile current.json))
}

function Invoke-Update([string]$Package) {
   $everyday = $env:LOCALAPPDATA
   try {
      $env:LOCALAPPDATA = $local
      & "$root/tools/Update-InstalledRoyderPrimary.ps1" -PackageDirectory $Package -TaskName $taskName -CloseOpenProjects
   } finally { $env:LOCALAPPDATA = $everyday }
}

function Test-TheMove {
   Test-That "the old folder is a junction to Royder's" ((Get-Item -LiteralPath $before -Force).LinkType -eq 'Junction' -and (Get-Item -LiteralPath $before -Force).Target -eq $royder)
   Test-That 'its tools builds are in Royder''s folder' (Test-Path (Join-Path $royder tools/2026-01-01_00-00-00-0000000/host.sha256))
   Test-That 'its call records are in Royder''s folder' ((Get-Content -Raw (Join-Path $royder calls/calls.jsonl)) -match '"everyday"')
   Test-That 'its logs are in Royder''s folder' (Test-Path (Join-Path $royder primary/logs/primary-20260101-000000-000.log))
   Test-That 'its other package is gone, with its profile and settings backup' (!(Get-ChildItem $royder -Recurse -Force -Filter '*s0-old*'))
   Test-That 'nothing of it is left aside' (!(Get-Item -Path "$before.moving-*" -Force -ErrorAction SilentlyContinue))
   Test-That 'the old sandbox folders are gone' (!(Test-Path (Join-Path $local DotNetAnalysisAndRefactoringMcpSandbox)) -and !(Test-Path (Join-Path $local DotNetAnalysisAndRefactoringMcpSandboxPeer)))
   $log = Get-Content -LiteralPath (Join-Path $royder sandbox/specification-runs.log)
   Test-That 'the specification runs'' log has the old runs, then those since' (($log -join '|') -eq 'run before the move|run since the move')
   $calls = (Get-Content -Raw (Join-Path $royder sandbox/calls/calls.jsonl)) -split "`n" | Where-Object { $_ }
   Test-That 'the sandbox''s call records are the old ones, oldest first, then those since' (($calls -join '|') -eq '{"seed":"calls/calls.1.jsonl"}|{"seed":"calls/calls.jsonl"}|{"seed":"since"}')
}

function Test-TheUpdate([string]$Package, [string]$Previous, [string[]]$Deleted) {
   $settingsFile = Join-Path $royder primary\settings.json
   $settings = Get-Content -Raw -LiteralPath $settingsFile | ConvertFrom-Json
   $manifest = Get-Manifest $Package
   Test-That "$(Split-Path -Leaf $Package) serves" (Wait-ForServing $Package)
   Test-That 'the settings name its catalog' ($settings.catalogFile -eq (Join-Path $Package catalog.json))
   Test-That 'they name the tools folder in Royder''s folder' ($settings.rider.toolsFolder -eq (Join-Path $royder tools))
   $named = $settings.rider.PSObject.Properties['profileDirectory']
   Test-That "they name a profile only for a package from before 2026-12-08" ($manifest.profileInTheTemporaryFolder ? !$named :
      $named -and $named.Value -eq (Get-PrivateRiderProfile (Split-Path -Leaf $Package)))
   Test-That 'the sign-in task runs it with the settings in Royder''s folder' ((Get-ScheduledTask -TaskName $taskName).Actions[0].Arguments -match [regex]::Escape("-SettingsFile `"$settingsFile`""))
   $kept = @(Get-ChildItem -LiteralPath (Join-Path $royder primary) -Directory | Where-Object { Test-Path (Join-Path $_.FullName Royder.Primary.exe) } | ForEach-Object Name | Sort-Object)
   Test-That "the packages kept are it and the previous one: $($kept -join ', ')" (($kept -join '|') -eq ((@($Package, $Previous) | ForEach-Object { Split-Path -Leaf $_ } | Sort-Object) -join '|'))
   foreach ($gone in $Deleted) { Test-That "$gone's profile is deleted" (!(Test-Path (Get-PrivateRiderProfile $gone))) }
   Test-That 'one settings backup is left' (@(Get-ChildItem (Join-Path $royder primary) -Filter 'settings.before-*.json').Count -eq 1)
}

function Stop-TheScratchPrimary {
   if (!(Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue)) { return }
   Disable-ScheduledTask -TaskName $taskName | Out-Null
   try {
      $serving = Get-Process -Id (Get-Health).primary.processId
      $settings = Join-Path $royder primary\settings.json
      if (!(Test-Path -LiteralPath $settings)) { $settings = Join-Path $before primary\settings.json }
      & $serving.Path stop $settings
      $null = $serving.WaitForExit(190000)
   } catch { Write-Warning "Stopping the scratch primary: $($_.Exception.Message)" }
   Unregister-ScheduledTask -TaskName $taskName -Confirm:$false
}

if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) { throw "$taskName exists already: another check runs, or one left it. Unregister it first." }
$copies = @()
try {
   $repository = New-Repository
   $first = Copy-Package 0
   $settings = Write-FirstSettings $first $repository
   if ($OldLayout) { Add-TheOldLayoutsData }
   & "$root/tools/Register-RoyderPrimaryAtLogon.ps1" -PrimaryExecutable (Join-Path $first Royder.Primary.exe) -SettingsFile $settings -TaskName $taskName | Out-Null
   Start-ScheduledTask -TaskName $taskName
   Test-That "$(Split-Path -Leaf $first) serves" (Wait-ForServing $first)
   $deleted = @()
   for ($index = 1; $index -lt $Packages.Count; $index++) {
      if ($OpenAProject) { Open-TheProject $repository $copies[$index - 1] }
      $package = Copy-Package $index
      Write-Host "Updating to $(Split-Path -Leaf $package)"
      Invoke-Update $package
      if ($index -eq 1 -and $OldLayout) { Test-TheMove }
      if ($index -ge 2) { $deleted += Split-Path -Leaf $copies[$index - 2] }
      Test-TheUpdate $package $copies[$index - 1] $deleted
   }
   if ($OpenAProject) { Open-TheProject $repository $copies[-1] }
} finally {
   if (!$Keep) {
      Stop-TheScratchPrimary
      foreach ($copy in $copies) { $profile = Get-PrivateRiderProfile (Split-Path -Leaf $copy); if (Test-Path $profile) { Remove-Item -LiteralPath $profile -Recurse -Force } }
      Remove-Item -LiteralPath $lab -Recurse -Force
   }
}
if ($failures) { throw "$failures checks failed." }
Write-Host 'Every check passed.'
