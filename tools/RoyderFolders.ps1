# Where Royder's folders are on this machine, for the scripts that install the standalone primary: dot-source it. In C#,
# the host's RoyderFolder and the primary's SharedRiderSettings say the same.

# What Royder keeps: the installed primary, the everyday tools builds, the records of the calls, the sandbox's history.
# What it builds again when it is gone goes in a temporary folder instead.
$RoyderFolder = Join-Path $env:LOCALAPPDATA 'Royder'

# Where all of it was until 2026-12-08, caches included. Move-RoyderOutOfItsOldFolder.ps1 moves it, and leaves a
# junction to Royder's folder here for what still reads the old paths.
$RoyderFolderBefore20261208 = Join-Path $env:LOCALAPPDATA 'DotNetAnalysisAndRefactoringMcp'

# The installed primary's settings file: in Royder's folder, or in the old one until an update moves the installation.
function Get-InstalledPrimarySettings {
   $settings = Join-Path $RoyderFolder 'primary/settings.json'
   $before = Join-Path $RoyderFolderBefore20261208 'primary/settings.json'
   if (!(Test-Path -LiteralPath $settings) -and (Test-Path -LiteralPath $before)) { return $before }
   $settings
}

# Whether the old folder still holds Royder's data, rather than being the junction to Royder's folder.
function Test-RoyderStillInItsOldFolder {
   (Test-Path -LiteralPath $RoyderFolderBefore20261208) -and !(Get-Item -LiteralPath $RoyderFolderBefore20261208 -Force).LinkType
}

# The temporary folder of the primary the sign-in task runs: the user's own, from the user's environment, as
# Path.GetTempPath reads it, TMP before TEMP. Not this process's: an agent's is C:\Dev\AgentTMP.
function Get-TemporaryFolderOfTheSignInTask {
   foreach ($name in 'TMP', 'TEMP') {
      $folder = [Environment]::GetEnvironmentVariable($name, 'User')
      if ($folder) { return [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($folder)) }
   }
   throw 'This user has no TMP or TEMP variable of their own, from which the sign-in task gives the primary its temporary folder.'
}

# The private Rider's profile of the primary that runs from the package folder named $Package, as SharedRiderSettings
# takes it when the settings name none.
function Get-PrivateRiderProfile([string]$Package) {
   Join-Path (Get-TemporaryFolderOfTheSignInTask) "Royder/private-rider/$Package"
}
