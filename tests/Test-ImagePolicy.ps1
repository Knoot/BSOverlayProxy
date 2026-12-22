param(
    [string]$AssemblyPath = (Join-Path $PSScriptRoot '..\bin\Release\net48\BSOverlayProxy.dll')
)

$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
$type = $assembly.GetType('BSOverlayProxy.Core.Proxy.ImageProxy', $true)
$flags = [Reflection.BindingFlags]'Static,NonPublic'
$resolve = $type.GetMethod('TryResolve', $flags)
$signature = $type.GetMethod('MatchesSignature', $flags)

$allowed = @(
    'https://cdn.assets.beatleader.com/player.png',
    'https://cdn.scoresaber.com/player.png',
    'https://cfcdn.beatsaver.com/cover.jpg',
    'https://avatars.akamai.steamstatic.com/player.jpg'
)

$denied = @(
    'http://cdn.assets.beatleader.com/player.png',
    'https://cdn.assets.beatleader.com:444/player.png',
    'https://cdn.assets.beatleader.com.evil.example/player.png',
    'https://cdn.assets.beatleader.com@evil.example/player.png',
    'https://user@cdn.assets.beatleader.com/player.png',
    'https://127.0.0.1/player.png',
    'https://[::1]/player.png',
    'https://cdn.assets.beatleader.com/player.png#fragment',
    'https://evil.example/player.png'
)

foreach ($url in $allowed) {
    if (!$resolve.Invoke($null, [object[]]@($url, $null))) {
        throw "Allowed URL rejected: $url"
    }
}

foreach ($url in $denied) {
    if ($resolve.Invoke($null, [object[]]@($url, $null))) {
        throw "Disallowed URL accepted: $url"
    }
}

$png = [byte[]](137, 80, 78, 71, 13, 10, 26, 10)
$jpeg = [byte[]](255, 216, 255, 224)
$gif = [Text.Encoding]::ASCII.GetBytes('GIF89a')
$webp = [Text.Encoding]::ASCII.GetBytes('RIFF1234WEBP')
$html = [Text.Encoding]::ASCII.GetBytes('<html>')

foreach ($entry in @(@('image/png', $png), @('image/jpeg', $jpeg), @('image/gif', $gif), @('image/webp', $webp))) {
    if (!$signature.Invoke($null, [object[]]@($entry[0], $entry[1]))) {
        throw "Valid $($entry[0]) signature rejected"
    }
    if ($signature.Invoke($null, [object[]]@($entry[0], $html))) {
        throw "HTML accepted as $($entry[0])"
    }
}

if ($signature.Invoke($null, [object[]]@('image/svg+xml', $png))) {
    throw 'SVG accepted'
}
if ($signature.Invoke($null, [object[]]@('image/png', $jpeg))) {
    throw 'Mismatched MIME type accepted'
}

Write-Output 'PASS: image URL and MIME policies'
