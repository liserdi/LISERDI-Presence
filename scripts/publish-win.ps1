$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src/Liserdi.Presence.App/Liserdi.Presence.App.csproj'
$publishDir = Join-Path $repoRoot 'artifacts/publish'
$buildNumber = 0
if ($env:GITHUB_RUN_NUMBER -match '^\d+$') {
    $buildNumber = [int]$env:GITHUB_RUN_NUMBER
}
$applicationVersion = "0.4.$buildNumber"

if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}
New-Item -ItemType Directory -Path $publishDir -Force | Out-Null

Push-Location $repoRoot
try {
    dotnet publish $project `
        --configuration Release `
        --runtime win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        "-p:Version=$applicationVersion" `
        --output $publishDir

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE"
    }

    $builtExe = Join-Path $publishDir 'LISERDI.Presence.exe'
    if (-not (Test-Path $builtExe)) {
        throw "Expected executable was not produced: $builtExe"
    }

    $checksum = Get-FileHash -Path $builtExe -Algorithm SHA256
    "{0}  {1}" -f $checksum.Hash.ToLowerInvariant(), 'LISERDI-Presence.exe' |
        Set-Content -Path (Join-Path $publishDir 'SHA256SUMS.txt') -Encoding utf8

    Rename-Item -Path $builtExe -NewName 'LISERDI-Presence.exe'
    Write-Host "Version: $applicationVersion"
    Write-Host "Published: $(Join-Path $publishDir 'LISERDI-Presence.exe')"
    Write-Host "SHA256: $($checksum.Hash.ToLowerInvariant())"
}
finally {
    Pop-Location
}
