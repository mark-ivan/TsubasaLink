using System.Drawing;
using TsubasaLink.Core;
using TsubasaLink.Models;

namespace TsubasaLink.UI;

/// <summary>Main panel: hero status strip, five metric cards, node table (dark theme).</summary>
public sealed class MainForm : Form
{
    private readonly TrayContext _ctx;
    private bool _allowClose;

    // Hero
    private readonly Label _lblState = new();
    private readonly Label _lblWaiting = new();
    private readonly Label _lblModeChip = new();
    private readonly Button _btnToggle = new();
    // Metric card values
    private readonly Label _valRtt = new();
    private readonly Label _valLoss = new();
    private readonly Label _valBw = new();
    private readonly Label _valBytes = new();
    private readonly Label _valFec = new();
    // Toolbar
    private readonly Label _lblTitle = new();
    private readonly Button _btnProbe = new();
    private readonly Button _btnImport = new();
    private readonly Button _btnSettings = new();
    // Node table
    private readonly ListView _lv = new();
    // Bottom bar
    private readonly Label _lblProto = new();
    private readonly Button _btnOpenDir = new();
    private readonly Button _btnOpenLog = new();
    // Panel parity with the tray menu
    private readonly Button _btnModeTun = new();
    private readonly Button _btnModeSocks = new();
    private readonly Button _btnSubUpd = new();
    private readonly Button _btnQuit = new();
    private string? _selectedName;
    private string _listFp = "";
    // Selected-node action strip (mirror of the row context menu)
    private readonly Label _lblSelNode = new();
    private readonly Button _btnUse = new();
    private readonly Button _btnConnectSel = new();
    private readonly Button _btnStop = new();
    private readonly Button _btnRenameSel = new();
    private readonly Button _btnDeleteSel = new();

    private static readonly Font BaseBold = new(Theme.Base.FontFamily, Theme.Base.Size, FontStyle.Bold);

    public MainForm(TrayContext ctx)
    {
        _ctx = ctx;
        Text = "TsubasaLink";
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        MinimumSize = new Size(900, 640);
        Theme.Window(this);
        AutoScaleMode = AutoScaleMode.None;
        // window/taskbar icon from the exe (same design as the tray icon)
        try
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(
                Environment.ProcessPath ?? AppPaths.BaseDir + "TsubasaLink.exe")!;
        }
        catch { }

        // Fill most of the working area (with a sane floor for small screens)
        var wa = Screen.FromControl(this).WorkingArea;
        ClientSize = new Size(
            Math.Max(900, (int)(wa.Width * 0.82)),
            Math.Max(640, (int)(wa.Height * 0.82)));

        // ── Hero strip ───────────────────────────────────────────────────
        var hero = new Panel { Dock = DockStyle.Top, Height = 156, BackColor = Theme.Hero };
        Theme.Label(_lblState, Theme.Text, Theme.H1);
        _lblState.AutoSize = true;
        _lblState.Location = new Point(28, 22);
        Theme.Label(_lblWaiting, Theme.Warn, Theme.Base);
        _lblWaiting.AutoSize = true;
        _lblWaiting.Location = new Point(28, 72);
        _lblWaiting.Visible = false;
        Theme.Label(_lblModeChip, Theme.TextDim, Theme.Small);
        _lblModeChip.AutoSize = true;
        _lblModeChip.Location = new Point(28, 112);
        Theme.Button(_btnToggle, primary: true);
        _btnToggle.Text = "Connect";
        _btnToggle.Font = Theme.H2;
        _btnToggle.Size = new Size(200, 62);
        _btnToggle.Location = new Point(ClientSize.Width - 228, 47);
        _btnToggle.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnToggle.Click += async (_, _) =>
        {
            if (_ctx.State is AppState.Connected or AppState.Stopping) { await _ctx.StopAsync(); }
            else
            {
                // Idle + a different row selected: connect THAT node.
                if (_ctx.State == AppState.Idle
                    && _selectedName is { } sel && sel != _ctx.ActiveNode?.Name
                    && _ctx.Nodes.Any(n => n.Name == sel))
                {
                    await _ctx.UseNodeAsync(sel);
                }
                await _ctx.ConnectAsync();
            }
            OnExternalChange();
        };
        hero.Controls.AddRange(new Control[] { _lblState, _lblWaiting, _lblModeChip, _btnToggle });

        // ── Metric cards (five equal columns, stretch with the window) ─────
        var metrics = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 104,
            BackColor = Theme.Bg,
            ColumnCount = 5,
            RowCount = 1,
            Padding = new Padding(16, 6, 16, 0),
        };
        for (int i = 0; i < 5; i++)
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
        void AddCard(string title, Label value)
        {
            var c = Theme.Card(title, out var v, 210, 92);
            value = v;
            c.Dock = DockStyle.Fill;
            c.Margin = new Padding(0, 0, 10, 0);
            metrics.Controls.Add(c, metrics.Controls.Count % 5, 0);
        }
        AddCard("Latency (ms)", _valRtt);
        // AddCard above binds out-values; fix references after the fact:
        _valRtt.Text = "—";
        AddCard("Residual loss (%)", _valLoss);
        AddCard("Est. bandwidth (Mbit/s)", _valBw);
        AddCard("Up / Down (MB)", _valBytes);
        AddCard("FEC recovered (pkts)", _valFec);
        var cards = metrics.Controls.Cast<Control>().ToList();
        _valRtt = (Label)cards[0].Controls[1];
        _valLoss = (Label)cards[1].Controls[1];
        _valBw = (Label)cards[2].Controls[1];
        _valBytes = (Label)cards[3].Controls[1];
        _valFec = (Label)cards[4].Controls[1];

        // ── Toolbar ───────────────────────────────────────────────────────
        var toolbar = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Theme.Bg };
        Theme.Label(_lblTitle, Theme.Text, Theme.H2);
        _lblTitle.AutoSize = true;
        _lblTitle.Location = new Point(28, 22);
        _lblTitle.Text = "Nodes";
        // Mode segment (mirrors the tray's mode radios)
        Theme.Button(_btnModeTun);
        _btnModeTun.Text = "TUN Global";
        _btnModeTun.Size = new Size(170, 44);
        _btnModeTun.Location = new Point(160, 14);
        Theme.Button(_btnModeSocks);
        _btnModeSocks.Text = "SOCKS Proxy";
        _btnModeSocks.Size = new Size(170, 44);
        _btnModeSocks.Location = new Point(338, 14);
        _btnModeTun.Click += async (_, _) => { await _ctx.SetModeAsync("tun"); OnExternalChange(); };
        _btnModeSocks.Click += async (_, _) => { await _ctx.SetModeAsync("socks"); OnExternalChange(); };

        Theme.Button(_btnProbe);
        _btnProbe.Text = "Probe";
        _btnProbe.Size = new Size(118, 44);
        Theme.Button(_btnImport);
        _btnImport.Text = "Import…";
        _btnImport.Size = new Size(118, 44);
        Theme.Button(_btnSubUpd);
        _btnSubUpd.Text = "Update Sub";
        _btnSubUpd.Size = new Size(140, 44);
        Theme.Button(_btnSettings);
        _btnSettings.Text = "Settings…";
        _btnSettings.Size = new Size(118, 44);
        _btnProbe.Location = new Point(ClientSize.Width - 540, 14);
        _btnImport.Location = new Point(ClientSize.Width - 414, 14);
        _btnSubUpd.Location = new Point(ClientSize.Width - 288, 14);
        _btnSettings.Location = new Point(ClientSize.Width - 140, 14);
        foreach (var b in new[] { _btnProbe, _btnImport, _btnSubUpd, _btnSettings })
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnProbe.Click += async (_, _) => await ProbeAsync();
        _btnImport.Click += (_, _) => _ctx.OpenImport();
        _btnSubUpd.Click += async (_, _) =>
        {
            var (added, err) = await _ctx.RefreshSubscriptionAsync();
            _ctx.Balloon(err.Length > 0 ? err : $"Subscription updated: {added} new node(s)",
                err.Length > 0 ? ToolTipIcon.Error : ToolTipIcon.Info);
            OnExternalChange();
        };
        _btnSettings.Click += (_, _) => _ctx.OpenSettings();
        toolbar.Controls.AddRange(new Control[] { _lblTitle, _btnModeTun, _btnModeSocks,
            _btnProbe, _btnImport, _btnSubUpd, _btnSettings });

        // ── Node table (OwnerDraw dark) ───────────────────────────────────
        var lvWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 2, 16, 6), BackColor = Theme.Bg };
        _lv.Dock = DockStyle.Fill;
        Theme.DoubleBuffer(_lv);
        _lv.View = View.Details;
        _lv.FullRowSelect = true;
        _lv.HideSelection = false;
        _lv.BorderStyle = BorderStyle.None;
        _lv.BackColor = Theme.Surface;
        _lv.ForeColor = Theme.Text;
        _lv.OwnerDraw = true;
        _lv.Columns.Add("", 44);
        _lv.Columns.Add("Name", 220);
        _lv.Columns.Add("Server", 260);
        _lv.Columns.Add("Transport", 110);
        _lv.Columns.Add("Features", 240);
        _lv.Columns.Add("Latency", 110);
        _lv.DoubleClick += async (_, _) => await UseSelectedAsync();
        // Right-click must select the row under the cursor (WinForms does not
        // do it by itself) — otherwise context actions hit the wrong node.
        _lv.MouseDown += (s, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            var hit = _lv.HitTest(e.Location);
            if (hit.Item != null)
            {
                if (!hit.Item.Selected)
                {
                    foreach (ListViewItem it in _lv.SelectedItems) it.Selected = false;
                    hit.Item.Selected = true;
                }
                _selectedName = hit.Item.Tag is TsubasaNode hn ? hn.Name : null;
                UpdateDynamicLabels();
            }
        };
        _lv.SelectedIndexChanged += (_, _) =>
        {
            _selectedName = _lv.SelectedItems.Count > 0 && _lv.SelectedItems[0].Tag is TsubasaNode n
                ? n.Name : null;
            UpdateDynamicLabels();
            // Selection changes trigger partial-region repaints where DrawItem
            // can repaint the row bg without DrawSubItem firing per cell —
            // forcing a full repaint keeps bg and text in one pass.
            _lv.Invalidate();
        };
        _lv.Resize += (_, _) => StretchFeaturesColumn();

        _lv.DrawColumnHeader += (s, e) =>
        {
            using var b = new SolidBrush(Theme.SurfaceHi);
            e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header!.Text, Theme.Small,
                Theme.Pad(e.Bounds), Theme.TextDim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        _lv.DrawItem += (s, e) =>
        {
            // Item.Selected is the single source of truth: the e.State flags
            // of DrawItem and the e.ItemState flags of DrawSubItem can disagree
            // on repaint paths after a rebuild, mixing white text with a light row.
            bool sel = e.Item is { Selected: true };
            using var b = new SolidBrush(sel ? Theme.Accent : Theme.Surface);
            e.Graphics.FillRectangle(b, e.Bounds);
        };
        _lv.DrawSubItem += (s, e) =>
        {
            bool sel = e.Item is { Selected: true };
            // Hot-tracking / partial invalidation repaints single cells without
            // DrawItem — each cell must paint its own background or text smears.
            using (var bg = new SolidBrush(sel ? Theme.Accent : Theme.Surface))
                e.Graphics.FillRectangle(bg, e.Bounds);
            string txt = e.SubItem?.Text ?? "";
            Color fore = Theme.Text;
            switch (e.ColumnIndex)
            {
                case 0:
                    fore = txt.Length > 0 ? (sel ? Color.White : Theme.Ok) : fore;
                    break;
                case 1:
                    fore = sel ? Color.White : Theme.Text;
                    break;
                case 5:
                    if (txt.Length == 0 || txt == "—") { }
                    else if (txt == "unreachable") fore = Theme.Err;
                    else fore = sel ? Color.White : Theme.Ok;
                    break;
                default:
                    fore = sel ? Color.White : Theme.TextDim;
                    break;
            }
            TextRenderer.DrawText(e.Graphics, txt,
                sel && e.ColumnIndex == 1 ? BaseBold : Theme.Base,
                Theme.Pad(e.Bounds), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };

        var cm = new ContextMenuStrip { BackColor = Theme.Surface, ForeColor = Theme.Text, ShowImageMargin = false };
        cm.Renderer = new DarkMenuRenderer();
        ToolStripItem Mi(string text) => new ToolStripMenuItem(text)
        { ForeColor = Theme.Text, BackColor = Theme.Surface };
        var miUse = Mi("Use this node");
        miUse.Click += async (_, _) => await UseSelectedAsync();
        var miConnect = Mi("Connect this node");
        miConnect.Click += async (_, _) =>
        {
            if (SelectedNode() is not { } n) return;
            await _ctx.UseNodeAsync(n.Name);
            if (_ctx.State == AppState.Idle) await _ctx.ConnectAsync();
            OnExternalChange();
        };
        var miStop = Mi("Stop connection");
        miStop.Click += async (_, _) => { await _ctx.StopAsync(); OnExternalChange(); };
        var miSep = new ToolStripSeparator();
        var miCopy = Mi("Copy link");
        miCopy.Click += (_, _) =>
        {
            if (SelectedNode() is { } n) Clipboard.SetText(n.RawUri);
        };
        var miRename = Mi("Rename…");
        miRename.Click += (_, _) => RenameSelected();
        var miDel = Mi("Delete node");
        miDel.Click += (_, _) =>
        {
            if (SelectedNode() is not { } n) return;
            if (MessageBox.Show($"Delete node {n.Name}?", "Confirm",
                MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                _ctx.RemoveNode(n);
                OnExternalChange();
            }
        };
        cm.Items.AddRange(new ToolStripItem[] { miUse, miConnect, miStop, miSep, miCopy, miRename, miDel });
        cm.Opening += (_, _) =>
        {
            miStop.Enabled = _ctx.State is AppState.Connected or AppState.Connecting;
        };
        _lv.ContextMenuStrip = cm;
        lvWrap.Controls.Add(_lv);

        // ── Bottom bar ────────────────────────────────────────────────────
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Theme.Bg };
        Theme.Label(_lblProto, Theme.TextDim, Theme.Small);
        _lblProto.AutoSize = true;
        _lblProto.Location = new Point(28, 22);
        Theme.Button(_btnOpenDir, subtle: true);
        _btnOpenDir.Text = "Data folder";
        _btnOpenDir.Size = new Size(130, 36);
        _btnOpenDir.Location = new Point(ClientSize.Width - 308, 12);
        _btnOpenDir.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _btnOpenDir.Click += (_, _) => System.Diagnostics.Process.Start("explorer.exe", AppPaths.DataDir);
        Theme.Button(_btnOpenLog, subtle: true);
        _btnOpenLog.Text = "Logs";
        _btnOpenLog.Size = new Size(90, 36);
        _btnOpenLog.Location = new Point(ClientSize.Width - 168, 12);
        _btnOpenLog.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _btnOpenLog.Click += (_, _) => System.Diagnostics.Process.Start(
            "explorer.exe", $"/select,\"{AppPaths.CoreLogPath}\"");
        Theme.Button(_btnQuit, subtle: true);
        _btnQuit.Text = "Quit";
        _btnQuit.Size = new Size(100, 36);
        _btnQuit.Location = new Point(ClientSize.Width - 452, 12);
        _btnQuit.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _btnQuit.Click += async (_, _) => await _ctx.ExitAppAsync();
        bottom.Controls.AddRange(new Control[] { _lblProto, _btnQuit, _btnOpenDir, _btnOpenLog });

        // ── Selected-node action strip ──────────────────────────────────
        var actionStrip = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Theme.Bg };
        Theme.Label(_lblSelNode, Theme.TextDim, Theme.Base);
        _lblSelNode.AutoSize = true;
        _lblSelNode.Location = new Point(28, 18);
        _lblSelNode.Text = "Selected: —";
        Theme.Button(_btnUse);
        _btnUse.Text = "Use";
        _btnUse.Size = new Size(96, 38);
        _btnUse.Location = new Point(320, 10);
        Theme.Button(_btnConnectSel, primary: true);
        _btnConnectSel.Text = "Connect";
        _btnConnectSel.Size = new Size(118, 38);
        _btnConnectSel.Location = new Point(428, 10);
        Theme.Button(_btnStop);
        _btnStop.Text = "Stop";
        _btnStop.Size = new Size(96, 38);
        _btnStop.Location = new Point(558, 10);
        Theme.Button(_btnRenameSel);
        _btnRenameSel.Text = "Rename";
        _btnRenameSel.Size = new Size(110, 38);
        _btnRenameSel.Location = new Point(666, 10);
        _btnRenameSel.Click += (_, _) => RenameSelected();
        Theme.Button(_btnDeleteSel);
        _btnDeleteSel.Text = "Delete";
        _btnDeleteSel.Size = new Size(96, 38);
        _btnDeleteSel.Location = new Point(788, 10);
        _btnUse.Click += async (_, _) => await UseSelectedAsync();
        _btnConnectSel.Click += async (_, _) =>
        {
            if (SelectedNode() is not { } n) return;
            await _ctx.UseNodeAsync(n.Name);
            if (_ctx.State == AppState.Idle) await _ctx.ConnectAsync();
            OnExternalChange();
        };
        _btnStop.Click += async (_, _) => { await _ctx.StopAsync(); OnExternalChange(); };
        _btnDeleteSel.Click += (_, _) =>
        {
            if (SelectedNode() is not { } n) return;
            if (MessageBox.Show($"Delete node {n.Name}?", "Confirm",
                MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                _ctx.RemoveNode(n);
                OnExternalChange();
            }
        };
        actionStrip.Controls.AddRange(new Control[]
        {
            _lblSelNode, _btnUse, _btnConnectSel, _btnStop, _btnRenameSel, _btnDeleteSel,
        });

        // Dock: Fill goes in first, then the strips
        Controls.Add(lvWrap);
        Controls.Add(toolbar);
        Controls.Add(metrics);
        Controls.Add(hero);
        Controls.Add(actionStrip);
        Controls.Add(bottom);

        Load += (_, _) =>
        {
            OnExternalChange();
            StretchFeaturesColumn();
        };
    }

    /// <summary>App version plus the exe's build time — identifies stale binaries.</summary>
    private static string BuildStamp
    {
        get
        {
            string v = System.Reflection.Assembly.GetExecutingAssembly()
                .GetName().Version?.ToString() ?? "0.0.0";
            if (v.EndsWith(".0")) v = v[..^2];
            try
            {
                var t = File.GetLastWriteTime(Path.Combine(AppContext.BaseDirectory, "TsubasaLink.exe"));
                return $"v{v} · built {t:MM-dd HH:mm}";
            }
            catch { return $"v{v}"; }
        }
    }

    /// <summary>Center the window on the current screen (every show transition).</summary>
    public void CenterOnScreen()
    {
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        // Any path that makes the panel visible centers it: tray re-show,
        // restore from a minimized state, first show. The restore path
        // otherwise snaps back to the old off-screen position.
        if (Visible) CenterOnScreen();
    }

    /// <summary>Demo hook: select a non-active row to show selection styling in screenshots.</summary>
    public void DemoSelectSecondRow()
    {
        if (_lv.Items.Count > 1)
        {
            _lv.Items[1].Selected = true;
            _lv.Items[1].Focused = true;
            _lv.Focus();
        }
    }

    /// <summary>Let the Features column absorb any leftover width.</summary>
    private void StretchFeaturesColumn()
    {
        int used = 0;
        for (int i = 0; i < _lv.Columns.Count; i++)
            if (i != 4) used += _lv.Columns[i].Width;
        int rest = _lv.ClientSize.Width - used - 4;
        if (rest > 160) _lv.Columns[4].Width = rest;
    }

    /// <summary>Dark context-menu renderer.</summary>
    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { }

        private sealed class DarkColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected => Theme.SurfaceHi;
            public override Color MenuItemSelectedGradientBegin => Theme.SurfaceHi;
            public override Color MenuItemSelectedGradientEnd => Theme.SurfaceHi;
            public override Color MenuItemBorder => Theme.Border;
            public override Color ToolStripDropDownBackground => Theme.Surface;
            public override Color ImageMarginGradientBegin => Theme.Surface;
            public override Color ImageMarginGradientMiddle => Theme.Surface;
            public override Color ImageMarginGradientEnd => Theme.Surface;
            public override Color SeparatorDark => Theme.Border;
            public override Color SeparatorLight => Theme.Border;
            public override Color MenuBorder => Theme.Border;
        }
    }

    /// <summary>Called by TrayContext on state/node changes (already on the UI thread).</summary>
    public void OnExternalChange()
    {
        if (IsDisposed) return;

        var st = _ctx.State;
        var w = _ctx.LastStatus;

        // Hero
        _lblState.Text = st switch
        {
            AppState.Connected => "●  Connected · " + (w?.Active ?? _ctx.ActiveNode?.Name ?? ""),
            AppState.Connecting => "○  Connecting…",
            AppState.Stopping => "○  Disconnecting…",
            _ => "○  Not connected",
        };
        _lblState.ForeColor = st switch
        {
            AppState.Connected => Theme.Ok,
            AppState.Connecting => Theme.Warn,
            _ => Theme.TextDim,
        };
        _lblModeChip.Text = _ctx.Settings.IsTun
            ? "TUN Global · CN-direct routing built in"
            : $"SOCKS5/HTTP · 127.0.0.1:{_ctx.Settings.SocksPort}";
        _lblModeChip.Visible = st is AppState.Idle or AppState.Connected;

        bool waiting = st == AppState.Connected && w?.WaitingProblem.Length > 0;
        _lblWaiting.Visible = waiting;
        if (waiting) _lblWaiting.Text = "Waiting: " + w!.WaitingProblem;

        UpdateDynamicLabels();
        _btnProbe.Enabled = st == AppState.Connected;

        // Metric cards
        if (st == AppState.Connected && w?.HasStats == true)
        {
            _valRtt.Text = w.RttMs > 0 ? $"{w.RttMs:0}" : "—";
            _valLoss.Text = w.LossPct > 0 ? $"{w.LossPct:0.###}" : "0";
            _valBw.Text = w.BtlBwMbps > 0 ? $"{w.BtlBwMbps:0.#}" : "—";
            _valBytes.Text = $"↑{w.BytesUpMb:0.#}  ↓{w.BytesDownMb:0.#}";
            _valFec.Text = w.Recovered > 0 ? w.Recovered.ToString("#,0") : "0";
        }
        else
        {
            foreach (var v in new[] { _valRtt, _valLoss, _valBw, _valBytes, _valFec })
                v.Text = "—";
        }

        // Bottom bar — always show the app build stamp first, so a stale
        // binary is identifiable at a glance.
        _lblProto.Text = BuildStamp + " · " +
            (ProtocolScheme.IsRegisteredForThisExe()
                ? "tsubasa:// associated"
                : "tsubasa:// not associated (enable in Settings…)")
            + (w?.Version.Length > 0 ? " · core " + w.Version : "");

        // Rebuild only when the node set actually changed — the 2s status
        // poll used to wipe the row selection every tick.
        string fp = (_ctx.ActiveNode?.Name ?? "") + "|" +
            string.Join("|", _ctx.Nodes.Select(n => n.Name + "=" + n.RawUri));
        if (fp != _listFp)
        {
            _listFp = fp;
            RebuildList();
        }
    }

    /// <summary>Rename the selected node (rewrites the link's #name).</summary>
    private void RenameSelected()
    {
        if (SelectedNode() is not { } n) return;
        string? input = ShowInputDialog("Rename node", $"Rename \"{n.Name}\" to:", n.Name);
        if (string.IsNullOrWhiteSpace(input)) return;
        if (!_ctx.RenameNode(n, input.Trim()))
        {
            MessageBox.Show($"Cannot rename to \"{input.Trim()}\" — empty, contains '#', " +
                "or another node already has that name.", "Rename",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _selectedName = input.Trim();
        OnExternalChange();
    }

    /// <summary>Small themed input dialog. Returns null on cancel.</summary>
    private static string? ShowInputDialog(string title, string label, string initial)
    {
        int S(int v) => Theme.S(v);
        string? result = null;
        using var f = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedSingle,
            MaximizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(S(420), S(196)),
            BackColor = Theme.Bg,
            ForeColor = Theme.Text,
            Font = Theme.Base,
            AutoScaleMode = AutoScaleMode.None,
        };
        var lbl = new Label { AutoSize = true, Location = new Point(S(24), S(24)), Text = label };
        Theme.Label(lbl, Theme.TextDim);
        var txt = new TextBox { Location = new Point(S(24), S(60)), Width = S(372) };
        Theme.Input(txt);
        txt.Text = initial;
        txt.SelectionStart = 0;
        txt.SelectionLength = initial.Length;
        var ok = new Button { Text = "OK", Size = new Size(S(110), S(42)), Location = new Point(S(184), S(120)) };
        Theme.Button(ok, primary: true);
        ok.DialogResult = DialogResult.OK;
        var cancel = new Button { Text = "Cancel", Size = new Size(S(110), S(42)), Location = new Point(S(306), S(120)) };
        Theme.Button(cancel);
        cancel.DialogResult = DialogResult.Cancel;
        f.Controls.AddRange(new Control[] { lbl, txt, ok, cancel });
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        if (f.ShowDialog() == DialogResult.OK) result = txt.Text;
        return result;
    }

    /// <summary>The node of the selected row (right-click keeps it in sync too).</summary>
    private TsubasaNode? SelectedNode()
    {
        if (_lv.SelectedItems.Count > 0 && _lv.SelectedItems[0].Tag is TsubasaNode n) return n;
        if (_selectedName is { } name) return _ctx.Nodes.FirstOrDefault(x => x.Name == name);
        return null;
    }

    /// <summary>Hero button and mode segment, refreshed on state and selection changes.</summary>
    private void UpdateDynamicLabels()
    {
        var st = _ctx.State;
        bool selTarget = st == AppState.Idle
            && _selectedName is { } sel
            && sel != _ctx.ActiveNode?.Name
            && _ctx.Nodes.Any(n => n.Name == sel);
        _btnToggle.Text = st switch
        {
            AppState.Connected => "Disconnect",
            AppState.Connecting => "…",
            AppState.Stopping => "…",
            _ => selTarget ? "Connect → " + _selectedName : "Connect",
        };
        _btnToggle.Enabled = !_ctx.IsBusy;

        bool tun = _ctx.Settings.IsTun;
        _btnModeTun.BackColor = tun ? Theme.AccentDim : Theme.Surface;
        _btnModeTun.ForeColor = tun ? Color.White : Theme.TextDim;
        _btnModeSocks.BackColor = !tun ? Theme.AccentDim : Theme.Surface;
        _btnModeSocks.ForeColor = !tun ? Color.White : Theme.TextDim;

        // Selected-node strip
        var selNode = SelectedNode();
        _lblSelNode.Text = selNode == null
            ? "Selected: —"
            : "Selected: " + selNode.Name + (_ctx.ActiveNode?.Name == selNode.Name ? "  (active)" : "");
        bool connected = _ctx.State is AppState.Connected or AppState.Connecting or AppState.Stopping;
        _btnUse.Enabled = selNode != null;
        _btnConnectSel.Enabled = selNode != null && !connected;
        _btnStop.Enabled = connected;
        _btnRenameSel.Enabled = selNode != null;
        _btnDeleteSel.Enabled = selNode != null;
    }

    void RebuildList()
    {
        _lv.BeginUpdate();
        _lv.Items.Clear();
        var act = _ctx.ActiveNode;
        foreach (var n in _ctx.Nodes)
        {
            var item = new ListViewItem(act?.Name == n.Name ? "●" : "")
            {
                Tag = n,
                // per-subitem drawing: never let the control skip cell events
                UseItemStyleForSubItems = false,
            };
            item.SubItems.Add(n.Name);
            item.SubItems.Add(n.Server);
            item.SubItems.Add(n.Transport);
            string feat = n.Obfs ? "obfs=" + n.ObfsPrefix : "";
            if (n.Look.Length > 0) feat += (feat.Length > 0 ? " " : "") + "look=" + n.Look;
            if (n.Via.Length > 0) feat += (feat.Length > 0 ? " " : "") + "via";
            if (n.Ip.Length > 0) feat += (feat.Length > 0 ? " " : "") + "ip=" + n.Ip;
            item.SubItems.Add(feat);
            item.SubItems.Add("");
            _lv.Items.Add(item);
        }
        _lv.EndUpdate();
    }

    async Task UseSelectedAsync()
    {
        if (_lv.SelectedItems.Count == 0) return;
        if (_lv.SelectedItems[0].Tag is TsubasaNode n)
        {
            await _ctx.UseNodeAsync(n.Name);
            OnExternalChange();
            ReselectByName(n.Name);
        }
    }

    /// <summary>Re-select the row of the node just used (rebuild clears selection).</summary>
    private void ReselectByName(string name)
    {
        foreach (ListViewItem it in _lv.Items)
        {
            if (it.Tag is TsubasaNode x && x.Name == name)
            {
                it.Selected = true;
                it.Focused = true;
                break;
            }
        }
    }

    async Task ProbeAsync()
    {
        if (_ctx.State != AppState.Connected) return;
        _btnProbe.Enabled = false;
        _btnProbe.Text = "Probing…";
        try
        {
            var list = await _ctx.ProbeNodesAsync();
            if (list != null)
            {
                foreach (ListViewItem it in _lv.Items)
                {
                    if (it.Tag is not TsubasaNode n) continue;
                    var hit = list.FirstOrDefault(s => s.Name == n.Name);
                    it.SubItems[5].Text = hit == null ? "—" : hit.Ok ? $"{hit.RttMs} ms" : "unreachable";
                }
            }
        }
        finally
        {
            _btnProbe.Text = "Probe";
            _btnProbe.Enabled = _ctx.State == AppState.Connected;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
        }
    }

    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }
}
