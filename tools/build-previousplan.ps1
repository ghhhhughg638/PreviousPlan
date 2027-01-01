param([Parameter(Mandatory=$true)][string]$GameDir,
      [Parameter(Mandatory=$true)][string]$BetaDll)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$game = (Resolve-Path -LiteralPath $GameDir).Path
$manifest = Get-Content -LiteralPath "$root/PreviousPlan.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$version = [version]$manifest.version
$stage = "$root/artifacts/$([guid]::NewGuid().ToString('N'))/PreviousPlan"
$zip = "$root/artifacts/PreviousPlan-v$version.zip"
# Keep the shipped beta implementation byte-identical to the v1.5.2 release.
if ((Get-FileHash -LiteralPath $BetaDll).Hash -ne '64ABEE017F5FF1C1241178982A6D7656230736F0790EF0D5BAA42E540439A059') {
    throw "Expected the original PreviousPlan.dll from PreviousPlan-v1.5.2.zip"
}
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
