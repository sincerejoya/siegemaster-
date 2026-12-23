# SiegeMaster

SiegeMaster is a lightweight Live Match tracker for Rainbow Six Siege on PC. It is meant for personal, non-commercial use and for running beside OBS: a normal window and a separate scoreboard window you can capture in a scene. It does not draw inside the game.

Version 0.2.12.

## What it shows

- The current 5v5 Live Match roster, with Ranked 3.0 emblems, K/D, and matches
- Lifetime or This Match stats, plus a Lightweight table
- A local cache so repeat lookups stay on this PC
- An Alt+X scoreboard window, and a hold key for the in-game scoreboard capture
- Tactical Glass layout with color presets, custom hue, and a 25–100% background opacity slider
- Click the SiegeMaster logo for Current Season Stats; Live Match opens when a scan populates
- Mode-specific Matches, WR, KD, KPM, and HS% while Flex, Solo, and Max stay Ranked
- A bell for updates, this-season RP adjustments, and recent banned players from the last 2 days

Detection stays passive: a MatchReplay folder watch, Ubisoft presence, and a one-shot Tab OCR scan. Left-clicking a player name does nothing. Right-click for stats.cc, reputation.gg, and local emoji reactions.

Sign in to Ubisoft Connect in Settings. That is the primary source for batched Live Match lookups. An Arenyze API key is optional. On Windows those secrets are stored with DPAPI for the current user. The password is not saved.

## Run it

```bash
dotnet run --project src/SiegeSlim/SiegeSlim.csproj -f net8.0
```

A portable Windows build. That target includes Windows OCR for the scoreboard. The plain `net8.0` build keeps paste as the fallback.

```bash
dotnet publish src/SiegeSlim/SiegeSlim.csproj -c Release -f net8.0-windows10.0.19041.0 -r win-x64 --self-contained true -o publish \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The portable exe does not receive delta updates. Install `Setup.exe` from a GitHub release for those.

## Releases

Updates are published to [github.com/sincerejoya/siegemaster-](https://github.com/sincerejoya/siegemaster-).

Versions are semantic. 0.2.12 is the current build.

- A tag `v1.2.3` publishes the stable channel.
- A tag `v1.2.3-beta.1` publishes the beta channel and marks the GitHub release as a pre-release.

Pushing the tag runs `.github/workflows/release.yml`. The workflow builds a self-contained `win-x64` app, packs it with Velopack (`vpk` 1.2.161), and uploads the installer, the full package, and a delta when an older release exists on the same channel. The first release on a channel is a full installer only.

The pack bakes `sincerejoya/siegemaster-` into the exe, so the installed app checks that repository. Settings can override the owner/name or the feed URL, and can switch between stable and beta. Check for updates shows the current version, the latest version, and the release notes. Update & restart downloads and applies the package immediately, including while Siege is open. A check runs on every launch, then at most every four hours while the app stays open. Auto-apply on startup is off, so a package is not installed until you ask.

### Publishing a release

1. The GitHub repository is [sincerejoya/siegemaster-](https://github.com/sincerejoya/siegemaster-). Actions needs permission to write contents. The workflow requests `contents: write`.
2. A public repository lets installs check for updates with no token. If the repository is private, paste a fine-grained personal access token with read access to contents into Settings. It is stored with DPAPI and is not written into the repo. The Actions token that publishes the release stays in GitHub.
3. Tag the commit and push the tag: `git tag v0.2.12 && git push origin v0.2.12`.
4. When the workflow finishes, download `Setup.exe` from the GitHub release and install that. Later tags on the same channel produce a delta.

A local `dotnet run` is not an installed copy. Update & restart stays off until the app was installed by `Setup.exe`.
