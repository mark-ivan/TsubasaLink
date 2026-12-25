# TsubasaLink

Windows client for the [tsubasa](https://github.com/AFK-in-RL/tsubasa) tunnel: paste a `tsubasa://` link, connect, done. Wraps the official `yamabiko` core — no compilation, no extra setup.

## Server (Linux VPS, root)

Install:

```bash
sudo bash <(curl -sSL https://raw.githubusercontent.com/mark-ivan/TsubasaLink/main/server/deploy-tsubasa.sh)
```

Uninstall:

```bash
sudo systemctl disable --now tsubasa-tun && sudo rm -f /etc/systemd/system/tsubasa-tun.service && sudo rm -rf /etc/tsubasa /usr/local/bin/tsubasa-tun && sudo systemctl daemon-reload
```

Options: `--peers 3` (one link per client) · `--port 15300-15307` (client auto-picks the best flows) · `--faketcp` (server also listens fake-TCP, for links that scrub UDP) · `--look-site www.bing.com` (QUIC disguise) · `--password '...'` (auto-generated if omitted)

The script installs the official core, enables a systemd service, and prints your `tsubasa://` link. Open UDP 15300 in your cloud security list and firewall, then hand the link to the client.

## Client (Windows)

1. Download the Windows build from **[Releases](https://github.com/mark-ivan/TsubasaLink/releases)**, unzip, run `TsubasaLink.exe` — a tray icon appears.
2. Tray → **Import Nodes…** → paste the link → **Import Links** → **Connect** (TUN mode asks for admin once).
3. Done. Switch nodes via tray → **Nodes**; everything else lives in **Settings…**.

| Mode | Note |
|---|---|
| TUN Global (default) | All traffic through the tunnel |
| SOCKS5/HTTP | No admin; point apps at `127.0.0.1:1080` |

## Link format

```
tsubasa://PASSWORD@HOST:PORT?transport=udp|tcp|faketcp|faketcp-auto&obfs=none|tls&sni=SITE&look=quic|tls&via=RELAY&ip=10.9.0.2/24#NAME
```

## Build

```bash
dotnet publish src/TsubasaLink/TsubasaLink.csproj -c Release -r win-x64 --self-contained true -o publish/win64
```

Requires the .NET 8 SDK. The bundled core (`payload/`) is the official yamabiko release, SHA256-verified.

## License

PolyForm Noncommercial 1.0.0 (both this app and the bundled core) — free for noncommercial use; commercial use requires a separate license from the upstream author. The tsubasa handshake is upstream-designed and not third-party audited; treat it as a private-link transport. WinDivert 2.2.2 (LGPL-3.0, `core\WinDivert-LICENSE`) is bundled unmodified for fake-TCP fallback.
