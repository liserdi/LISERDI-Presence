$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$webhookUrl = $env:PRESENCE_FEEDBACK_WEBHOOK
if ([string]::IsNullOrWhiteSpace($webhookUrl)) {
    throw 'PRESENCE_FEEDBACK_WEBHOOK is not configured.'
}

$webhookUrl = $webhookUrl.Trim()
$uri = $null
$uriCreated = [Uri]::TryCreate($webhookUrl, [UriKind]::Absolute, [ref]$uri)
if (-not $uriCreated) {
    throw 'The configured feedback endpoint is not a valid absolute URI.'
}

if (
    $uri.Scheme -ne 'https' -or
    $uri.Host -ne 'discord.com' -or
    $uri.Port -ne 443 -or
    -not [string]::IsNullOrEmpty($uri.UserInfo) -or
    -not [string]::IsNullOrEmpty($uri.Query) -or
    -not [string]::IsNullOrEmpty($uri.Fragment) -or
    $uri.AbsolutePath -notmatch '^/api/webhooks/[0-9]+/[A-Za-z0-9._-]+$'
) {
    throw 'The configured feedback endpoint is not a valid Discord webhook URL.'
}

$plainBytes = [Text.Encoding]::UTF8.GetBytes($webhookUrl)
$mask = [byte[]]@(0x51, 0x2A, 0xC7, 0x93, 0x6D, 0xB4, 0x08)
$maskedBytes = [byte[]]::new($plainBytes.Length)

for ($index = 0; $index -lt $plainBytes.Length; $index++) {
    $maskedBytes[$index] = [byte]([int]$plainBytes[$index] -bxor [int]$mask[$index % $mask.Length])
}

$chunkSize = [int][Math]::Ceiling($maskedBytes.Length / 3.0)
$chunks = @()
for ($part = 0; $part -lt 3; $part++) {
    $start = $part * $chunkSize
    if ($start -ge $maskedBytes.Length) {
        $chunk = [byte[]]::new(0)
    }
    else {
        $length = [Math]::Min($chunkSize, $maskedBytes.Length - $start)
        $chunk = [byte[]]::new($length)
        [Array]::Copy($maskedBytes, $start, $chunk, 0, $length)
    }

    $chunks += ,$chunk
}

function Format-ByteArray([byte[]]$Bytes) {
    if ($Bytes.Length -eq 0) {
        return 'Array.Empty<byte>()'
    }

    $values = @($Bytes | ForEach-Object { '0x{0:X2}' -f $_ })
    return 'new byte[] { ' + ($values -join ', ') + ' }'
}

$source = @"
using System.Linq;
using System.Text;

namespace Liserdi.Presence.App;

internal static class FeedbackWebhookEndpoint
{
    private static readonly byte[] LocaleSampleA = $(Format-ByteArray $chunks[0]);
    private static readonly byte[] LocaleSampleB = $(Format-ByteArray $chunks[1]);
    private static readonly byte[] LocaleSampleC = $(Format-ByteArray $chunks[2]);
    private static readonly byte[] LocaleMask = $(Format-ByteArray $mask);

    internal static string? GetWebhookUrl()
    {
        var bytes = LocaleSampleA
            .Concat(LocaleSampleB)
            .Concat(LocaleSampleC)
            .ToArray();

        if (bytes.Length == 0) {
            return null;
        }

        for (var index = 0; index < bytes.Length; index++) {
            bytes[index] = (byte)(bytes[index] ^ LocaleMask[index % LocaleMask.Length]);
        }

        return Encoding.UTF8.GetString(bytes);
    }
}
"@

$repoRoot = Split-Path -Parent $PSScriptRoot
$generatedPath = Join-Path $repoRoot 'src/Liserdi.Presence.App/FeedbackWebhookEndpoint.cs'
[IO.File]::WriteAllText($generatedPath, $source, [Text.UTF8Encoding]::new($false))

Write-Host 'Feedback endpoint data prepared for this build.'
