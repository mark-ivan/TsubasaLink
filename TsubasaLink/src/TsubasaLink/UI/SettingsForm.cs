using TsubasaLink.Core;
using TsubasaLink.Models;

namespace TsubasaLink.UI;

/// <summary>设置：连接模式、传输参数、本地端口、自启与协议关联。</summary>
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
    private readonly Label _lblNote = new();
    private readonly Button _btnSave = new();
    private readonly Button _btnCancel = new();
    private readonly Button _btnOpenDir = new();

    public SettingsForm(TrayContext ctx)
    {
        _ctx = ctx;
        Text = "设置";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(480, 430);
        Font = new Font("Microsoft YaHei UI", 9F);

        int y = 14;
        var grpMode = new GroupBox
        {
            Text = "连接模式",
            Bounds = new Rectangle(14, y, 452, 78),
        };
        _rbTun.AutoCheck = true;
        _rbTun.Text = "TUN 全局代理（需管理员，应用无需配置）";
        _rbTun.Location = new Point(12, 24);
        _rbTun.AutoSize = true;
        _rbSocks.Text = "SOCKS5/HTTP 本地代理（免提权，浏览器/应用需指向代理）";
        _rbSocks.Location = new Point(12, 50);
        _rbSocks.AutoSize = true;
        grpMode.Controls.AddRange(new Control[] { _rbTun, _rbSocks });
        Controls.Add(grpMode);
        y += 92;

        var grpTune = new GroupBox
        {
            Text = "传输与纠错",
            Bounds = new Rectangle(14, y, 452, 122),
        };
        var lbl1 = new Label
        {
            AutoSize = true,
            Text = "并发路径 paths（弱网推荐 4，仅 UDP 传输生效）",
            Location = new Point(12, 26),
        };
        _numPaths.Minimum = 1;
        _numPaths.Maximum = 16;
        _numPaths.Location = new Point(310, 22);
        _numPaths.Size = new Size(56, 24);
        _chkFec.AutoSize = true;
        _chkFec.Text = "前向纠错 FEC（两端需同时开启，弱网显著提速）";
        _chkFec.Location = new Point(12, 54);
        _chkStreams.AutoSize = true;
        _chkStreams.Text = "TCP 流式承载（需服务端 -streams）";
        _chkStreams.Location = new Point(12, 78);
        var lbl2 = new Label
        {
            AutoSize = true,
            Text = "国内直连 (route.domestic)",
            Location = new Point(12, 104),
        };
        _cboDomestic.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboDomestic.Items.AddRange(new object[] { "cn", "none", "jp", "hk", "us", "sg", "de" });
        _cboDomestic.Location = new Point(310, 100);
        _cboDomestic.Size = new Size(56, 24);
        grpTune.Controls.AddRange(new Control[] { lbl1, _numPaths, _chkFec, _chkStreams, lbl2, _cboDomestic });
        Controls.Add(grpTune);
        y += 136;

        var grpLocal = new GroupBox
        {
            Text = "本地端口与地址",
            Bounds = new Rectangle(14, y, 452, 104),
        };
        var lblSocks = new Label { AutoSize = true, Text = "SOCKS 端口", Location = new Point(12, 26) };
        _numSocksPort.Minimum = 1;
        _numSocksPort.Maximum = 65535;
        _numSocksPort.Location = new Point(110, 22);
        _numSocksPort.Size = new Size(70, 24);
        var lblCtl = new Label { AutoSize = true, Text = "控制端口", Location = new Point(220, 26) };
        _numControlPort.Minimum = 1;
        _numControlPort.Maximum = 65535;
        _numControlPort.Location = new Point(310, 22);
        _numControlPort.Size = new Size(70, 24);
        var lblTun = new Label { AutoSize = true, Text = "TUN 本机地址", Location = new Point(12, 60) };
        _txtTunAddr.Location = new Point(110, 56);
        _txtTunAddr.Size = new Size(130, 24);
        var lblTunHint = new Label
        {
            AutoSize = true,
            Text = "链接带 ip= 时以链接为准",
            ForeColor = Color.DimGray,
            Location = new Point(250, 60),
        };
        grpLocal.Controls.AddRange(new Control[] { lblSocks, _numSocksPort, lblCtl, _numControlPort, lblTun, _txtTunAddr, lblTunHint });
        Controls.Add(grpLocal);
        y += 118;

        var grpSys = new GroupBox
        {
            Text = "系统集成",
            Bounds = new Rectangle(14, y, 452, 96),
        };
        _chkAutoStart.AutoSize = true;
        _chkAutoStart.Text = "随 Windows 启动托盘程序";
        _chkAutoStart.Location = new Point(12, 24);
        _chkAutoConnect.AutoSize = true;
        _chkAutoConnect.Text = "启动后自动连接";
        _chkAutoConnect.Location = new Point(12, 48);
        _chkProtocol.AutoSize = true;
        _chkProtocol.Text = "关联 tsubasa:// 协议（浏览器点击链接即唤起导入）";
        _chkProtocol.Location = new Point(12, 72);
        grpSys.Controls.AddRange(new Control[] { _chkAutoStart, _chkAutoConnect, _chkProtocol });
        Controls.Add(grpSys);
        y += 110;

        _lblNote.AutoSize = true;
        _lblNote.ForeColor = Color.DimGray;
        _lblNote.Location = new Point(16, y);
        _lblNote.MaximumSize = new Size(452, 0);
        _lblNote.Text = "改动在“保存”后立即写入；连接中的参数将在下次连接生效。";
        Controls.Add(_lblNote);
        y += 34;

        _btnSave.Location = new Point(250, y);
        _btnSave.Size = new Size(100, 32);
        _btnSave.Text = "保存";
        _btnSave.Click += async (_, _) => await SaveAsync();

        _btnCancel.Location = new Point(360, y);
        _btnCancel.Size = new Size(100, 32);
        _btnCancel.Text = "取消";
        _btnCancel.Click += (_, _) => Close();

        _btnOpenDir.Location = new Point(14, y);
        _btnOpenDir.Size = new Size(130, 32);
        _btnOpenDir.Text = "打开数据目录";
        _btnOpenDir.Click += (_, _) =>
            System.Diagnostics.Process.Start("explorer.exe", AppPaths.DataDir);

        Controls.AddRange(new Control[] { _btnSave, _btnCancel, _btnOpenDir });

        LoadSettings();
    }

    private void LoadSettings()
    {
        var s = _ctx.Settings;
        if (s.IsTun) _rbTun.Checked = true; else _rbSocks.Checked = true;
        _numPaths.Value = Math.Clamp(s.Paths, 1, 16);
        _chkFec.Checked = s.Fec;
        _chkStreams.Checked = s.Streams;
        _cboDomestic.SelectedIndex = _cboDomestic.Items.Contains(s.Domestic) ? _cboDomestic.Items.IndexOf(s.Domestic) : 0;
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
            // 控制端口变了，换客户端
            _ctx.RecreateControlClient();
        }

        _ctx.UpdateMenu();
        _ctx.RefreshMainForm();

        if (_ctx.State == AppState.Connected && (modeChanged || portChanged))
        {
            Close();
            if (MessageBox.Show("连接模式/端口已变更，需要重连生效。现在重连吗？", "设置",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                await _ctx.StopAsync();
                await _ctx.ConnectAsync();
            }
        }
        else Close();
    }
}
