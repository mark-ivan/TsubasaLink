#!/usr/bin/env bash
# ============================================================================
# deploy-tsubasa.sh — Tsubasa 服务端一键部署（Linux VPS，root）
#
# 在一台海外 Linux VPS 上部署官方 tsubasa-tun 内核（systemd 服务），
# 并打印可直接导入 TsubasaLink（yamabiko）客户端的 tsubasa:// 链接。
#
# 用法:
#   ./deploy-tsubasa.sh                              # 单用户，默认端口 15300
#   ./deploy-tsubasa.sh --port 15300-15307           # 端口范围（客户端自动选丢包最少流）
#   ./deploy-tsubasa.sh --peers 3                    # 3 个独立客户端（各自密码+隧道地址）
#   ./deploy-tsubasa.sh --password '长随机密码'       # 不给则自动生成
#   ./deploy-tsubasa.sh --look-site www.bing.com     # 服务器对外伪装成该站的 QUIC（可选）
#   ./deploy-tsubasa.sh --version 310.34             # 固定版本（默认取最新）
#
# 产出:
#   /usr/local/bin/tsubasa-tun                       官方内核（SHA256 校验）
#   /etc/tsubasa/tun.env   peers.toml                服务配置（600 权限）
#   systemd: tsubasa-tun.service                     开机自启
#   tsubasa://…                                      打印到终端，粘进客户端即可用
# ============================================================================
show_help() {
  cat <<'HELP'
deploy-tsubasa.sh — Tsubasa 服务端一键部署（Linux VPS，root）

用法:
  sudo bash deploy-tsubasa.sh                  # 单用户，默认端口 15300，密码自动生成
  sudo bash deploy-tsubasa.sh --port 15300-15307   # 端口范围：客户端自动选丢包最少的流
  sudo bash deploy-tsubasa.sh --peers 3        # 3 个独立客户端（各自密码+隧道地址）
  sudo bash deploy-tsubasa.sh --password '长随机密码'
  sudo bash deploy-tsubasa.sh --look-site www.bing.com   # 对外伪装成访问该站的 QUIC
  sudo bash deploy-tsubasa.sh --version 310.34 # 固定版本（默认自动取最新）
  sudo bash deploy-tsubasa.sh --faketcp       # 服务端同时监听 UDP + fake-TCP

参数:
  --port PORT        UDP 监听端口，单端口如 15300，或范围如 15300-15307
  --password PW      服务端密码（不给则自动生成，保存在 /etc/tsubasa/tun.env）
  --peers N          生成 N 个独立客户端（1-64），各自密码与隧道地址
  --look-site SITE   服务器对外呈现为 Chrome 访问 SITE 的 QUIC 流量
  --version VER      指定 tsubasa 内核版本
  --faketcp          服务端 -transport auto：同时监听 UDP 和 fake-TCP

产出:
  /usr/local/bin/tsubasa-tun        官方内核（SHA256 校验）
  /etc/tsubasa/tun.env             密码与启动参数（600 权限）
  systemd: tsubasa-tun.service      开机自启
  终端打印 tsubasa://… 链接         粘贴进 TsubasaLink / yamabiko 客户端即用
HELP
}

set -euo pipefail

PORT="15300"
PASSWORD=""
PEERS=0
LOOK_SITE=""
FAKETCP=0
VERSION="$(curl -fsS --max-time 30 https://api.github.com/repos/AFK-in-RL/tsubasa/releases/latest | grep -o '"tag_name": *"[^"]*"' | head -1 | cut -d'"' -f4 | sed 's/^v//')"
TUN_NET="10.9.0.1/24"

while [ $# -gt 0 ]; do
  case "$1" in
    --port)      PORT="${2:?}"; shift 2 ;;
    --password)  PASSWORD="${2:?}"; shift 2 ;;
    --peers)     PEERS="${2:?}"; shift 2 ;;
    --look-site) LOOK_SITE="${2:?}"; shift 2 ;;
    --faketcp)    FAKETCP=1; shift ;;
    --version)   VERSION="${2:?}"; shift 2 ;;
    -h|--help)   show_help; exit 0 ;;
    *) echo "未知参数 $1（--help 看用法）" >&2; exit 2 ;;
  esac
done

[ "$(id -u)" -eq 0 ] || { echo "请以 root 运行（sudo）" >&2; exit 1; }
command -v curl >/dev/null || { echo "需要 curl" >&2; exit 1; }
[ -n "$VERSION" ] || { echo "无法获取最新版本号（可用 --version 310.34 固定）" >&2; exit 1; }

[ -n "$PASSWORD" ] || PASSWORD="$(openssl rand -base64 24 2>/dev/null || head -c 24 /dev/urandom | base64 | tr -d '\n')"

echo "── tsubasa $VERSION → $(uname -m) ─────────────────────────────"

ARCH="$(uname -m)"; case "$ARCH" in x86_64) ARCH=amd64 ;; aarch64) ARCH=arm64 ;; *) echo "不支持的架构 $ARCH" >&2; exit 1 ;; esac
TARBALL="tsubasa-$VERSION-linux-$ARCH.tar.gz"
URL_BASE="https://github.com/AFK-in-RL/tsubasa/releases/download/v$VERSION"

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
echo "下载 $TARBALL …"
curl -fSL --retry 3 -o "$TMP/$TARBALL" "$URL_BASE/$TARBALL"
curl -fsSL --retry 3 -o "$TMP/SHA256SUMS" "$URL_BASE/SHA256SUMS-$VERSION"
WANT="$(grep "linux-$ARCH" "$TMP/SHA256SUMS" | head -1 | cut -d' ' -f1)"
GOT="$(sha256sum "$TMP/$TARBALL" | cut -d' ' -f1)"
[ "$WANT" = "$GOT" ] || { echo "SHA256 校验失败（want=$WANT got=$GOT）" >&2; exit 1; }
echo "SHA256 校验通过 ✓"

tar -xzf "$TMP/$TARBALL" -C "$TMP"
BIN="$(find "$TMP" -type f -name tsubasa-tun | head -1)"
[ -n "$BIN" ] || { echo "包里没有 tsubasa-tun" >&2; exit 1; }
install -m 755 "$BIN" /usr/local/bin/tsubasa-tun
/usr/local/bin/tsubasa-tun -version

# ── 服务配置 ────────────────────────────────────────────────────────────────
mkdir -p /etc/tsubasa

FLAGS="-mode server -listen :$PORT -tun-addr $TUN_NET -gateway -fec -obfs -streams"
LINK_EXTRA=""

# --faketcp: 服务端 -transport auto = 同时监听 UDP + fake-TCP（供 UDP 被丢弃的线路使用）
if [ "$FAKETCP" = "1" ]; then
  FLAGS="$FLAGS -transport auto"
fi

if [ "$PEERS" -gt 0 ]; then
  [ "$PEERS" -le 64 ] || { echo "peers 上限 64" >&2; exit 1; }
  PEERS_FILE=/etc/tsubasa/peers.toml
  : > "$PEERS_FILE"
  chmod 600 "$PEERS_FILE"
  for i in $(seq 1 "$PEERS"); do
    PIP="10.9.0.$((i + 1))"
    PPW="$(openssl rand -base64 24 2>/dev/null || head -c 24 /dev/urandom | base64 | tr -d '\n')"
    printf '[client-%s]\npassword = "%s"\nips = ["%s"]\n\n' "$i" "$PPW" "$PIP" >> "$PEERS_FILE"
  done
  FLAGS="$FLAGS -multi -peers $PEERS_FILE"
  echo "已生成 $PEERS 个独立客户端（/etc/tsubasa/peers.toml，600 权限）"
fi

if [ -n "$LOOK_SITE" ]; then
  FLAGS="$FLAGS -look quic -look-site $LOOK_SITE"
fi

umask 077
cat > /etc/tsubasa/tun.env <<EOF
# 由 deploy-tsubasa.sh 生成（$(date '+%F %T')）
TSUBASA_PASSWORD=$PASSWORD
TSUBASA_FLAGS=$FLAGS
EOF
chmod 600 /etc/tsubasa/tun.env
umask 022
echo "服务配置已写入 /etc/tsubasa/tun.env"

# ── systemd 单元（内容对齐上游 tsubasa/deploy/systemd/tsubasa-tun.service）──
cat > /etc/systemd/system/tsubasa-tun.service <<'EOF'
# tsubasa-tun — full-IP VPN (TCP/UDP/ICMP over the tsubasa wire), Linux only.
# 内容对齐上游 AFK-in-RL/tsubasa deploy/systemd/tsubasa-tun.service
[Unit]
Description=tsubasa TUN VPN (full-IP over size-window-dodging transport)
Documentation=https://github.com/AFK-in-RL/tsubasa
After=network-online.target
Wants=network-online.target

[Service]
Type=exec
EnvironmentFile=/etc/tsubasa/tun.env
ExecStart=/usr/local/bin/tsubasa-tun $TSUBASA_FLAGS
Restart=on-failure
RestartSec=5s
KillSignal=SIGTERM
TimeoutStopSec=20s
LimitNOFILE=1048576

AmbientCapabilities=CAP_NET_ADMIN CAP_NET_RAW
CapabilityBoundingSet=CAP_NET_ADMIN CAP_NET_RAW
DeviceAllow=/dev/net/tun rw
NoNewPrivileges=yes
# NOTE: no RestrictAddressFamilies here on purpose — the TUN/gateway code
# needs AF_NETLINK to configure the adapter (an earlier revision shipped
# AF_INET AF_INET6 only, which made "ip addr add" fail with
# "Cannot open netlink socket" and crash-looped the service).
ProtectHome=yes
ProtectControlGroups=yes
RestrictNamespaces=yes
LockPersonality=yes

[Install]
WantedBy=multi-user.target
EOF

systemctl daemon-reload
systemctl enable --now tsubasa-tun
sleep 2
systemctl --no-pager -l status tsubasa-tun | head -8 || true

# ── 防火墙提示 ──────────────────────────────────────────────────────────────
echo
echo "── 防火墙：确保 UDP 端口 $PORT 开放 ─────────────────────────"
if command -v ufw >/dev/null; then
  echo "  ufw allow ${PORT%%-*}/udp"
elif command -v firewall-cmd >/dev/null; then
  echo "  firewall-cmd --permanent --add-port=${PORT%%-*}/udp && firewall-cmd --reload"
elif command -v iptables >/dev/null; then
  echo "  iptables -I INPUT -p udp --dport ${PORT%%-*} -j ACCEPT"
fi

# ── 打印客户端链接（官方 -link 生成器）────────────────────────────────────
PUB_IP="$(curl -fsS --max-time 10 https://api.ipify.org 2>/dev/null || hostname -I | awk '{print $1}')"
if [ "$PORT" != "15300" ] && [[ "$PORT" != *-* ]]; then
  LINK_AT="$PUB_IP:$PORT"
else
  LINK_AT="$PUB_IP"
fi

echo
echo "════════════════════════════════════════════════════════════════"
echo " 以下 tsubasa:// 链接粘贴进 TsubasaLink / yamabiko 即可用："
echo "════════════════════════════════════════════════════════════════"
# -link 只读配置打印链接，不实际启停服务；需要与运行中一致的设置
set +e
TSUBASA_PASSWORD="$PASSWORD" /usr/local/bin/tsubasa-tun $FLAGS -link "$LINK_AT"
RC=$?
set -e
if [ $RC -ne 0 ]; then
  echo "（-link 自动生成失败，可手工构造；需要: 地址 $LINK_AT + 密码 + obfs=on + fec=on）" >&2
fi
echo "════════════════════════════════════════════════════════════════"
echo "服务端密码保存在 /etc/tsubasa/tun.env（600 权限）"
echo "客户端导入后：TUN 模式点“连接”（UAC 一次），或 SOCKS 模式免提权"
