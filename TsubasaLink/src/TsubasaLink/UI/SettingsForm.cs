using System.Drawing;
using TsubasaLink.Core;
using TsubasaLink.Models;

namespace TsubasaLink.UI;

/// <summary>Settings (dark theme): Connection Mode / Transport &amp; FEC / Local Ports / System, as cards.</summary>
public sealed class SettingsForm : Form
{
    private readonly TrayContext _ctx;

    private readonly RadioButton _rbTun = new();
    private readonly RadioButton _rbSocks = new();
    private readonly NumericUpDown _numPaths = new();
    private readonly CheckBox _chkFec = new();
    private readonly CheckBox _chkStreams = new();
    private readonly ComboBox _cboDomestic = new();
    private readonly NumericUpDown _numSocksPort = new();
    private readonly NumericUpDown _numControlPort = new();
    private readonly TextBox _txtTunAddr = new();
    private readonly CheckBox _chkAutoStart = new();
    private readonly CheckBox _chkAutoConnect = new();
    private readonly CheckBox _chkProtocol = new();
    private readonly Button _btnSave = new();
    private readonly Button _btnCancel = new();
    private readonly Button _btnOpenDir = new();

    public SettingsForm(TrayContext ctx)
    {
        _ctx = ctx;
        Text = "Settings";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Theme.Window(this);
        AutoScaleMode = AutoScaleMode.None;

        // DPI 缩放：所有坐标按 96dpi 设计，实际乘以当前缩放因子
        int S(int v) => Theme.S(v);
        int W = S(880), H = S(900);
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        W = Math.Min(W, wa.Width - S(40));
        H = Math.Min(H, wa.Height - S(40));
        ClientSize = new Size(W, H);

        var content = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Theme.Bg,
            Padding = new Padding(S(28), S(24), S(28), S(8)),
        };
        int y = 0;
        int CardW = S(824);

        // Card 1: Connection mode
        var c1 = CardPanel("Connection Mode", CardW, S(150));
        StyleRadio(_rbTun, "TUN Global — all traffic, zero app setup (one UAC prompt per connect)", new Point(S(22), S(60)));
        StyleRadio(_rbSocks, "SOCKS5/HTTP local proxy — no admin; apps point at 127.0.0.1:port", new Point(S(22), S(104)));
        c1.Controls.AddRange(new Control[] { _rbTun, _rbSocks });
        c1.Location = new Point(S(28), y); y += c1.Height + S(18);
        content.Controls.Add(c1);

        // Card 2: Transport & FEC
        var c2 = CardPanel("Transport & FEC", CardW, S(196));
        var l1 = MkLabel("Parallel paths (4 recommended on lossy links; UDP only)", new Point(S(22), S(62)));
        _numPaths.Minimum = 1;
        _numPaths.Maximum = 16;
        _numPaths.Location = new Point(S(620), S(58));
        _numPaths.Size = new Size(S(72), S(30));
        StyleNum(_numPaths);
        var l2 = MkLabel("Direct for country (route.domestic)", new Point(S(22), S(154)));
        _cboDomestic.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboDomestic.Items.AddRange(new object[] { "cn", "none", "jp", "hk", "us", "sg", "de" });
        _cboDomestic.Location = new Point(S(620), S(150));
        _cboDomestic.Size = new Size(S(72), S(30));
        _cboDomestic.FlatStyle = FlatStyle.Flat;
        _cboDomestic.BackColor = Theme.InputBg;
        _cboDomestic.ForeColor = Theme.Text;
        StyleCheck(_chkFec, "Forward error correction — enable on BOTH ends", new Point(S(22), S(102)));
        StyleCheck(_chkStreams, "TCP as streams (server must run -streams)", new Point(S(22), S(128)));
        c2.Controls.AddRange(new Control[] { l1, _numPaths, _chkFec, _chkStreams, l2, _cboDomestic });
        c2.Location = new Point(S(28), y); y += c2.Height + S(18);
        content.Controls.Add(c2);

        // Card 3: Local ports & address
        var c3 = CardPanel("Local Ports & Address", CardW, S(164));
        var l3 = MkLabel("SOCKS port", new Point(S(22), S(62)));
        _numSocksPort.Minimum = 1;
        _numSocksPort.Maximum = 65535;
        _numSocksPort.Location = new Point(S(200), S(58));
        _numSocksPort.Size = new Size(S(100), S(30));
        StyleNum(_numSocksPort);
        var l4 = MkLabel("Control port", new Point(S(340), S(62)));
        _numControlPort.Minimum = 1;
        _numControlPort.Maximum = 65535;
        _numControlPort.Location = new Point(S(520), S(58));
        _numControlPort.Size = new Size(S(100), S(30));
        StyleNum(_numControlPort);
        var l5 = MkLabel("TUN local address", new Point(S(22), S(120)));
        _txtTunAddr.Location = new Point(S(200), S(116));
        _txtTunAddr.Size = new Size(S(180), S(30));
        Theme.Input(_txtTunAddr);
        var l6 = MkLabel("link ip= overrides", new Point(S(400), S(120)));
        l6.Font = Theme.Small;
        c3.Controls.AddRange(new Control[] { l3, _numSocksPort, l4, _numControlPort, l5, _txtTunAddr, l6 });
        c3.Location = new Point(S(28), y); y += c3.Height + S(18);
        content.Controls.Add(c3);

        // Card 4: System integration
        var c4 = CardPanel("System Integration", CardW, S(214));
        StyleCheck(_chkAutoStart, "Start with Windows (tray only)", new Point(S(22), S(62)));
        StyleCheck(_chkAutoConnect, "Connect automatically at start", new Point(S(22), S(98)));
        StyleCheck(_chkProtocol, "Associate tsubasa:// protocol — browser link click-to-import", new Point(S(22), S(134)));
        var l7 = MkLabel("Changes are saved immediately; parameters apply on the next connect.", new Point(S(22), S(166)));
        l7.Font = Theme.Small;
        c4.Controls.AddRange(new Control[] { _chkAutoStart, _chkAutoConnect, _chkProtocol, l7 });
        c4.Location = new Point(S(28), y); y += c4.Height + S(14);
        content.Controls.Add(c4);
        content.AutoScrollMinSize = new Size(CardW + S(56), y);

        // Bottom buttons (docked — never clipped)
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = S(76), BackColor = Theme.Bg };
        Theme.Button(_btnOpenDir);
        _btnOpenDir.Text = "Open Data Folder";
        _btnOpenDir.Size = new Size(S(170), S(46));
        _btnOpenDir.Location = new Point(S(28), S(14));
        _btnOpenDir.Click += (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", AppPaths.DataDir);
        Theme.Button(_btnCancel);
        _btnCancel.Text = "Close";
        _btnCancel.Size = new Size(S(120), S(46));
        _btnCancel.Location = new Point(W - S(268), S(14));
        _btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        _btnCancel.Click += (_, _) => Close();
        Theme.Button(_btnSave, primary: true);
        _btnSave.Text = "Save";
        _btnSave.Font = Theme.H2;
        _btnSave.Size = new Size(S(140), S(46));
        _btnSave.Location = new Point(W - S(140), S(14));
        _btnSave.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _btnSave.Click += async (_, _) => await SaveAsync();
        bottom.Controls.AddRange(new Control[] { _btnOpenDir, _btnCancel, _btnSave });

        Controls.Add(content);
        Controls.Add(bottom);

        LoadSettings();
    }

    // ── Small builders ────────────────────────────────────────────────────────

    private static Panel CardPanel(string title, int w, int h)
    {
        var p = new Panel
        {
            Size = new Size(w, h),
            BackColor = Theme.Surface,
        };
        var head = new Label { AutoSize = true, Location = new Point(22, 18), Text = title };
        Theme.Label(head, Theme.TextDim, Theme.Small);
        p.Controls.Add(head);
        return p;
    }

    private static Label MkLabel(string text, Point loc)
    {
        var l = new Label { AutoSize = true, Location = loc, Text = text };
        Theme.Label(l, Theme.Text, Theme.Base);
        return l;
    }

    private static void StyleRadio(RadioButton r, string text, Point loc)
    {
        r.AutoSize = true;
        r.Location = loc;
        r.Text = text;
        r.ForeColor = Theme.Text;
        r.BackColor = Theme.Surface;
        r.Font = Theme.Base;
        r.Cursor = Cursors.Hand;
    }

    private static void StyleCheck(CheckBox c, string text, Point loc)
    {
        c.AutoSize = true;
        c.Location = loc;
        c.Text = text;
        c.ForeColor = Theme.Text;
        c.BackColor = Theme.Surface;
        c.Font = Theme.Base;
        c.Cursor = Cursors.Hand;
    }

    private static void StyleNum(NumericUpDown n)
    {
        n.BackColor = Theme.InputBg;
        n.ForeColor = Theme.Text;
        n.BorderStyle = BorderStyle.FixedSingle;
        n.Font = Theme.Base;
        n.TextAlign = HorizontalAlignment.Center;
    }

    // ── Load / save ──────────────────────────────────────────────────────────

    private void LoadSettings()
    {
        var s = _ctx.Settings;
        if (s.IsTun) _rbTun.Checked = true; else _rbSocks.Checked = true;
        _numPaths.Value = Math.Clamp(s.Paths, 1, 16);
        _chkFec.Checked = s.Fec;
        _chkStreams.Checked = s.Streams;
        _cboDomestic.SelectedIndex = _cboDomestic.Items.Contains(s.Domestic)
            ? _cboDomestic.Items.IndexOf(s.Domestic) : 0;
        _numSocksPort.Value = s.SocksPort;
        _numControlPort.Value = s.ControlPort;
        _txtTunAddr.Text = s.TunAddr;
        _chkAutoStart.Checked = AutoStart.IsEnabled();
        _chkAutoConnect.Checked = s.AutoConnect;
        _chkProtocol.Checked = ProtocolScheme.IsRegisteredForThisExe();
    }

    private async Task SaveAsync()
    {
        var s = _ctx.Settings;
        bool modeChanged = (_rbTun.Checked ? "tun" : "socks") != s.Mode;
        bool portChanged = (int)_numControlPort.Value != s.ControlPort;
        s.Mode = _rbTun.Checked ? "tun" : "socks";
        s.Paths = (int)_numPaths.Value;
        s.Fec = _chkFec.Checked;
        s.Streams = _chkStreams.Checked;
        s.Domestic = _cboDomestic.Text;
        s.SocksPort = (int)_numSocksPort.Value;
        s.ControlPort = (int)_numControlPort.Value;
        s.TunAddr = _txtTunAddr.Text.Trim().Length > 0 ? _txtTunAddr.Text.Trim() : "10.9.0.2/24";
        s.AutoConnect = _chkAutoConnect.Checked;
        s.Save(AppPaths.SettingsPath);

        AutoStart.Set(_chkAutoStart.Checked);
        if (_chkProtocol.Checked) ProtocolScheme.Register();
        else if (ProtocolScheme.IsRegisteredForThisExe()) ProtocolScheme.Unregister();

        if (portChanged)
        {
            // Control port changed: rebuild the client
            _ctx.RecreateControlClient();
        }

        _ctx.UpdateMenu();
        _ctx.RefreshMainForm();

        if (_ctx.State == AppState.Connected && (modeChanged || portChanged))
        {
            Close();
            if (MessageBox.Show("Mode/port changed — reconnect now?", "Settings",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                await _ctx.StopAsync();
                await _ctx.ConnectAsync();
            }
        }
        else Close();
    }
}
