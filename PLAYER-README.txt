HEX CLASH
=========

Run HexClash.exe. No installation needed (Windows 10/11, 64-bit).
Keep the .dll files in the same folder as the .exe.

HOW TO PLAY
  Click one of your pieces, then a highlighted cell:
    Green (1 step away): GROW - a copy of your piece appears there.
    Amber (2 steps away): JUMP - your piece moves there.
  Enemy pieces touching the cell you land on switch to your colour.
  If a player can't move, the other player takes every empty cell.
  Most cells when the board is full wins.

CONTROLS
  Mouse, keyboard (arrows + Enter / Esc) or a gamepad (d-pad + A / B / Start).
  F11 or Alt+Enter: fullscreen.   Ctrl+Z: undo (offline games).

PLAYING ONLINE (free, peer-to-peer)
  One player chooses Online > Host a Game, the other chooses Join a Game
  and types the address the host's screen shows.

  * The first time you host, Windows may ask whether to allow Hex Clash
    through the firewall. Click "Allow" (Private networks is enough for LAN;
    tick Public too if you're on a public network).
  * Same house / same Wi-Fi: use the LAN address.
  * Over the internet: most home routers let the game open its port
    automatically and the host screen then shows an Internet address.
    If it says automatic setup failed, either forward UDP port 27960 to the
    host's PC in the router settings, or have both players install a free
    virtual-LAN app such as ZeroTier or Tailscale and use the LAN address.

Settings are saved in %AppData%\HexClash\settings.json.
