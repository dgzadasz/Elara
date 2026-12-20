# Builds the release files into .\dist
#   ELARA-Setup.exe       the installer (same program: started under this name it runs setup)
#   Elara-portable.zip    Elara.exe + portable.txt, settings stay next to the exe
#   SHA256SUMS.txt        checksums; attach it to the GitHub release, the updater verifies downloads with it
#
#   .\build.ps1                    version from Elara.csproj
#   .\build.ps1 -Version 0.2.1     override the version (used to test updates)

param(
    [string]$Version = '',
    [string]$Dist = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $Dist) { $Dist = Join-Path $root 'dist' }
$work = Join-Path $env:TEMP 'elara-build'
$src  = Join-Path $work 'src'
$out  = Join-Path $work 'out'

if (Test-Path $Dist) { Remove-Item $Dist -Recurse -Force }
if (Test-Path $work) { cmd /c "rd /s /q `"$work`"" }
New-Item -ItemType Directory -Force $Dist, $src | Out-Null

# publish from a short, clean copy: deep folders break the 260 character path limit
# and stale build output can make the SDK bundle the wrong launcher
robocopy (Join-Path $root 'src\Elara') $src /E /XD bin obj /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -ge 8) { throw 'copying the source failed' }

$extra = @()
if ($Version) { $extra += "-p:Version=$Version" }
dotnet publish (Join-Path $src 'Elara.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none @extra -o $out
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }

Copy-Item (Join-Path $out 'Elara.exe') (Join-Path $Dist 'ELARA-Setup.exe')

$stage = Join-Path $out 'portable'
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item (Join-Path $out 'Elara.exe') $stage
Set-Content -Path (Join-Path $stage 'portable.txt') -Value 'ELARA keeps its settings in the data folder next to this file.' -Encoding utf8
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath (Join-Path $Dist 'Elara-portable.zip')

$sums = Get-ChildItem $Dist -File | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)" }
Set-Content -Path (Join-Path $Dist 'SHA256SUMS.txt') -Value $sums -Encoding ascii

Get-ChildItem $Dist | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
