# BSOverlayProxy

A small Beat Saber mod that exposes only an allowlisted loopback HTTP proxy for browser overlays.

## Endpoint

`GET http://127.0.0.1:29470/BSOverlayProxy/v1/proxy?url={percent-encoded HTTPS URL}`

The port defaults to `29470` and can be changed from the BS Overlay Proxy tile in the Mods menu. Press **Save** to restart the listener on the new port and persist it.

Allowed upstream hosts:

- `api.beatleader.com`
- `api.beatleader.xyz`
- `scoresaber.com`
- `api.beatsaver.com`

All other schemes, hosts, non-default ports, credentials and URL fragments are rejected. Responses support browser CORS and Private Network Access preflight. Successful responses are cached; concurrent identical requests are combined; stale cached data may be returned during temporary transport failures. HTTP error responses from upstream, including `401`, `403`, `429` and `5xx`, are passed through without caching.

The proxy performs anonymous requests. Authenticated endpoints such as BeatLeader `/user` cannot use a cookie belonging to the `beatleader.com` domain when called through `127.0.0.1`; use a public API endpoint unless explicit proxy authentication support is added.

Port `29470` is separate from the BSDataPuller WebSocket port `2946`, so the proxy can run alongside existing data-provider mods.

## Image endpoint

`GET http://127.0.0.1:29470/BSOverlayProxy/v1/image?url={percent-encoded HTTPS URL}`

The image endpoint accepts only explicitly allowlisted CDN hosts for BeatLeader, ScoreSaber, BeatSaver and Steam avatars. PNG, JPEG, WebP and GIF are returned as binary data after checking their content type and signature. Redirect destinations are checked against the same allowlist (up to three redirects); cookies and default credentials are disabled. The image limit is 5 MiB, the download timeout is 10 seconds, and at most two concurrent image downloads and 60 upstream image downloads per minute are admitted. Images are cached for 15 minutes with a 24 MiB / 64-entry limit. All requests must use a loopback Host header. Public API samples on 2026-12-22 returned image URLs at cdn.assets.beatleader.com, cdn.scoresaber.com and cfcdn.beatsaver.com; the endpoint also supports the other explicitly listed CDN hostnames (see ImageProxy.cs). An isolated HTTP-server check on the same date returned 200 for all three observed CDN hosts with byte-for-byte SHA-256 equality to the upstream images. The existing JSON route returned valid data; forbidden destinations and an unrecognized Host header were rejected. OBS and in-game acceptance remain separate checks.

Configure the overlay's existing proxy prefix with the JSON endpoint followed by `?url=`. The overlay can derive the image endpoint from that prefix.

## Offline image policy check

After building, run `pwsh -NoProfile -File tests/Test-ImagePolicy.ps1` from the repository root. It checks accepted and rejected URLs and image signatures without contacting a remote service.

## Building

Supported build targets: Beat Saber 1.40.8 (default) and 1.44.1. To build for 1.44.1 with its own manifest and output directory:

```powershell
dotnet build -c Release -p:TargetGameVersion=1.44.1 -p:BeatSaberDir="X:\BSManager\BSInstances\1.44.1" -p:DisableCopyToGame=true
```

The resulting DLL is `bin/Release/1.44.1/net48/BSOverlayProxy.dll`.

Requirements:

- .NET SDK with .NET Framework 4.8 build support;
- a modded Beat Saber installation containing BSIPA and `Libs/websocket-sharp.dll`.

Create the local build configuration from the example:

```powershell
Copy-Item Directory.Build.props.example Directory.Build.props
```

Open `Directory.Build.props` and replace `PATH_TO_BEAT_SABER` with the absolute path to the game directory.

`Directory.Build.props` is ignored by Git and must not be committed.

Build the release version from the repository root:

```powershell
dotnet build BSOverlayProxy.csproj --configuration Release
```

The build outputs are written to:

- `bin/Release/net48/BSOverlayProxy.dll` — plugin assembly;
- `bin/Release/net48/zip/` — installation archive.

By default, BeatSaberModdingTools also copies the plugin DLL and PDB to `<BeatSaberDir>/Plugins`. Close Beat Saber before rebuilding so the running game does not keep the old assembly loaded. To build without installing into the game directory, run:

```powershell
dotnet build BSOverlayProxy.csproj --configuration Release -p:DisableCopyToGame=true
```
