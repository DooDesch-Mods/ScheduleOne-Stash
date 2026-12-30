<#
.SYNOPSIS
  Gets everything ready to build one of DooDesch's Schedule I mods from source.

.DESCRIPTION
  1. Copies the game, MelonLoader and mod DLLs out of your own Schedule I install into Stash/lib. They are TVGS and
     third-party binaries, never committed (see .gitignore). Nothing in your game folder is changed.
  2. Creates a folder link "Workspace" next to the Stash folder that points at Stash. The mod projects look for their
     shared files under that name.
  Run it again after a game, MelonLoader or S1API update.

.EXAMPLE
  ./tools/copy-game-libs.ps1 -GameRoot "D:\SteamLibrary\steamapps\common\Schedule I"
#>
param(
  [Parameter(Mandatory = $true)]
  [string]$GameRoot
)

$ErrorActionPreference = "Stop"

$stash  = Split-Path -Parent $PSScriptRoot
$libs   = Join-Path $stash "lib/il2cpp"
$il2cpp = Join-Path $GameRoot "MelonLoader/Il2CppAssemblies"
$mlNet6 = Join-Path $GameRoot "MelonLoader/net6"
if (-not (Test-Path $mlNet6)) { $mlNet6 = Join-Path $GameRoot "MelonLoader/net6.0" }

if (-not (Test-Path $il2cpp)) { throw "Il2CppAssemblies not found at '$il2cpp'. Start the game once with MelonLoader so it generates them, then run this again." }
if (-not (Test-Path $mlNet6)) { throw "MelonLoader not found at '$mlNet6'." }

function Copy-Dlls($from, $folder) {
  $to = Join-Path $libs $folder
  New-Item -ItemType Directory -Force -Path $to | Out-Null
  $dlls = @(Get-ChildItem -LiteralPath $from -Filter *.dll -File)
  $dlls | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $to -Force }
  Write-Host "  $folder - $($dlls.Count) DLLs"
}

Copy-Dlls $il2cpp "game"
Copy-Dlls $mlNet6 "melonloader"

# Mods that other mods compile against. Only the ones you have installed are copied.
$mods = [ordered]@{
  "s1api"           = "S1API.Il2Cpp.MelonLoader.dll"
  "s1mapi"          = "S1MAPI_Il2Cpp.dll"
  "steamnetworklib" = "SteamNetworkLib-IL2Cpp.dll"
  "chassis"         = "Chassis.dll"
  "mapexpansions"   = "MapExpansions.dll"
  "marcosbodyshop"  = "MarcosBodyshop.dll"
  "personnel"       = "Personnel.dll"
  "sidehustle"      = "SideHustle.dll"
}
$places = @("Mods", "UserLibs", "Plugins") | ForEach-Object { Join-Path $GameRoot $_ } | Where-Object { Test-Path $_ }
foreach ($folder in $mods.Keys) {
  $dll = $null
  if ($places) { $dll = Get-ChildItem -LiteralPath $places -Filter $mods[$folder] -File -Recurse | Select-Object -First 1 }
  if (-not $dll) { Write-Host "  $folder - $($mods[$folder]) is not installed (only needed if the mod you build uses it)"; continue }
  $to = Join-Path $libs $folder
  New-Item -ItemType Directory -Force -Path $to | Out-Null
  Copy-Item -LiteralPath $dll.FullName -Destination $to -Force
  Write-Host "  $folder - $($dll.Name)"
}

# A folder link needs no admin rights on Windows as a junction.
function Add-FolderLink($path, $target) {
  if (Test-Path -LiteralPath $path) {
    if (Test-Path -LiteralPath (Join-Path $path "build/ModVersion.props")) { return }
    if (Test-Path -LiteralPath (Join-Path $path "il2cpp/game")) { return }
    throw "'$path' already exists and is something else. Put Stash and the mod into a folder of their own and run this again."
  }
  $type = "SymbolicLink"
  if ($env:OS -eq "Windows_NT") { $type = "Junction" }
  New-Item -ItemType $type -Path $path -Target $target | Out-Null
  Write-Host "  link $path -> $target"
}
Add-FolderLink (Join-Path (Split-Path -Parent $stash) "Workspace") $stash
# Some projects name the reference folder of one game version.
Add-FolderLink (Join-Path $stash "lib-0.4.9f5") (Join-Path $stash "lib")

Write-Host "Done. Clone the mod next to Stash and build it:"
Write-Host "  dotnet build ../ScheduleOne-<Mod> -c Release"
