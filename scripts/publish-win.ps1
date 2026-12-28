$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src/Liserdi.Presence.App/Liserdi.Presence.App.csproj'
$publishDir = Join-Path $repoRoot 'artifacts/publish'
$buildDir = Join-Path $repoRoot 'artifacts/publish-net10'
$buildNumber = 0
if ($env:GITHUB_RUN_NUMBER -match '^\d+$') {
    $buildNumber = [int]$env:GITHUB_RUN_NUMBER
}
$applicationVersion = "0.4.$buildNumber"
$maximumExecutableBytes = 20MB

foreach ($directory in @($publishDir, $buildDir)) {
    if (Test-Path $directory) {
        Remove-Item $directory -Recurse -Force
    }
}
New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
New-Item -ItemType Directory -Path $buildDir -Force | Out-Null

Push-Location $repoRoot
try {
    dotnet publish $project --configuration Release --runtime win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false "-p:Version=$applicationVersion" --output $buildDir

    if ($LASTEXITCODE -ne 0) {
        throw "Framework-dependent dotnet publish failed with exit code $LASTEXITCODE"
    }

    $builtExe = Join-Path $buildDir 'LISERDI.Presence.exe'
    if (-not (Test-Path $builtExe)) {
        throw "Expected .NET 10 executable was not produced: $builtExe"
    }

    $releaseExe = Join-Path $publishDir 'LISERDI-Presence-Net10.exe'
    Copy-Item -Path $builtExe -Destination $releaseExe

    $fileInfo = Get-Item $releaseExe
    if ($fileInfo.Length -gt $maximumExecutableBytes) {
        throw "The compact executable exceeds the 20 MB release limit: $($fileInfo.Length) bytes"
    }

    $checksum = Get-FileHash -Path $releaseExe -Algorithm SHA256
    "{0}  {1}" -f $checksum.Hash.ToLowerInvariant(), 'LISERDI-Presence-Net10.exe' |
        Set-Content -Path (Join-Path $publishDir 'SHA256SUMS.txt') -Encoding utf8

    Write-Host "Version: $applicationVersion"
    Write-Host "Compact .NET 10 executable size: $($fileInfo.Length) bytes"
    Write-Host "SHA256: $($checksum.Hash.ToLowerInvariant())"
}
finally {
    Pop-Location
}
