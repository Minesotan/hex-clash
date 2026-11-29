# Hex Clash

A free hex-grid territory game for Windows, written in C# with MonoGame (.NET 8).
Play against the computer, with a friend on one PC, or online peer-to-peer.

> "Hex Clash" is a working title. Rename it in one place: `HexGame.Title` in `src/HexClash/HexGame.cs`
> (plus `Product` in `src/HexClash/HexClash.csproj`).

## Run from source

```
dotnet run --project src/HexClash
```

## Build the release zip

```
dotnet publish src/HexClash/HexClash.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/HexClash
```

Then copy `PLAYER-README.txt` (as `README.txt`), `THIRD-PARTY-NOTICES.txt` and `src/HexClash/Assets/Fonts/OFL.txt`
into `dist/HexClash` and zip the folder. Players need nothing installed. `openal.dll` and `SDL2.dll` stay as
separate files on purpose (OpenAL Soft is LGPL and must remain replaceable).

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

Example two-instance test on one PC: start one copy with `HEXCLASH_DEBUG=host`, another with `HEXCLASH_DEBUG=join:127.0.0.1`.
