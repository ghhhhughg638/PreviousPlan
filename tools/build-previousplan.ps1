param([Parameter(Mandatory=$true)][string]$GameDir)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$game = (Resolve-Path -LiteralPath $GameDir).Path
$manifest = Get-Content -LiteralPath "$root/PreviousPlan.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$version = [version]$manifest.version
$stage = "$root/artifacts/$([guid]::NewGuid().ToString('N'))/PreviousPlan"
$zip = "$root/artifacts/PreviousPlan-v$version.zip"
dotnet build "$root/PreviousPlan.csproj" -c Release "-p:Sts2InstallDir=$game"
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item -LiteralPath "$root/bin/Release/net9.0/PreviousPlan.dll","$root/PreviousPlan.json" -Destination $stage
Copy-Item -LiteralPath "$root/language" -Destination $stage -Recurse
Copy-Item -LiteralPath "$root/LICENSE" -Destination "$stage/LICENSE.txt"
Compress-Archive -LiteralPath $stage -DestinationPath $zip -Force
Get-FileHash -LiteralPath $zip -Algorithm SHA256
