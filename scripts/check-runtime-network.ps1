$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$sourceRoot = Join-Path $repoRoot "src"
$manifestPath = Join-Path $repoRoot "Cargo.toml"

if (-not (Test-Path -LiteralPath $sourceRoot)) {
    throw "Runtime source directory not found: $sourceRoot"
}
if (-not (Test-Path -LiteralPath $manifestPath)) {
    throw "Cargo.toml not found: $manifestPath"
}

# This only guards application-owned runtime source. It does not prove that
# transitive dependencies never open sockets; the binary still needs a
# separate Windows network-traffic audit before release.
$forbiddenSourcePatterns = @(
    '\breqwest::',
    '\bureq::',
    '\bhyper::Client\b',
    '\bTcpStream\b',
    '\bTcpListener\b',
    '\bUdpSocket\b',
    '\bstd::net\b',
    '\btokio::net\b',
    '\bcurl::',
    '\bisahc::',
    '\bsurf::'
)

$sourceFiles = Get-ChildItem -LiteralPath $sourceRoot -Recurse -File -Filter "*.rs"
$sourceHits = @($sourceFiles | Select-String -Pattern $forbiddenSourcePatterns)

if ($sourceHits.Count -gt 0) {
    $sourceHits | ForEach-Object {
        Write-Host ("{0}:{1}: {2}" -f $_.Path, $_.LineNumber, $_.Line.Trim())
    }
    throw "A direct networking API was found in application runtime source."
}

$forbiddenDependencyPattern = '^\s*(reqwest|ureq|hyper|isahc|surf|curl)\s*='
$dependencyHits = @(Select-String -LiteralPath $manifestPath -Pattern $forbiddenDependencyPattern)

if ($dependencyHits.Count -gt 0) {
    $dependencyHits | ForEach-Object { Write-Host $_.Line.Trim() }
    throw "A direct HTTP/network client dependency was found in Cargo.toml."
}

Write-Host "Runtime network source guard passed."
