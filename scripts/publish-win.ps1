$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src/Liserdi.Presence.App/Liserdi.Presence.App.csproj'
$publishDir = Join-Path $repoRoot 'artifacts/publish'
$frameworkPublishDir = Join-Path $repoRoot 'artifacts/publish-framework-dependent'
$buildNumber = 0
if ($env:GITHUB_RUN_NUMBER -match '^\d+$') {
    $buildNumber = [int]$env:GITHUB_RUN_NUMBER
}
$applicationVersion = "0.4.$buildNumber"

if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}
if (Test-Path $frameworkPublishDir) {
    Remove-Item $frameworkPublishDir -Recurse -Force
}
New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
New-Item -ItemType Directory -Path $frameworkPublishDir -Force | Out-Null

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

    Rename-Item -Path $builtExe -NewName 'LISERDI-Presence.exe'
    $selfContainedExe = Join-Path $publishDir 'LISERDI-Presence.exe'
    $selfContainedChecksum = Get-FileHash -Path $selfContainedExe -Algorithm SHA256

    dotnet publish $project `
        --configuration Release `
        --runtime win-x64 `
        --self-contained false `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        "-p:Version=$applicationVersion" `
        --output $frameworkPublishDir

    if ($LASTEXITCODE -ne 0) {
        throw "Framework-dependent dotnet publish failed with exit code $LASTEXITCODE"
    }

    $frameworkBuiltExe = Join-Path $frameworkPublishDir 'LISERDI.Presence.exe'
    if (-not (Test-Path $frameworkBuiltExe)) {
        throw "Expected framework-dependent executable was not produced: $frameworkBuiltExe"
    }

    $frameworkExe = Join-Path $publishDir 'LISERDI-Presence-Net10.exe'
    Copy-Item -Path $frameworkBuiltExe -Destination $frameworkExe
    $frameworkChecksum = Get-FileHash -Path $frameworkExe -Algorithm SHA256

    @(
        "{0}  {1}" -f $selfContainedChecksum.Hash.ToLowerInvariant(), 'LISERDI-Presence.exe'
        "{0}  {1}" -f $frameworkChecksum.Hash.ToLowerInvariant(), 'LISERDI-Presence-Net10.exe'
    ) | Set-Content -Path (Join-Path $publishDir 'SHA256SUMS.txt') -Encoding utf8

    Write-Host "Version: $applicationVersion"
    Write-Host "Self-contained size: $((Get-Item $selfContainedExe).Length) bytes"
    Write-Host "Framework-dependent size: $((Get-Item $frameworkExe).Length) bytes"
    Write-Host "SHA256 (self-contained): $($selfContainedChecksum.Hash.ToLowerInvariant())"
    Write-Host "SHA256 (framework-dependent): $($frameworkChecksum.Hash.ToLowerInvariant())"
}
finally {
    Pop-Location
}
