[CmdletBinding()]
param(
    [string]$BundleDirectory = "target/liserdi-voice-bundle"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $repoRoot

function Get-Sha256([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Download-Verified(
    [string]$Url,
    [string]$Destination,
    [string]$ExpectedSha256
) {
    $parent = Split-Path -Parent $Destination
    if ($parent) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }

    if ((Test-Path -LiteralPath $Destination) -and (Get-Sha256 $Destination) -eq $ExpectedSha256.ToLowerInvariant()) {
        Write-Host "[OK] cached asset: $([IO.Path]::GetFileName($Destination))"
        return
    }

    if (Test-Path -LiteralPath $Destination) { Remove-Item -LiteralPath $Destination -Force }
    Write-Host "[..] downloading $Url"
    Invoke-WebRequest -Uri $Url -OutFile $Destination -MaximumRedirection 10

    $actual = Get-Sha256 $Destination
    if ($actual -ne $ExpectedSha256.ToLowerInvariant()) {
        Remove-Item -LiteralPath $Destination -Force -ErrorAction SilentlyContinue
        throw "SHA-256 mismatch for $Destination. Expected $ExpectedSha256, got $actual"
    }
    Write-Host "[OK] SHA-256 verified: $([IO.Path]::GetFileName($Destination))"
}

# Restore the exact Cargo.lock produced by the successful Windows CI build.
$expectedLockSha256 = "2c59fbf9c432dfdf3fc9a775aa0eeadba018140e05f8433fc36198258570edc9"
$lockPath = Join-Path $repoRoot "Cargo.lock"

if (-not (Test-Path -LiteralPath $lockPath)) {
    $lockParts = @(
        (Join-Path $PSScriptRoot "lockfile-snapshot\\Cargo.lock.gz.part-001"),
        (Join-Path $PSScriptRoot "lockfile-snapshot\\Cargo.lock.gz.part-002")
    )
    $lockArchive = Join-Path $env:TEMP "liserdi-voice-cargo-lock-$PID.gz"
    $archiveStream = [IO.File]::Create($lockArchive)
    try {
        foreach ($partPath in $lockParts) {
            if (-not (Test-Path -LiteralPath $partPath)) {
                throw "Pinned Cargo lock snapshot part not found: $partPath"
            }
            $partStream = [IO.File]::OpenRead($partPath)
            try { $partStream.CopyTo($archiveStream) }
            finally { $partStream.Dispose() }
        }
    }
    finally { $archiveStream.Dispose() }

    $sourceStream = [IO.File]::OpenRead($lockArchive)
    $destinationStream = [IO.File]::Create($lockPath)
    $gzipStream = [IO.Compression.GzipStream]::new($sourceStream, [IO.Compression.CompressionMode]::Decompress)
    try { $gzipStream.CopyTo($destinationStream) }
    finally {
        $gzipStream.Dispose()
        $destinationStream.Dispose()
        $sourceStream.Dispose()
        Remove-Item -LiteralPath $lockArchive -Force -ErrorAction SilentlyContinue
    }
}

$actualLockSha256 = Get-Sha256 $lockPath
if ($actualLockSha256 -ne $expectedLockSha256) {
    throw "Cargo.lock SHA-256 mismatch. Expected $expectedLockSha256, got $actualLockSha256"
}
Write-Host "[OK] Restored and verified pinned Cargo.lock: $actualLockSha256"

# Resolve only the pinned dependency graph and prepare its build-time RNNoise weights.
& cargo fetch --locked
if ($LASTEXITCODE -ne 0) { throw "cargo fetch --locked failed with exit code $LASTEXITCODE" }

$metadataOutput = & cargo metadata --format-version 1
if ($LASTEXITCODE -ne 0) { throw "cargo metadata failed with exit code $LASTEXITCODE" }
$metadata = ($metadataOutput -join [Environment]::NewLine) | ConvertFrom-Json

$denoisePackage = $metadata.packages | Where-Object { $_.name -eq "vidar-denoise" } | Select-Object -First 1
if (-not $denoisePackage) { throw "The pinned vidar-denoise package was not found in cargo metadata." }

$denoiseCrateRoot = Split-Path -Parent $denoisePackage.manifest_path
$upstreamRoot = [IO.Path]::GetFullPath((Join-Path $denoiseCrateRoot "..\.."))
$rnnoiseRoot = Join-Path $upstreamRoot "third_party\rnnoise"
$rnnoiseModelDirectory = Join-Path $rnnoiseRoot "model"
$rnnoiseDataC = Join-Path $rnnoiseModelDirectory "rnnoise_data.c"
$rnnoiseDataH = Join-Path $rnnoiseModelDirectory "rnnoise_data.h"

if (-not ((Test-Path -LiteralPath $rnnoiseDataC) -and (Test-Path -LiteralPath $rnnoiseDataH))) {
    $rnnoiseVersion = (Get-Content -LiteralPath (Join-Path $rnnoiseRoot "model_version") -Raw).Trim()
    if ($rnnoiseVersion -notmatch "^[0-9a-f]{64}$") { throw "Unexpected RNNoise model checksum in pinned Vidar source." }

    $rnnoiseArchive = Join-Path $env:TEMP "liserdi-rnnoise-$rnnoiseVersion.tar.gz"
    Download-Verified -Url "https://media.xiph.org/rnnoise/models/rnnoise_data-$rnnoiseVersion.tar.gz" -Destination $rnnoiseArchive -ExpectedSha256 $rnnoiseVersion

    $extractDirectory = Join-Path $env:TEMP "liserdi-rnnoise-extract"
    if (Test-Path -LiteralPath $extractDirectory) { Remove-Item -LiteralPath $extractDirectory -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $extractDirectory | Out-Null
    & tar.exe -xzf $rnnoiseArchive -C $extractDirectory
    if ($LASTEXITCODE -ne 0) { throw "Could not extract the verified RNNoise model archive." }

    $dataC = Get-ChildItem -LiteralPath $extractDirectory -Filter "rnnoise_data.c" -Recurse | Select-Object -First 1
    $dataH = Get-ChildItem -LiteralPath $extractDirectory -Filter "rnnoise_data.h" -Recurse | Select-Object -First 1
    if (-not $dataC -or -not $dataH) { throw "The RNNoise archive did not contain both expected model files." }

    New-Item -ItemType Directory -Force -Path $rnnoiseModelDirectory | Out-Null
    Copy-Item -LiteralPath $dataC.FullName -Destination $rnnoiseDataC -Force
    Copy-Item -LiteralPath $dataH.FullName -Destination $rnnoiseDataH -Force
    Write-Host "[OK] RNNoise build weights prepared in the pinned dependency checkout."
}

$bundleRoot = Join-Path $repoRoot $BundleDirectory
if (Test-Path -LiteralPath $bundleRoot) { Remove-Item -LiteralPath $bundleRoot -Recurse -Force }
$modelDirectory = Join-Path $bundleRoot "models"
$licenseDirectory = Join-Path $bundleRoot "licenses"
New-Item -ItemType Directory -Force -Path $modelDirectory, $licenseDirectory | Out-Null

# DPDFNet Voice HD model. The revision is locked by SHA-256; the app never downloads it.
$modelName = "dpdfnet2_48khz_hr"
$modelSha256 = "7f0575a5cec0ba4ffd8f8bd657e06d007e4ccdd955d76faab922b9d3291dc14b"
$modelPath = Join-Path $modelDirectory "$modelName.onnx"
Download-Verified -Url "https://huggingface.co/Ceva-IP/DPDFNet/resolve/dd6818d00f50c836fed43a6243ebe49116de5964/onnx/$modelName.onnx?download=true" -Destination $modelPath -ExpectedSha256 $modelSha256

# Microsoft ONNX Runtime CPU package, extracted from the official NuGet package.
$ortVersion = "1.32.0"
$ortPackageSha256 = "a9150bc2992cbbb6722070da9910e1ffa989a8bfc67bdd5bb8e745ca755641db"
$ortPackagePath = Join-Path $env:TEMP "microsoft.ml.onnxruntime.$ortVersion.nupkg"
Download-Verified -Url "https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime/$ortVersion/microsoft.ml.onnxruntime.$ortVersion.nupkg" -Destination $ortPackagePath -ExpectedSha256 $ortPackageSha256

$ortExtractDirectory = Join-Path $env:TEMP "liserdi-onnxruntime-$ortVersion"
if (Test-Path -LiteralPath $ortExtractDirectory) { Remove-Item -LiteralPath $ortExtractDirectory -Recurse -Force }
New-Item -ItemType Directory -Force -Path $ortExtractDirectory | Out-Null
$ortZipPath = "$ortPackagePath.zip"
Copy-Item -LiteralPath $ortPackagePath -Destination $ortZipPath -Force
Expand-Archive -LiteralPath $ortZipPath -DestinationPath $ortExtractDirectory -Force

$ortNativeDirectory = Join-Path $ortExtractDirectory "runtimes\win-x64\native"
$ortDll = Join-Path $ortNativeDirectory "onnxruntime.dll"
$ortLicense = Join-Path $ortExtractDirectory "LICENSE"
$ortNotices = Join-Path $ortExtractDirectory "ThirdPartyNotices.txt"
foreach ($required in @($ortDll, $ortLicense, $ortNotices)) {
    if (-not (Test-Path -LiteralPath $required)) { throw "The verified ONNX Runtime package is missing $required" }
}

Copy-Item -LiteralPath $ortDll -Destination (Join-Path $bundleRoot "onnxruntime.dll") -Force
Copy-Item -LiteralPath $ortLicense -Destination (Join-Path $licenseDirectory "ONNX-Runtime-LICENSE.txt") -Force
Copy-Item -LiteralPath $ortNotices -Destination (Join-Path $licenseDirectory "ONNX-Runtime-ThirdPartyNotices.txt") -Force

# Preserve licences required by pinned RNNoise and DPDFNet components.
Copy-Item -LiteralPath (Join-Path $rnnoiseRoot "COPYING") -Destination (Join-Path $licenseDirectory "RNNoise-COPYING.txt") -Force
Copy-Item -LiteralPath (Join-Path $rnnoiseRoot "AUTHORS") -Destination (Join-Path $licenseDirectory "RNNoise-AUTHORS.txt") -Force
Copy-Item -LiteralPath (Join-Path $upstreamRoot "third_party\licenses\Apache-2.0.txt") -Destination (Join-Path $licenseDirectory "DPDFNet-Apache-2.0.txt") -Force
Copy-Item -LiteralPath (Join-Path $repoRoot "third_party\licenses\AUDIO-STRETCH-MIT.txt") -Destination (Join-Path $licenseDirectory "audio-stretch-MIT.txt") -Force
Copy-Item -LiteralPath (Join-Path $repoRoot "third_party\licenses\AUDIO-STRETCH-NOTICE.md") -Destination (Join-Path $licenseDirectory "audio-stretch-NOTICE.md") -Force

$modelHash = Get-Sha256 $modelPath
$ortHash = Get-Sha256 (Join-Path $bundleRoot "onnxruntime.dll")
$manifest = @(
    "LISERDI Voice portable runtime assets",
    "DPDFNet model: $modelName.onnx",
    "DPDFNet SHA-256: $modelHash",
    "ONNX Runtime: Microsoft.ML.OnnxRuntime $ortVersion (CPU)",
    "onnxruntime.dll SHA-256: $ortHash",
    "Vidar source revision: 615e5b97667a754d8409c70191c0d460f3a4457f",
    "Runtime network access: not used by the application to load these files."
)
Set-Content -LiteralPath (Join-Path $bundleRoot "RUNTIME-MANIFEST.txt") -Value $manifest -Encoding utf8

$portableReadme = @(
    "LISERDI Voice — portable Windows x64 build",
    "",
    "1. Extract the entire folder; do not separate the EXE, onnxruntime.dll or models folder.",
    "2. Start liserdi-voice.exe.",
    "3. In Discord, select CABLE Output (VB-Audio Virtual Cable) as the input device.",
    "4. In LISERDI Voice, press the main button. The app shows which denoiser actually started.",
    "",
    "DPDFNet Voice HD is the preferred model. RNNoise is shown explicitly if the app has to fall back.",
    "All voice processing is local on the CPU. The app does not need an NVIDIA GPU.",
    "VB-CABLE is not included; install it separately from https://vb-audio.com/Cable/.",
    "Keep onnxruntime.dll and the models folder beside the app as shown in this package."
)
Set-Content -LiteralPath (Join-Path $bundleRoot "READ-ME-FIRST.txt") -Value $portableReadme -Encoding utf8

Write-Host "[OK] Neural model, ONNX Runtime and required model/runtime licence texts are ready."
Write-Host "Bundle staging directory: $bundleRoot"
