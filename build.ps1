# Builds the release files into .\dist
#   Elara.exe             single file, self-contained (no .NET install needed)
#   Elara-portable.zip    same exe + portable.txt, settings stay next to the exe
# Optional: installer\Elara.iss with Inno Setup 6 (iscc) if it is installed.

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$work = Join-Path $env:TEMP 'elara-build'
$src  = Join-Path $work 'src'
$out  = Join-Path $work 'out'

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
if (Test-Path $work) { cmd /c "rd /s /q `"$work`"" }
New-Item -ItemType Directory -Force $dist, $src | Out-Null

# publish from a short, clean copy: deep folders break the 260 character path limit
# and stale build output can make the SDK bundle the wrong launcher
robocopy (Join-Path $root 'src\Elara') $src /E /XD bin obj /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -ge 8) { throw 'copying the source failed' }

dotnet publish (Join-Path $src 'Elara.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -o $out
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }

Copy-Item (Join-Path $out 'Elara.exe') $dist

$stage = Join-Path $out 'portable'
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item (Join-Path $out 'Elara.exe') $stage
Set-Content -Path (Join-Path $stage 'portable.txt') -Value 'ELARA keeps its settings in the data folder next to this file.' -Encoding utf8
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath (Join-Path $dist 'Elara-portable.zip')

$iscc = Get-Command iscc -ErrorAction SilentlyContinue
if (-not $iscc) { $iscc = Get-Item "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" -ErrorAction SilentlyContinue }
if ($iscc) {
    & $iscc.Source (Join-Path $root 'installer\Elara.iss') "/O$dist" | Out-Null
    Write-Host 'Installer built.'
} else {
    Write-Host 'Inno Setup not found: skipped the installer (the exe and the zip are ready).'
}

Get-ChildItem $dist | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
