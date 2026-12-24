using TsubasaLink.Core;
using TsubasaLink.Models;

namespace TsubasaLink.UI;

/// <summary>主面板：连接状态、隧道统计、节点列表与管理。</summary>
public sealed class MainForm : Form
{
    private readonly TrayContext _ctx;

    private readonly Label _lblState = new();
    private readonly Label _lblWaiting = new();
    private readonly Label _lblStats = new();
    private readonly Label _lblProto = new();
    private readonly Button _btnToggle = new();
    private readonly Button _btnProbe = new();
    private readonly Button _btnImport = new();
    private readonly Button _btnSettings = new();
    private readonly ListView _lv = new();
    private bool _allowClose;

    public MainForm(TrayContext ctx)
    {
        _ctx = ctx;
        Text = "翼链 TsubasaLink";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(640, 480);
        Font = new Font("Microsoft YaHei UI", 9F);

        _lblState.AutoSize = true;
        _lblState.Location = new Point(16, 14);
        _lblState.Font = new Font(Font, FontStyle.Bold);

        _lblWaiting.AutoSize = true;
        _lblWaiting.Location = new Point(16, 38);
        _lblWaiting.ForeColor = Color.Firebrick;
        _lblWaiting.Visible = false;

        _lblStats.AutoSize = true;
        _lblStats.Location = new Point(16, 60);
        _lblStats.ForeColor = Color.DimGray;

        _lblProto.AutoSize = true;
        _lblProto.Location = new Point(16, ClientSize.Height - 30);
        _lblProto.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        _lblProto.ForeColor = Color.DimGray;

        _btnToggle.Location = new Point(16, 86);
        _btnToggle.Size = new Size(96, 30);
        _btnToggle.Click += async (_, _) =>
        {
            if (_ctx.State == AppState.Connected) await _ctx.StopAsync();
            else await _ctx.ConnectAsync();
            OnExternalChange();
        };

        _btnProbe.Location = new Point(120, 86);
        _btnProbe.Size = new Size(72, 30);
        _btnProbe.Text = "测速";
        _btnProbe.Click += async (_, _) => await ProbeAsync();

        _btnImport.Location = new Point(200, 86);
        _btnImport.Size = new Size(72, 30);
        _btnImport.Text = "导入…";
        _btnImport.Click += (_, _) => _ctx.OpenImport();

        _btnSettings.Location = new Point(280, 86);
        _btnSettings.Size = new Size(72, 30);
        _btnSettings.Text = "设置…";
        _btnSettings.Click += (_, _) => _ctx.OpenSettings();

        _lv.Location = new Point(16, 124);
        _lv.Size = new Size(608, 310);
        _lv.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Right;
        _lv.View = View.Details;
        _lv.FullRowSelect = true;
        _lv.HideSelection = false;
        _lv.Columns.Add("当前", 46);
        _lv.Columns.Add("名称", 130);
        _lv.Columns.Add("服务器", 160);
        _lv.Columns.Add("传输", 78);
        _lv.Columns.Add("特性", 110);
        _lv.Columns.Add("延迟", 70);
        _lv.DoubleClick += async (_, _) => await UseSelectedAsync();
        var cm = new ContextMenuStrip();
        var miUse = new ToolStripMenuItem("使用此节点");
        miUse.Click += async (_, _) => await UseSelectedAsync();
        var miCopy = new ToolStripMenuItem("复制链接");
        miCopy.Click += (_, _) =>
        {
            if (_lv.SelectedItems.Count > 0 && _ctx.Nodes.Count > _lv.SelectedItems[0].Index)
                Clipboard.SetText(_ctx.Nodes[_lv.SelectedItems[0].Index].RawUri);
        };
        var miDel = new ToolStripMenuItem("删除节点");
        miDel.Click += (_, _) =>
        {
            if (_lv.SelectedItems.Count == 0) return;
            var n = _ctx.Nodes[_lv.SelectedItems[0].Index];
            if (MessageBox.Show($"删除节点 {n.Name}？", "确认", MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                _ctx.RemoveNode(n);
                OnExternalChange();
            }
        };
        cm.Items.AddRange(new ToolStripItem[] { miUse, miCopy, miDel });
        _lv.ContextMenuStrip = cm;

        Controls.AddRange(new Control[]
        {
            _lblState, _lblWaiting, _lblStats, _lblProto,
            _btnToggle, _btnProbe, _btnImport, _btnSettings, _lv,
        });
        Load += (_, _) => OnExternalChange();
    }

    /// <summary>TrayContext 在状态/节点变化时调用（已在 UI 线程）。</summary>
    public void OnExternalChange()
    {
        if (IsDisposed) return;

        var st = _ctx.State;
        _lblState.Text = st switch
        {
            AppState.Connected => _ctx.ConnectLabel() + " · " + (_ctx.LastStatus?.Active ?? _ctx.ActiveNode?.Name ?? ""),
            AppState.Connecting => "连接中…",
            AppState.Stopping => "正在断开…",
            _ => "未连接",
        };
        _lblState.ForeColor = st switch
        {
            AppState.Connected => Color.Green,
            AppState.Connecting => Color.DarkOrange,
            _ => Color.DimGray,
        };

        var w = _ctx.LastStatus;
        bool waiting = st == AppState.Connected && w?.WaitingProblem.Length > 0;
        _lblWaiting.Visible = waiting;
        if (waiting) _lblWaiting.Text = "等待：" + w!.WaitingProblem;

        if (st == AppState.Connected && w?.HasStats == true)
        {
            _lblStats.Text =
                $"延迟 {w.RttMs:0} ms（最低 {w.MinRttMs:0}） · 丢包 {w.LossPct:0.###}% · " +
                $"带宽 ≈{w.BtlBwMbps:0.#} Mbit/s · ↑{w.BytesUpMb:0.#} MB ↓{w.BytesDownMb:0.#} MB · " +
                $"FEC 修复 {w.Recovered:#,0} 包{(w.Secured ? " · 抗量子已启用" : "")}";
        }
        else
        {
            var n = _ctx.ActiveNode;
            _lblStats.Text = n == null
                ? "还没有节点 — 点击“导入…”粘贴 tsubasa:// 链接或订阅地址"
                : $"当前节点：{n.Name} · {n.Server} · transport={n.Transport}" +
                  (n.Via.Length > 0 ? " · 中继链" : "") +
                  (n.Ip.Length > 0 ? " · 指定地址 " + n.Ip : "");
        }

        _btnToggle.Text = st == AppState.Connected ? "断开" : st == AppState.Connecting ? "…" : "连接";
        _btnToggle.Enabled = !_ctx.IsBusy;
        _btnProbe.Enabled = st == AppState.Connected;

        _lblProto.Text = ProtocolScheme.IsRegisteredForThisExe()
            ? "tsubasa:// 链接已关联本程序（浏览器点击可唤起导入）"
            : "tsubasa:// 链接未关联 — 在“设置…”中开启一键导入";

        RebuildList();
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
        }
    }

    async Task ProbeAsync()
    {
        if (_ctx.State != AppState.Connected) return;
        _btnProbe.Enabled = false;
        _btnProbe.Text = "测速中…";
        try
        {
            var list = await _ctx.ProbeNodesAsync();
            if (list != null)
            {
                foreach (ListViewItem it in _lv.Items)
                {
                    if (it.Tag is not TsubasaNode n) continue;
                    var hit = list.FirstOrDefault(s => s.Name == n.Name);
                    it.SubItems[5].Text = hit == null ? "—" : hit.Ok ? $"{hit.RttMs} ms" : "不可达";
                }
            }
        }
        finally
        {
            _btnProbe.Text = "测速";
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
