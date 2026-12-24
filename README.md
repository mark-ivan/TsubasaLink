# TsubasaLink（翼链）

**导入 `tsubasa://` 链接即用的 Windows 客户端**：服务端部署 [tsubasa](https://github.com/AFK-in-RL/tsubasa)（新一代 UDP 隧道协议）后生成链接，客户端粘贴导入、一键连接——不需要手工配置，也不需要编译任何内核。

- 产品形态：Windows 托盘应用（C# / WinForms / .NET 8）+ 捆绑的官方内核（`yamabiko.exe` 310.34）
- 路线：**外壳包装官方内核**（非协议自研）——零协议风险，蹭官方升级
- 双模式：**TUN 全局**（默认，UAC 一次提权，内置国内直连分流）/**SOCKS5/HTTP 本地代理**（免提权）

## 部署与首次连接（完整流程）

### 第一步：VPS 部署服务端（约 5 分钟）

**方式 A：一键命令**（脚本已托管在 GitHub，推荐）

```bash
sudo bash <(curl -sSL https://raw.githubusercontent.com/mark-ivan/TsubasaLink/main/server/deploy-tsubasa.sh)
```

带参数的一键命令（多客户端 / 端口范围 / QUIC 伪装）：

```bash
sudo bash <(curl -sSL https://raw.githubusercontent.com/mark-ivan/TsubasaLink/main/server/deploy-tsubasa.sh) --peers 3
sudo bash <(curl -sSL https://raw.githubusercontent.com/mark-ivan/TsubasaLink/main/server/deploy-tsubasa.sh) --port 15300-15307
sudo bash <(curl -sSL https://raw.githubusercontent.com/mark-ivan/TsubasaLink/main/server/deploy-tsubasa.sh) --look-site www.bing.com
```

**方式 B：手动上传**

```bash
# 本机（PowerShell 或 Git Bash）上传
scp server\deploy-tsubasa.sh root@你的VPS-IP:/root/

# 登录 VPS 执行
ssh root@你的VPS-IP
sudo bash deploy-tsubasa.sh
```

脚本依次完成：下载官方内核（SHA256 校验）→ 写入 `/etc/tsubasa/` 配置 → 安装 systemd 服务并自启 → 打印防火墙放行提示，最后在 `════` 分隔线之间输出：

```
══════════════════════════════════════════════════
 以下 tsubasa:// 链接粘贴进 TsubasaLink / yamabiko 即可用：
══════════════════════════════════════════════════
tsubasa://xxxxxxxx@1.2.3.4:15300?obfs=tls&ip=10.9.0.2%2F24#1.2.3.4
```

**复制整行 `tsubasa://…`**。用 `--peers N` 部署时每个客户端各打印一条，行格式为 `名字  tsubasa://…`——整段粘贴也没关系，客户端会自动提取链接；把对应那行发给对应的人。

注意三件事：
- 按脚本尾部的提示放行 UDP 端口（ufw / firewalld / iptables 三选一执行），否则客户端连不上
- 密码保存在 `/etc/tsubasa/tun.env`（600 权限）；**重新运行脚本时带上 `--password`**，否则会生成新密码
- 确认服务在跑：`systemctl status tsubasa-tun`

### 第二步：Windows 导入连接（约 1 分钟）

1. 双击 `TsubasaLink\publish\win64\TsubasaLink.exe`——托盘图标出现（首次运行无弹窗，SmartScreen 拦截时点"更多信息→仍要运行"）
2. 右键托盘 → **导入节点…** → 粘贴链接 → **导入链接** → 询问"是否立即连接？"点 **是**
3. TUN 模式弹出 UAC——点 **是**（创建虚拟网卡、写入路由必须提权；不想提权见下文 SOCKS 模式）
4. 数秒内托盘悬停显示 `TsubasaLink · 节点名 · XXms`，主面板出现 延迟/丢包/带宽/上下行流量/FEC 修复包数——即连接成功

此时直接用浏览器上网即可：全部流量走 VPS，国内地址按内置规则自动直连、互不影响。

### 第三步：验证隧道真的在工作

- 在国外 IP 查询站看出口 IP——应显示 VPS 的 IP，而不是你家的宽带 IP
- 主面板 **测速** 按钮探测各节点 RTT；托盘悬停实时显示延迟与丢包
- 对比开/关隧道下国际线路的实际速度（弱网下 FEC + 多路径是 tsubasa 的强项）
- 出问题时：Windows 看 `%APPDATA%\TsubasaLink\logs\core.log`，VPS 看 `journalctl -u tsubasa-tun`，对照下文故障排查表

---

# 使用说明

## 第一次运行

双击 `TsubasaLink.exe` 后程序常驻托盘（任务栏右下角，可能收进 ^ 折叠区）。首次运行没有任何弹窗，按以下任意一种方式导入节点即可。

**如果 Windows SmartScreen 拦截**（未签名的 exe 常见）：点"更多信息"→"仍要运行"。

## 导入节点的四种方式

| 方式 | 操作 | 说明 |
|---|---|---|
| 手动粘贴 | 托盘 → **导入节点…** → 粘贴 → **导入链接** | 支持一次多行（每行一个链接）；文本框下方可"从剪贴板"一键填入 |
| 订阅地址 | 导入窗口粘贴订阅 URL → **按订阅地址导入** | 订阅 = 一个返回 `tsubasa://` 列表的网址（明文或 base64 包裹），之后托盘菜单的**更新订阅**可随时增量更新 |
| 浏览器点击 | 设置…勾选**关联 tsubasa:// 协议** | 之后在浏览器/聊天软件里点击 `tsubasa://` 链接，系统直接唤起本程序完成导入 |
| 命令行 | `TsubasaLink.exe "tsubasa://…"` | 已在运行时自动转交给托盘实例 |

导入成功后会把该节点设为"当前使用"，并询问是否立即连接。重复导入同一链接不会产生重复节点。

> 提示：服务端 `--peers` 模式打印的行是 `名字  tsubasa://…` 格式，**整段粘贴**即可——导入框会自动提取其中的链接部分。


## 连接与断开

- **连接**：托盘 → **连接**（或主面板"连接"按钮）。TUN 模式会弹一次 UAC——这是创建虚拟网卡和写入路由所必需的；点"否"会提示你改用 SOCKS 模式。
- **断开**：托盘 → **断开**。内核会自动移除虚拟网卡、约 8800 条路由和 DNS 设置，不留残留（异常断电后的残留也会在下一次连接时被内核自动清理）。
- **退出程序**：托盘 → **退出**，会先断开再退出。
- 连接状态实时显示在**托盘图标悬停提示**（当前节点、延迟、丢包）和**主面板**（延迟/带宽/上下行流量/FEC 修复包数/抗量子密钥状态）。

## 两种模式怎么选

| | TUN 全局（默认） | SOCKS 代理 |
|---|---|---|
| 提权 | 连接时 UAC 一次 | 完全免提权 |
| 覆盖范围 | 整机全部 IP 流量，应用零感知 | 需要把应用指向 `127.0.0.1:1080`（SOCKS5 与 HTTP 都支持，游戏/语音的 UDP 也支持） |
| 国内直连 | 内置中国 IP 注册表数据自动直连，DNS 按域名分流 | — |
| 节点切换 | **无缝切换**（新节点先连通、旧连接原地收尾，不掉线） | 切换时重启内核，秒级中断 |
| 中继链节点（`via=`） | 支持 | 不支持（会明确报错提示切回 TUN） |

切换模式：托盘 → 模式单选，或 设置… → 连接模式。已连接时切换会自动重连。

## 节点管理（主面板）

托盘 → **主面板**（或双击托盘图标）：

- 列表列含义：**当前**（● = 使用中）、名称、服务器、传输方式、特性（obfs/look/via/ip）、延迟
- **双击**一行 = 切换到该节点（TUN 模式无缝）
- 右键菜单：**使用此节点 / 复制链接 / 删除节点**
- **测速**按钮：已连接时对全部节点逐个探测 RTT（约 6~15 秒），结果填入"延迟"列；不可达显示"不可达"
- 状态行若显示 **"等待：…"**，表示当前节点连不上（服务器没开/密码错/端口被墙），按故障排查一节处理

## 订阅

- 订阅就是一个托管在任意 Web 服务上的文本（GitHub Gist、自己的网站均可）：内容是若干行 `tsubasa://…`，明文或 base64 包裹都可以
- 客户端用与上游相同的 UA（`yamabiko`）抓取，兼容为 yamabiko 发布的现成订阅
- **更新订阅**是增量合并：只替换订阅给的节点，你手工导入的节点永远保留；重复链接自动去重
- 当前订阅地址显示在导入窗口底部，也保存在 `settings.json` 里

## 设置项说明（设置…）

| 设置 | 默认 | 说明 |
|---|---|---|
| 连接模式 | TUN 全局 | 见上文两种模式 |
| 并发路径 paths | 4 | 一条会话开 N 个 socket 走不同物理链路，两端各自测丢包、优选路径。弱网/国际线路建议 4；仅 UDP 传输生效 |
| 前向纠错 FEC | 开 | 丢的包就地重建而非等待重传，弱网提速的关键；**两端都要开**（服务端部署脚本默认已开） |
| TCP 流式承载 | 开 | 避免双层 TCP 互相掐（meltdown），长距离下载显著提速；要求服务端 `-streams`（部署脚本默认已开） |
| 国内直连 domestic | cn | 该国家/地区注册的网段不走隧道；`none` = 全部走隧道 |
| SOCKS 端口 | 1080 | SOCKS 模式的本地监听端口 |
| 控制端口 | 9301 | 外壳与内核的本地通信端口（正常不用动；被占用时改一个） |
| TUN 本机地址 | 10.9.0.2/24 | 隧道内地址；**链接带 `ip=` 参数时以链接为准**（多客户端部署时服务端会给每个客户端发不同地址） |
| 随 Windows 启动 | 关 | 开机自动挂托盘（不自动连接） |
| 启动后自动连接 | 关 | 托盘启动即用上次设置连接 |
| 关联 tsubasa:// 协议 | — | 开启后浏览器点击链接直接唤起导入 |

改动保存后立即写入；连接中改模式/控制端口会询问是否立即重连，其余参数下次连接生效。

## 数据与日志在哪

```
%APPDATA%\TsubasaLink\
  settings.json    节点、模式、全部设置
  yamabiko.toml    每次连接自动重新生成（勿手工编辑，会被覆盖）
  logs\core.log    内核日志（崩溃原因看这里；自动轮转）
```

设置窗口里有"打开数据目录"按钮。排障时把 `core.log` 尾部贴出来即可。

## 故障排查

| 症状 | 原因与处理 |
|---|---|
| UAC 弹窗点了"否" | 提示后改用 SOCKS 模式，或再次连接重新授权 |
| 状态显示"等待：…"（一直连不上） | ① VPS 上 `journalctl -u tsubasa-tun` 看服务是否在跑 ② 检查防火墙 UDP 端口是否放行 ③ 密码/端口和链接是否一致 ④ UDP 被 ISP 干扰时改用 `transport=faketcp`（需 WinDivert，见下）或 `tcp`（需服务端配合）的链接 |
| 连接后没网、国内也打不开 | 先看 `route.domestic` 是否误设为 `none`；再看是否同时跑了别的全局 VPN（两个隧道抢默认路由会互相干扰） |
| 弹"内核未能就绪" | 看 `%APPDATA%\TsubasaLink\logs\core.log`；最常见是控制端口/SOCKS 端口被占用（设置里改端口） |
| 弹"节点名重复" | yamabiko 不接受同名节点——删掉列表里重名的那条再连接 |
| fake-TCP 节点连不上 | Windows 上 faketcp/faketcp-auto 需要把 [WinDivert 2.2.2](https://github.com/basil00/WinDivert/releases) 的 `WinDivert.dll`、`WinDivert64.sys` 放进 `core\` 目录（因 LGPL 分发义务未随包捆绑） |
| 退出后网络异常 | 正常不会发生；万一有，重启一次程序再断开即触发内核清理，或直接重启电脑（路由在活动存储区，重启必清） |
| 想看某条链接解析结果 | 命令行：`TsubasaLink.exe --parse-uri "tsubasa://…"`；`--print-config` 可输出将要生成的内核配置 |

---

# 服务端部署（Linux VPS）

把 `server\deploy-tsubasa.sh` 上传到 VPS，root 运行：

```bash
sudo bash deploy-tsubasa.sh                      # 单用户，默认 UDP 15300
sudo bash deploy-tsubasa.sh --peers 3            # 3 个独立客户端（各自密码+隧道地址）
sudo bash deploy-tsubasa.sh --port 15300-15307   # 端口范围：客户端自动选丢包最少的流
sudo bash deploy-tsubasa.sh --look-site www.bing.com   # 对外呈现为访问该站的 QUIC 流量
sudo bash deploy-tsubasa.sh --password '长随机密码'   # 不给则自动生成
```

脚本做的事：下载官方内核（SHA256 校验）→ 安装到 `/usr/local/bin/tsubasa-tun` → 写 `/etc/tsubasa/tun.env`（600 权限）→ 装 systemd 服务 `tsubasa-tun` 并自启 → **打印 tsubasa:// 链接**（官方 `-link` 生成器，peers 模式每客户端一条）。

### 进阶

- **多客户端**：`--peers N`（上限 64）生成 `/etc/tsubasa/peers.toml`，每客户端独立密码+独立隧道地址（10.9.0.2、.3、…），互不能冒充；把对应那行链接发给对应的人即可。**重新部署记得带 `--password` 或先看 `tun.env`**，否则密码会重新生成。
- **变更客户端（不停机）**：编辑 `peers.toml`（写临时文件再 mv 覆盖），然后 `kill -HUP $(pidof tsubasa-tun)`——服务端热重载 peers，在线会话不受影响；删掉小节即踢掉该客户端。
- **UDP 被 QoS 干扰**：部署时加 `--port 端口范围` 让客户端自动避开坏流；更狠的伪装用 `--look-site`（客户端会以 Chrome QUIC 握手的样子开场）。
- **手工部署（等价命令）**：

  ```bash
  V=310.34   # 版本；arm64 机器把 amd64 换成 arm64
  curl -fSL -o /tmp/t.tar.gz "https://github.com/AFK-in-RL/tsubasa/releases/download/v$V/tsubasa-$V-linux-amd64.tar.gz"
  curl -fsSL -o /tmp/SHA256SUMS "https://github.com/AFK-in-RL/tsubasa/releases/download/v$V/SHA256SUMS-$V"
  (cd /tmp && grep linux-amd64 SHA256SUMS | sha256sum -c -)
  tar -xzf /tmp/t.tar.gz -C /tmp && install -m755 /tmp/tsubasa-$V-linux-amd64/tsubasa-tun /usr/local/bin/
  mkdir -p /etc/tsubasa && chmod 700 /etc/tsubasa
  # systemd 单元照抄 server/deploy-tsubasa.sh 里的内容；密码与参数见下
  TSUBASA_PASSWORD='长随机密码' tsubasa-tun -mode server -listen :15300 -tun-addr 10.9.0.1/24 \
    -gateway -fec -obfs -streams   # 前台调试，Ctrl-C 退出观察日志
  ```

### 服务端参数对照

| 服务端 FLAGS | 客户端对应 | 作用 |
|---|---|---|
| `-mode server` | — | 作为落地端 |
| `-listen :15300`（或 `15300-15307` 范围） | 链接里的端口 | UDP 监听；范围让客户端自动测每条流、优选丢包最少 |
| `-tun-addr 10.9.0.1/24` | `tun-addr`/链接 `ip=` | 隧道网段，服务端 .1，客户端 .2 起 |
| `-gateway` | — | 开启转发+NAT，退出时自动还原（只影响进程生命周期内） |
| `-fec` | `FEC` 设置 | 前向纠错，两端一致；弱网提速核心 |
| `-obfs` | 链接 `obfs=tls` | 混淆；公网服务器官方建议必开 |
| `-streams` | `TCP 流式承载` | 客户端 TCP 以流承载，两端配合才生效 |
| `-multi` + `-peers 文件` | 链接独立密码 | 多客户端各自密码/地址 |
| `-look quic -look-site 站点` | 链接 `look=quic&sni=站点` | 会话以 Chrome 访问该站的 QUIC 握手开场 |

### 日常运维

```bash
systemctl status tsubasa-tun               # 状态
journalctl -u tsubasa-tun -f               # 实时日志（连接、丢包窗口校准可见）
ss -ulnp | grep tsubasa                    # UDP 监听确认
systemctl restart tsubasa-tun              # 重启（改 tun.env 后）
kill -HUP $(pidof tsubasa-tun)             # 热重载 peers（不断线）
# 改密码：编辑 /etc/tsubasa/tun.env 的 TSUBASA_PASSWORD → restart → 重新生成链接发客户端
# 升级内核：重跑脚本并带 --version 新版本 --password 原密码
```

- 流量计量：tsubasa 暂无统计接口（上游已知限制），需要计量用 `vnstat` 或 iptables/nftables 计数器
- 卸载：`systemctl disable --now tsubasa-tun && rm -f /etc/systemd/system/tsubasa-tun.service && rm -rf /etc/tsubasa /usr/local/bin/tsubasa-tun && systemctl daemon-reload`
- 脚本未在真实 VPS 上验证过本项目的端到端链路（内核与 unit 均对齐官方 `deploy/` 示例）；首次部署若 `-link` 打印失败，按脚本尾部的提示手工构造链接。

---

# 开发者：目录与构建

```
TsubasaLink\
  src\TsubasaLink\      C# 外壳源码（Models / Core / UI）
  payload\              捆绑内核: yamabiko.exe + wintun.dll + 上游 LICENSE/NOTICE
  publish\win64\        自包含发布产物（拷走即用，161MB）
server\
  deploy-tsubasa.sh     Linux VPS 服务端一键部署（官方内核 + systemd + 链接生成）
upstream\               上游 tsubasa / yamabiko 源码（只读参考，勿改）
tools\                  本地 .NET 8 SDK（构建用）
downloads\              官方发布包（SHA256 已校验）
```

```bash
# 任意 .NET 8 SDK（Windows）
dotnet publish src/TsubasaLink/TsubasaLink.csproj -c Release -r win-x64 --self-contained true -o publish/win64
```

产物 `publish\win64\`：`TsubasaLink.exe` + `core\{yamabiko.exe, wintun.dll, LICENSE, NOTICE, THIRD-PARTY-LICENSES.txt}`。整目录拷到任意机器即可运行（无需安装任何运行时）。

内核升级：从 [yamabiko releases](https://github.com/AFK-in-RL/yamabiko/releases) 下载 Windows 包（SHA256 校验后）替换 `payload\` 即可。

# 链接语法

与官方 `subscribe.ParseURI` 完全对齐（已用上游全部测试向量验证）：

```
tsubasa://密码@服务器:端口
  ?transport=udp|tcp|faketcp|faketcp-auto   # 默认 udp
  &obfs=none|tls                            # 混淆；与 look 互斥
  &sni=站点名                                # transport=tcp 的 TLS 名 / look 的伪装站点
  &look=quic|tls                            # 会话以 Chrome 访问 sni 站点的握手开场
  &via=中继链密码                            # 多级中继链（仅 TUN 模式）
  &ip=10.9.0.5/24                           # 服务端给本客户端绑定的隧道地址（peers 模式）
  #节点名
```

- 密码支持 `%XX` 转义与 `user:pass` 形式（整段作为密码）
- 无节点名时以 `服务器:端口` 作为名称
- 订阅正文 = 上述链接逐行排列，可整体 base64 包裹；任何一行格式错误会让整次导入失败（与上游一致）

# 已验证

- 链接解析：上游 Go 测试全部正例（`%40` 密码解码、冒号密码、look/obfs 互斥）+ 13 个拒绝用例逐一比对 ✓
- 订阅：明文/base64 包裹/坏行整体拒绝 ✓
- 生成的 TOML：喂给真实 yamabiko 310.34 校验——SOCKS 模式免提权全链路（控制面 /status、POST /quit 干净退出），TUN 模式走到 Wintun 仅差提权（配置合法）✓
- 单实例互斥 + 命名管道转发（浏览器唤起）✓
- **未验证**：真实 VPS 端到端数据面（FEC 实际效果、弱网表现）——需要部署后体验

# 必须知道的三件事

1. **许可**：内核与外壳均受 [PolyForm Noncommercial 1.0.0](https://polyformproject.org/licenses/noncommercial/1.0.0/) 约束——非商业用途免费可用可再分发（保留 LICENSE/NOTICE，随包已附）；**商用需向上游作者另行授权**（通过仓库 issue 联系）。
2. **安全边界**：tsubasa 握手为上游自研编排、未经第三方审计（官方原话："treat it as protection for a private link"）。本工具按其定位（私有链路）使用，请勿当作对抗深度协议分析的公开传输。
3. **限制**：TUN 模式 IPv4 only；`transport=faketcp` 在 Windows 需自备 WinDivert（见故障排查）；协议处于 1.0.0-rc，两端版本需配套（握手带版本协商，官方承诺 1.x 内保持稳定）。
