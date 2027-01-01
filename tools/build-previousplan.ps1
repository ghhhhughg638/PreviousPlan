param([Parameter(Mandatory=$true)][string]$GameDir,
      [Parameter(Mandatory=$true)][string]$BetaGameDir)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$game = (Resolve-Path -LiteralPath $GameDir).Path
$manifest = Get-Content -LiteralPath "$root/PreviousPlan.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$version = [version]$manifest.version
$stage = "$root/artifacts/$([guid]::NewGuid().ToString('N'))/PreviousPlan"
$zip = "$root/artifacts/PreviousPlan-v$version.zip"
# Compile the two API variants with the same UI and release version.
$beta = (Resolve-Path -LiteralPath $BetaGameDir).Path
if ((Get-Content "$beta/release_info.json" -Raw | ConvertFrom-Json).version -ne 'v0.115.0') {
    throw "Expected 0.115.0 references"
}
$src = "$stage-beta"
New-Item -ItemType Directory -Path $src -Force | Out-Null
Copy-Item "$root/UndoAndRestartCode","$root/assets","$root/language","$root/PreviousPlan.csproj" $src -Recurse
# The legacy adapter sources differ in game APIs but share the HUD.
$apiFiles = 'CardChoiceCheckpointService','CombatRuntimeStateCleanup','CombatSnapshot','CombatVisualSnapshot','Journal','LastChance','MainFile','ObjectGraphSnapshot','TopBarRestartButton','UndoInputBindings'
$paths = $apiFiles | ForEach-Object { "UndoAndRestartCode/$_.cs" }
git -C $root archive --format=zip "--output=$src/api.zip" 8da0f64 -- $paths
if ($LASTEXITCODE) { throw "The repository history must contain the 0.115.0 adapter (8da0f64)." }
Expand-Archive "$src/api.zip" $src -Force
$project = "$src/PreviousPlan.csproj"
(Get-Content $project -Raw).Replace('</Project>', '<ItemGroup><Compile Remove="UndoAndRestartCode/RoomLifecycle.cs;UndoAndRestartCode/BuildSelector.cs" /></ItemGroup></Project>') | Set-Content $project
$hud = "$src/UndoAndRestartCode/HudLayout.cs"
(Get-Content $hud -Raw).Replace('RoomLifecycle.Changing','RunManager.Instance.IsChangingRooms') | Set-Content $hud
dotnet build "$src/PreviousPlan.csproj" -c Release "-p:Sts2InstallDir=$beta" "-p:AssemblyName=PreviousPlan"
if ($LASTEXITCODE) { throw "Beta build failed." }
$BetaDll = "$src/bin/Release/net9.0/PreviousPlan.dll"
if ((Get-Content "$game/release_info.json" -Raw | ConvertFrom-Json).version -ne 'v0.111.1') {
    throw "Build the main DLL with the 0.111.1 references"
}
dotnet build "$root/PreviousPlan.csproj" -c Release "-p:Sts2InstallDir=$game"
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item -LiteralPath "$root/bin/Release/net9.0/PreviousPlan.Main.dll" -Destination "$stage/PreviousPlan.dll"
Copy-Item -LiteralPath "$root/PreviousPlan.json" -Destination $stage
Copy-Item -LiteralPath $BetaDll -Destination "$stage/PreviousPlan.Beta.dll"
Copy-Item -LiteralPath "$root/language" -Destination $stage -Recurse
Copy-Item -LiteralPath "$root/LICENSE" -Destination "$stage/LICENSE.txt"
Compress-Archive -LiteralPath $stage -DestinationPath $zip -Force
Get-FileHash -LiteralPath $zip -Algorithm SHA256
