using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Pipes;
using System.Text;
using TsubasaLink.Models;
using TsubasaLink.UI;

namespace TsubasaLink.Core;

public enum AppState { Idle, Connecting, Connected, Stopping }

/// <summary>
/// 托盘应用主体：持有设置/节点/内核进程，编排连接状态机，
/// 向 MainForm 提供数据与操作入口，并监听管道转发来的 tsubasa:// 链接。
/// </summary>
public sealed class TrayContext : ApplicationContext
{
    public AppSettings Settings = new();
    public List<TsubasaNode> Nodes = new();
    public AppState State = AppState.Idle;
    public StatusView? LastStatus;

    private readonly YamabikoProcess _core = new();
    private ControlClient _ctl;
    private readonly System.Windows.Forms.Timer _poll;
    private readonly SynchronizationContext _sync = SynchronizationContext.Current!;
    private NotifyIcon? _tray;
    private MainForm? _mainForm;
    private CancellationTokenSource _pipeCts = new();

    /// <summary>设置里改了控制端口后重建客户端。</summary>
    public void RecreateControlClient()
    {
        var old = _ctl;
        _ctl = new ControlClient(Settings.ControlPort);
        old.Dispose();
    }

    public TrayContext(string? startupLink, string? demoMode = null)
    {
        AppPaths.EnsureDataDir();
        Settings = AppSettings.Load(AppPaths.SettingsPath);
        ReloadNodes();

        _ctl = new ControlClient(Settings.ControlPort);
        _core.CoreExited += OnCoreExited;

        _poll = new System.Windows.Forms.Timer { Interval = 2000 };
        _poll.Tick += async (_, _) => await PollStatusAsync();

        BuildTray();
        UpdateMenu();
        StartPipeServer();

        // 调试：直接展示某个窗体（UI 截图/走查用）
        if (demoMode == "main")
        {
            OpenMainForm();
            _sync.Post(_ => _mainForm?.DemoSelectSecondRow(), null);
        }
        else if (demoMode == "reopen")
        {
            // Reproduce the user path: show, select a row, hide to tray, re-show.
            OpenMainForm();
            _sync.Post(async _ =>
            {
                _mainForm?.DemoSelectSecondRow();
                await Task.Delay(600);
                _mainForm?.Hide();
                await Task.Delay(600);
                OpenMainForm();
            }, null);
        }
        else if (demoMode == "import") new ImportForm(this).Show();
        else if (demoMode == "settings") new SettingsForm(this).Show();

        if (startupLink is { Length: > 0 })
        {
            _sync.Post(_ => HandleIncomingLink(startupLink), null);
        }
        else if (demoMode == null && Settings.AutoConnect && Nodes.Count > 0)
        {
            _sync.Post(async _ => await ConnectAsync(), null);
        }
    }

    // ── 节点管理 ─────────────────────────────────────────────────────────────

    public TsubasaNode? ActiveNode
    {
        get
        {
            var name = Settings.Active.Trim();
            if (name.Length > 0)
            {
                var hit = Nodes.FirstOrDefault(n => n.Name == name);
                if (hit != null) return hit;
            }
            return Nodes.Count > 0 ? Nodes[0] : null;
        }
    }

    /// <summary>从设置里的原始 URI 重新解析节点列表（坏行剔除并提示）。</summary>
    public void ReloadNodes()
    {
        Nodes = new List<TsubasaNode>();
        foreach (var uri in Settings.Nodes)
        {
            if (TsubasaNode.TryParse(uri, out var n, out _))
                Nodes.Add(n);
        }
        // 活动节点名失效时回落到第一个
        var act = ActiveNode;
        if (act != null && Settings.Active != act.Name)
        {
            Settings.Active = act.Name;
            Settings.Save(AppPaths.SettingsPath);
        }
    }

    /// <summary>导入节点（原始 URI 去重合并）。makeActive: 把最新导入的节点设为当前使用。返回新增数。</summary>
    public int ImportNodes(IEnumerable<TsubasaNode> parsed, bool makeActive)
    {
        var known = new HashSet<string>(Settings.Nodes, StringComparer.Ordinal);
        int added = 0;
        string lastAdded = "";
        foreach (var n in parsed)
        {
            if (known.Add(n.RawUri))
            {
                Settings.Nodes.Add(n.RawUri);
                added++;
                lastAdded = n.Name;
            }
        }
        if (added > 0)
        {
            ReloadNodes();
            if (makeActive)
                Settings.Active = lastAdded;
            else if (Nodes.All(x => x.Name != Settings.Active))
                Settings.Active = Nodes.Count > 0 ? Nodes[0].Name : "";
            Settings.Save(AppPaths.SettingsPath);
            UpdateMenu();
        }
        return added;
    }

    /// <summary>
    /// 重命名节点：改写链接的 #fragment（保持 URL 转义一致），同步 Active。
    /// 重名返回 false（yamabiko 拒绝同名节点）。
    /// </summary>
    public bool RenameNode(TsubasaNode n, string newName)
    {
        newName = newName.Trim();
        if (newName.Length == 0 || newName.Contains('#')) return false;
        if (Nodes.Any(x => x.Name == newName && x.RawUri != n.RawUri)) return false;
        string baseUri = n.RawUri.Split('#')[0];
        string newUri = baseUri + "#" + Uri.EscapeDataString(newName);
        int idx = Settings.Nodes.FindIndex(u => u == n.RawUri);
        if (idx < 0) return false;
        Settings.Nodes[idx] = newUri;
        if (Settings.Active == n.Name) Settings.Active = newName;
        Settings.Save(AppPaths.SettingsPath);
        ReloadNodes();
        UpdateMenu();
        return true;
    }

    public void RemoveNode(TsubasaNode n)
    {
        Settings.Nodes.RemoveAll(u => u == n.RawUri);
        if (Settings.Active == n.Name) Settings.Active = "";
        ReloadNodes();
        Settings.Save(AppPaths.SettingsPath);
        UpdateMenu();
    }

    /// <summary>选择当前使用的节点。TUN 已连接时走内核无缝切换；SOCKS 模式重启生效。</summary>
    public async Task UseNodeAsync(string name)
    {
        if (Nodes.All(n => n.Name != name)) return;
        Settings.Active = name;
        Settings.Save(AppPaths.SettingsPath);
        UpdateMenu();
        RefreshMainForm();

        if (State == AppState.Connected)
        {
        if (Settings.IsTun && await _ctl.SwitchAsync(name))
        {
            // Seamless switch: new connections take the new node, old ones finish in place
            Balloon("Switched to " + name, ToolTipIcon.Info);
            return;
        }
            await StopAsync();
            await ConnectAsync();
        }
    }

    // ── 连接状态机 ───────────────────────────────────────────────────────────

    public bool IsBusy => State is AppState.Connecting or AppState.Stopping;

    public async Task ConnectAsync()
    {
        if (IsBusy || State == AppState.Connected) return;

        var node = ActiveNode;
        if (node == null)
        {
            Balloon("No nodes yet — import a tsubasa:// link", ToolTipIcon.Warning);
            OpenImport();
            return;
        }
        if (!Settings.IsTun && node.Via.Length > 0)
        {
            Balloon("This node uses a relay chain (via) — TUN mode only; switch modes in Settings", ToolTipIcon.Warning);
            return;
        }
        var dupErr = TomlConfig.DuplicateNameError(Nodes);
        if (dupErr != null && Settings.IsTun)
        {
            Balloon(dupErr, ToolTipIcon.Error);
            return;
        }
        if (!AppPaths.CorePresent)
        {
            Balloon($"Core missing: {AppPaths.CoreExe}", ToolTipIcon.Error);
            return;
        }

        // Regenerate the config on every connect
        try { File.Delete(AppPaths.CoreLogPath); } catch { }
        string toml = Settings.IsTun
            ? TomlConfig.GenerateTun(Settings, Nodes, node)
            : TomlConfig.GenerateSocks(Settings, node);
        await File.WriteAllTextAsync(AppPaths.ConfigPath, toml, new UTF8Encoding(false));

        var mode = Settings.IsTun ? CoreMode.Tun : CoreMode.Socks;
        State = AppState.Connecting;
        UpdateMenu();
        RefreshMainForm();

        if (!_core.Start(AppPaths.ConfigPath, mode, AppPaths.CoreLogPath, out string msg))
        {
            State = AppState.Idle;
            Balloon(msg, ToolTipIcon.Error);
            UpdateMenu();
            RefreshMainForm();
            return;
        }

        // Wait for the core to come up (TUN adapter + routes take a few seconds)
        bool up = false;
        for (int i = 0; i < 60; i++)
        {
            if (_core is not { IsRunning: true }) break;
            if (await _ctl.IsUpAsync()) { up = true; break; }
            await Task.Delay(500);
        }
        if (!up)
        {
            await StopCoreOnlyAsync();
            State = AppState.Idle;
            string tail = YamabikoProcess.TailLog(6);
            // yamabiko assigns the adapter address by spawning netsh.exe;
            // unsigned core + AV (360/Huorong/etc.) HIPS commonly blocks that spawn.
            string hint = tail.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)
                && tail.Contains("netsh", StringComparison.OrdinalIgnoreCase)
                ? "\n\n→ Your antivirus (360/Huorong etc.) likely blocked the core's netsh call. " +
                  "Add core\\yamabiko.exe to the AV trust list and retry."
                : "";
            Balloon("Core not ready" + (tail.Length > 0 ? "\n" + tail : "") + hint, ToolTipIcon.Error, 8000);
            UpdateMenu();
            RefreshMainForm();
            return;
        }

        State = AppState.Connected;
        _poll.Start();
        Balloon(ConnectLabel(), ToolTipIcon.Info);
        UpdateMenu();
        RefreshMainForm();
        _ = PollStatusAsync();
    }

    public async Task StopAsync()
    {
        if (State is not (AppState.Connected or AppState.Connecting)) return;
        State = AppState.Stopping;
        _poll.Stop();
        UpdateMenu();
        RefreshMainForm();
        await StopCoreOnlyAsync();
        State = AppState.Idle;
        LastStatus = null;
        UpdateMenu();
        RefreshMainForm();
    }

    async Task StopCoreOnlyAsync()
    {
        await _core.StopAsync(() => _ctl.QuitAsync());
    }

    private void OnCoreExited(int code)
    {
        _sync.Post(_ =>
        {
            _poll.Stop();
            if (State is AppState.Connected or AppState.Connecting)
            {
                State = AppState.Idle;
                LastStatus = null;
                string tail = YamabikoProcess.TailLog(5);
                Balloon("Core exited" + (code != 0 ? $" (code {code})" : "") +
                        (tail.Length > 0 ? "\n" + tail : ""), ToolTipIcon.Error, 6000);
            }
            UpdateMenu();
            RefreshMainForm();
        }, null);
    }

    async Task PollStatusAsync()
    {
        if (State != AppState.Connected) return;
        using var doc = await _ctl.GetStatusAsync();
        if (doc == null) return;
        LastStatus = StatusView.From(doc);
        if (_tray != null)
        {
            var s = LastStatus;
            string loss = s.HasStats && s.LossPct > 0 ? $" · loss {s.LossPct:0.##}%" : "";
            string rtt = s.HasStats && s.RttMs > 0 ? $" · {s.RttMs:0}ms" : "";
            string tip = $"TsubasaLink · {s.Active}{rtt}{loss}";
            if (s.WaitingProblem.Length > 0) tip = "TsubasaLink · waiting " + s.WaitingProblem;
            if (tip.Length > 63) tip = tip[..63];
            _tray.Text = tip;
        }
        RefreshMainForm();
    }

    public string ConnectLabel() => Settings.IsTun
        ? "Connected (TUN global)"
        : $"Connected (SOCKS5/HTTP 127.0.0.1:{Settings.SocksPort})";

    // ── 订阅 ────────────────────────────────────────────────────────────────

    /// <summary>已连接时逐节点探测（依赖内核控制面）。</summary>
    public Task<List<NodeStat>?> ProbeNodesAsync() =>
        State == AppState.Connected ? _ctl.ProbeNodesAsync() : Task.FromResult<List<NodeStat>?>(null);


    /// <summary>抓取订阅并合并节点。成功返回新增节点数，失败经 error 带出。</summary>
    public async Task<(int added, string error)> UpdateSubscriptionAsync(string url)
    {
        try
        {
            using var hc = new HttpClient(new HttpClientHandler { UseProxy = false })
            {
                Timeout = TimeSpan.FromSeconds(20),
            };
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", "yamabiko"); // 与上游客户端一致
            using var resp = await hc.SendAsync(req);
            resp.EnsureSuccessStatusCode();
            var body = await resp.Content.ReadAsStringAsync();
            if (!TsubasaNode.TryParseSubscription(body, out var parsed, out string perr))
                return (0, "Subscription parse failed: " + perr);
            int added = ImportNodes(parsed, makeActive: false);
            Settings.SubscriptionUrl = url;
            Settings.Save(AppPaths.SettingsPath);
            return (added, "");
        }
        catch (Exception ex)
        {
            return (0, "Subscription fetch failed: " + ex.Message);
        }
    }

    public async Task<(int added, string error)> RefreshSubscriptionAsync() =>
        Settings.SubscriptionUrl.Length == 0
            ? (0, "No saved subscription URL")
            : await UpdateSubscriptionAsync(Settings.SubscriptionUrl);

    // ── 窗口 ────────────────────────────────────────────────────────────────

    public void OpenMainForm()
    {
        if (_mainForm is { IsDisposed: false })
        {
            _mainForm.CenterOnScreen();   // re-show centered on the current screen
            _mainForm.Show();
            _mainForm.Activate();
            if (_mainForm.WindowState == FormWindowState.Minimized)
                _mainForm.WindowState = FormWindowState.Normal;
            return;
        }
        _mainForm = new MainForm(this);
        _mainForm.Show();
    }

    public void OpenImport()
    {
        using var f = new ImportForm(this);
        f.ShowDialog(_mainForm);
    }

    public void OpenSettings()
    {
        using var f = new SettingsForm(this);
        f.ShowDialog(_mainForm);
    }

    internal void RefreshMainForm() => _mainForm?.OnExternalChange();

    // ── 链接导入（启动参数 / 管道） ─────────────────────────────────────────

    private void HandleIncomingLink(string raw)
    {
        var s = raw.Trim();
        if (!s.StartsWith("tsubasa://", StringComparison.OrdinalIgnoreCase)) return;
        if (!TsubasaNode.TryParse(s, out var node, out string err))
        {
            Balloon("Invalid link: " + err, ToolTipIcon.Error);
            return;
        }
        int added = ImportNodes(new[] { node }, makeActive: true);
        Settings.Active = node.Name;
        Settings.Save(AppPaths.SettingsPath);
        UpdateMenu();
        RefreshMainForm();
        Balloon(added > 0
            ? $"Node {node.Name} imported.\nConnect now?"
            : $"Node {node.Name} already exists — set as current", ToolTipIcon.Info, 5000);

        if (added > 0 && State == AppState.Idle &&
            MessageBox.Show($"Node {node.Name} imported.\n\nConnect now?", "TsubasaLink",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            _ = ConnectAsync();
        }
    }

    private void StartPipeServer()
    {
        _ = Task.Run(async () =>
        {
            while (!_pipeCts.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        AppPaths.PipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(_pipeCts.Token);
                    using var sr = new StreamReader(server, Encoding.UTF8);
                    string? line = await sr.ReadLineAsync(_pipeCts.Token);
                    if (line is { Length: > 0 })
                        _sync.Post(_ =>
                        {
                            if (line == "tsb:show") OpenMainForm();
                            else HandleIncomingLink(line);
                        }, null);
                }
                catch (OperationCanceledException) { break; }
                catch { await Task.Delay(500); }
            }
        });
    }

    // ── 托盘 ────────────────────────────────────────────────────────────────

    private void BuildTray()
    {
        var menu = new ContextMenuStrip();

        var miMain = new ToolStripMenuItem("Main Panel(&M)") { Name = "main" };
        miMain.Click += (_, _) => OpenMainForm();
        var miToggle = new ToolStripMenuItem("Connect(&C)") { Name = "toggle" };
        miToggle.Click += async (_, _) =>
        {
            if (State == AppState.Connected) await StopAsync();
            else await ConnectAsync();
        };
        var sep0 = new ToolStripSeparator();

        var miModeTun = new ToolStripMenuItem("TUN Global (needs admin)") { Name = "mode_tun" };
        var miModeSocks = new ToolStripMenuItem("SOCKS Proxy (no admin)") { Name = "mode_socks" };
        miModeTun.Click += async (_, _) => await SetModeAsync("tun");
        miModeSocks.Click += async (_, _) => await SetModeAsync("socks");
        var sep1 = new ToolStripSeparator();

        var miNodes = new ToolStripMenuItem("Nodes(&N)") { Name = "nodes" };
        var sep2 = new ToolStripSeparator();

        var miImport = new ToolStripMenuItem("Import Nodes…(&I)");
        miImport.Click += (_, _) => OpenImport();
        var miSub = new ToolStripMenuItem("Update Subscription(&U)") { Name = "sub" };
        miSub.Click += async (_, _) =>
        {
            var (added, err) = await RefreshSubscriptionAsync();
            Balloon(err.Length > 0 ? err : $"Subscription updated: {added} new node(s)",
                err.Length > 0 ? ToolTipIcon.Error : ToolTipIcon.Info);
        };
        var miSettings = new ToolStripMenuItem("Settings(&S)…");
        miSettings.Click += (_, _) => OpenSettings();
        var sep3 = new ToolStripSeparator();

        var miExit = new ToolStripMenuItem("Exit(&X)");
        miExit.Click += async (_, _) => await ExitAsync();

        menu.Items.AddRange(new ToolStripItem[]
        {
            miMain, miToggle, sep0, miModeTun, miModeSocks, sep1,
            miNodes, sep2, miImport, miSub, miSettings, sep3, miExit,
        });

        _tray = new NotifyIcon
        {
            Icon = MakeIcon(),
            Text = "TsubasaLink",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => OpenMainForm();
    }

    public async Task SetModeAsync(string mode)
    {
        if (Settings.Mode == mode) return;
        Settings.Mode = mode;
        Settings.Save(AppPaths.SettingsPath);
        if (State == AppState.Connected)
        {
            await StopAsync();
            await ConnectAsync();
        }
        UpdateMenu();
        RefreshMainForm();
    }

    /// <summary>重建动态菜单（模式单选、节点单选、连接/断开文案、订阅可用性）。</summary>
    public void UpdateMenu()
    {
        if (_tray?.ContextMenuStrip is not { } menu) return;

        var miToggle = (ToolStripMenuItem)menu.Items.Find("toggle", false)[0];
        miToggle.Enabled = !IsBusy;
        miToggle.Text = State switch
        {
            AppState.Connected => "Disconnect(&D)",
            AppState.Connecting => "Connecting…",
            _ => "Connect(&C)",
        };

        var miTun = (ToolStripMenuItem)menu.Items.Find("mode_tun", false)[0];
        var miSocks = (ToolStripMenuItem)menu.Items.Find("mode_socks", false)[0];
        miTun.Checked = Settings.IsTun;
        miSocks.Checked = !Settings.IsTun;

        var miNodes = (ToolStripMenuItem)menu.Items.Find("nodes", false)[0];
        miNodes.DropDownItems.Clear();
        if (Nodes.Count == 0)
        {
            miNodes.DropDownItems.Add(new ToolStripMenuItem("(no nodes — import first)") { Enabled = false });
        }
        else
        {
            var act = ActiveNode;
            foreach (var n in Nodes)
            {
                bool isActive = act?.Name == n.Name;
                var item = new ToolStripMenuItem(n.Name) { Checked = isActive };
                if (State == AppState.Connected && isActive) item.Font = new Font(item.Font, FontStyle.Bold);
                item.Click += async (_, _) => await UseNodeAsync(n.Name);
                miNodes.DropDownItems.Add(item);
            }
        }

        var miSub = (ToolStripMenuItem)menu.Items.Find("sub", false)[0];
        miSub.Enabled = Settings.SubscriptionUrl.Length > 0;
    }

    public void Balloon(string msg, ToolTipIcon icon = ToolTipIcon.Info, int ms = 3000)
    {
        _tray?.ShowBalloonTip(ms, "TsubasaLink", msg, icon);
    }

    public Task ExitAppAsync() => ExitAsync();

    private async Task ExitAsync()
    {
        try { await StopAsync(); } catch { }
        _pipeCts.Cancel();
        _mainForm?.CloseForExit();
        _tray?.Dispose();
        _core.Dispose();
        ExitThread();
    }

    // ── 程序化图标 ──────────────────────────────────────────────────────────

    private static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using (var bg = new SolidBrush(Color.FromArgb(29, 78, 216)))
            g.FillEllipse(bg, 1, 1, 30, 30);
        // “翼”的三笔简化弧线
        using var pen = new Pen(Color.White, 3.2f)
        { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawBezier(pen, 7, 21, 11, 11, 18, 8, 26, 8);
        using var pen2 = new Pen(Color.White, 2.6f)
        { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawBezier(pen2, 9, 25, 13, 17, 19, 14, 25, 14);
        g.DrawBezier(pen2, 12, 27, 15, 22, 19, 20, 24, 20);
        IntPtr h = bmp.GetHicon();
        return Icon.FromHandle(h);
    }
}
