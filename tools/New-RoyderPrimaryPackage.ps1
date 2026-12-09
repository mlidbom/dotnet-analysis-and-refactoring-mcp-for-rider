#requires -Version 7.4
<#
.SYNOPSIS
   Builds a primary package from the checked-out commit, captures its tool catalog, and with -Install installs it once
   the everyday primary has no managed project open.
.DESCRIPTION
   The steps of dev_docs/headless-royder/standalone-primary.md's update, as one command. First the count of the
   solution's warnings, by the development tools' `warnings`, and the checks that need no Rider,
   Test-RoyderPrimaryWithoutRider.ps1, in about 30 seconds: on any warning, or when a check fails, it packages nothing. The package goes
   to <PackagesFolder>/<commit>, in Royder's folder unless given. The catalog is captured by a private Rider of its own,
   on ports other than the running primary's, with a settings file and profile in this process's temporary folder that
   are deleted afterwards. The settings name no desktop port and no tools folder, so the capture checks the package's
   own tools build.
   A package of the commit with its catalog, built by an earlier run, such as to verify it before installing it, is used
   as it is.
   Update-InstalledRoyderPrimary.ps1 refuses while the primary has a managed project open; -Install retries it until
   they have closed, which they do after 30 idle minutes.
#>
[CmdletBinding()]
param([string]$PackagesFolder,
      # The solution the capture opens: one in a repository the installed settings name.
      [string]$Solution = (Join-Path $PSScriptRoot '../ReSharperMcp.sln'),
      [switch]$Install,
      [int]$MinutesToWaitForTheManagedProjectsToClose = 60)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RoyderFolders.ps1"
if (!$PackagesFolder) { $PackagesFolder = Join-Path $RoyderFolder primary }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (git -C $root status --porcelain --untracked-files=no) { throw 'Commit first: the package is named after the commit it is built from.' }
$commit = git -C $root rev-parse --short HEAD
$package = Join-Path $PackagesFolder $commit
$installedSettings = Get-InstalledPrimarySettings

function New-Package {
   # No warning reaches an installed primary, as none reaches the everyday Riders (Directory.Build.props).
   dotnet run --project (Join-Path $PSScriptRoot 'DotNetAnalysisAndRefactoringMcp.DevelopmentTools') -- warnings --counts
   if ($LASTEXITCODE) { throw 'The solution has warnings, which no package takes along: `warnings` of the development tools tells them.' }
   & "$PSScriptRoot/Test-RoyderPrimaryWithoutRider.ps1" -Settings $installedSettings
   & "$PSScriptRoot/Build-HeadlessRoyder.ps1" -OutputDirectory $package

   $installed = Get-Content -Raw -LiteralPath $installedSettings | ConvertFrom-Json
   $manifest = Get-Content -Raw -LiteralPath (Join-Path $package 'RiderHost/package.json') | ConvertFrom-Json
   $capture = [IO.Directory]::CreateDirectory((Join-Path $env:TEMP "Royder/catalog-capture-$commit")).FullName
   $captureProfile = Join-Path $capture profile
   $captureSettings = Join-Path $capture settings.json
   [ordered]@{
      port = 24930
      repositories = @($installed.repositories | Where-Object { $_ })
      repositoryFolders = @($installed.repositoryFolders | Where-Object { $_ })
      catalogFile = Join-Path $package 'catalog.json'
      rider = [ordered]@{
         profileDirectory = $captureProfile
         riderHome = $installed.rider.riderHome
         assetsDirectory = Join-Path $package 'RiderHost'
         toolsBuild = $manifest.build
         remoteDevPort = 24931
         backendMcpPort = 24941
      }
   } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $captureSettings -Encoding utf8NoBOM
   try {
      & (Join-Path $package 'Royder.Primary.exe') prepare-catalog $captureSettings (Resolve-Path $Solution).Path
      if ($LASTEXITCODE) { throw "The catalog capture failed with exit code $LASTEXITCODE." }
   } finally {
      foreach ($attempt in 1..10) {
         # The capture's Rider can hold files of its profile a moment after it exits.
         try { Remove-Item -LiteralPath $capture -Recurse -Force; break }
         catch { if ($attempt -eq 10) { Write-Warning "Couldn't delete $($capture): $_" } else { Start-Sleep -Seconds 3 } }
      }
   }
   Write-Host "Packaged $commit in $package"
}

if (Test-Path -LiteralPath (Join-Path $package 'catalog.json')) { Write-Host "Using $package, packaged before." }
elseif (Test-Path -LiteralPath $package) { throw "$package exists without a catalog: a run that didn't finish. Delete it first." }
else { New-Package }

if ($Install) {
   $until = (Get-Date).AddMinutes($MinutesToWaitForTheManagedProjectsToClose)
   while ($true) {
      try { & "$PSScriptRoot/Update-InstalledRoyderPrimary.ps1" -PackageDirectory $package; break }
      catch {
         # A primary before 2026-11-24's answered its /health with a 500 when the private Rider's reset the connection.
         if ($_.Exception.Message -notmatch 'managed projects open|has not drained|HttpClient.Timeout|500 \(Internal Server Error\)' -or (Get-Date) -gt $until) { throw }
         Start-Sleep -Seconds 30
      }
   }
   Write-Host "Installed $commit"
}
