# Hex Clash

A free hex-grid territory game for **Windows and Linux**, written in C# with MonoGame (.NET 8).
Play against the computer, with a friend on one PC, or online peer-to-peer (Windows and Linux players can play each other).

**Download:** [latest release](https://github.com/Minesotan/hex-clash/releases/latest).
Windows: extract the zip and run `HexClash.exe`. Linux: extract the tar.gz and run `./HexClash`
(needs OpenGL drivers, which every desktop distro ships; in WSL or a minimal install, add Mesa: `sudo apt install libgl1 libgl1-mesa-dri`).

> "Hex Clash" is a working title. Rename it in one place: `HexGame.Title` in `src/HexClash/HexGame.cs`
> (plus `Product` in `src/HexClash/HexClash.csproj`).

## Run from source

```
dotnet run --project src/HexClash
```

## Build the release packages

```
powershell -ExecutionPolicy Bypass -File build-release.ps1
```

Produces `dist/HexClash-win64.zip` and `dist/HexClash-linux-x64.tar.gz` (self-contained, nothing for players to
install), each with the README, LICENSE, NOTICE and third-party notices. The Linux tarball is created through WSL
when available so the executable bit is preserved. The SDL2 and OpenAL libraries stay as separate files on purpose
(OpenAL Soft is LGPL and must remain replaceable).

## Rules

- 58-cell hexagonal board (radius 4, three holes in the middle); each side starts on three alternating corners.
- **Grow** to a cell 1 step away (adds a piece) or **jump** to a cell 2 steps away (moves the piece).
- Enemy pieces touching the landing cell flip to your colour.
- If a player has no legal move, the opponent claims all empty cells. Most cells wins.

## Online multiplayer

Direct peer-to-peer over UDP ([LiteNetLib](https://github.com/RevenantX/LiteNetLib)), no servers or accounts.

- The host listens on UDP **27960** and asks the router to forward it automatically via UPnP/NAT-PMP
  ([Mono.Nat](https://github.com/alanmcgovern/Mono.Nat)), then shows the public address to share.
- If the router refuses, the host forwards the port manually, or both players use a virtual LAN (ZeroTier, Tailscale).
- Both peers run the full rules engine and validate every move; a protocol version handshake rejects mismatched builds.
- Rematches swap who moves first.

## Project layout

| Path | Purpose |
|------|---------|
| `src/HexClash.Core/` | Engine-independent logic: `Board`, `Match`, `Ai`, `SfxSynth` (procedural audio), `Net/` (protocol, sessions, UPnP) |
| `src/HexClash/` | MonoGame app: `HexGame`, `Screens/` (menus, lobby, game), `Gfx/` (procedural textures, fonts), `Audio/`, `Input/`, `UI/` |
| `legacy/winforms/` | The original WinForms prototype (not built) |

All artwork and sound are generated in code at startup; the only bundled asset is the Rajdhani font (OFL).

## Developer switches

| Environment variable | Effect |
|---|---|
| `HEXCLASH_DEBUG=computer\|local\|online\|howto\|settings\|host\|join:ADDRESS` | Open that screen directly |
| `HEXCLASH_AUTOPLAY=1` | In online games the local side plays itself and accepts rematches (network soak test) |
| `HEXCLASH_LOG=path` | Append every move/result to a file (compare two peers' logs) |
| `HEXCLASH_SCREENSHOT=path.png` | Save the rendered frame ~3 s after start (verifies rendering on Linux/VMs) |
| `HEXCLASH_NO_MSAA=1` | Start without anti-aliasing (the game also falls back automatically if the driver lacks it) |

Example two-instance test on one PC: start one copy with `HEXCLASH_DEBUG=host`, another with `HEXCLASH_DEBUG=join:127.0.0.1`.

## License & credit

Licensed under the [Apache License 2.0](LICENSE). You are free to use, modify and redistribute Hex Clash,
provided you credit Rod Morabito as the original author, link back to this repository, and keep the
[NOTICE](NOTICE) file with any redistribution. Third-party components keep their own licenses: see
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) (the Rajdhani font is SIL OFL 1.1, OpenAL Soft is LGPL).
