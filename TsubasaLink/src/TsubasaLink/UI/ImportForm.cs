using TsubasaLink.Core;
using TsubasaLink.Models;

namespace TsubasaLink.UI;

/// <summary>
/// 导入对话框：粘贴一个或多个 tsubasa:// 链接（每行一个），或填订阅地址。
/// </summary>
public sealed class ImportForm : Form
{
    private readonly TrayContext _ctx;

    private readonly TextBox _txt = new();
    private readonly Button _btnImport = new();
    private readonly Button _btnSub = new();
    private readonly Button _btnPaste = new();
    private readonly Button _btnClose = new();
    private readonly Label _lblHint = new();

    public ImportForm(TrayContext ctx)
    {
        _ctx = ctx;
        Text = "导入节点";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 300);
        Font = new Font("Microsoft YaHei UI", 9F);

        _lblHint.AutoSize = true;
        _lblHint.Location = new Point(14, 12);
        _lblHint.Text = "粘贴 tsubasa:// 节点链接（每行一个），或最下面填订阅地址：";

        _txt.Multiline = true;
        _txt.ScrollBars = ScrollBars.Vertical;
        _txt.Location = new Point(14, 36);
        _txt.Size = new Size(532, 170);
        _txt.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        _txt.PlaceholderText = "tsubasa://密码@服务器:端口?obfs=tls#节点名";

        _btnPaste.Location = new Point(14, 214);
        _btnPaste.Size = new Size(88, 30);
        _btnPaste.Text = "从剪贴板";
        _btnPaste.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        _btnPaste.Click += (_, _) =>
        {
            if (Clipboard.ContainsText())
                _txt.Text = Clipboard.GetText().Trim();
        };

        _btnImport.Location = new Point(110, 214);
        _btnImport.Size = new Size(120, 30);
        _btnImport.Text = "导入链接";
        _btnImport.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        _btnImport.Click += (_, _) => TryImport(showResult: true);

        _btnSub.Location = new Point(238, 214);
        _btnSub.Size = new Size(120, 30);
        _btnSub.Text = "按订阅地址导入";
        _btnSub.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        _btnSub.Click += async (_, _) => await ImportSubscriptionAsync();

        _btnClose.Location = new Point(470, 214);
        _btnClose.Size = new Size(76, 30);
        _btnClose.Text = "关闭";
        _btnClose.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        _btnClose.Click += (_, _) => Close();

        var lblSub = new Label
        {
            AutoSize = true,
            Location = new Point(14, 254),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            ForeColor = Color.DimGray,
            Text = _ctx.Settings.SubscriptionUrl.Length > 0
                ? "已存订阅：" + _ctx.Settings.SubscriptionUrl
                : "（订阅 = 服务端发布的一组 tsubasa:// 链接，支持 base64 包裹格式）",
        };

        Controls.AddRange(new Control[]
        {
            _lblHint, _txt, _btnPaste, _btnImport, _btnSub, _btnClose, lblSub,
        });
        ActiveControl = _txt;
    }

    private void TryImport(bool showResult)
    {
        var parsed = new List<TsubasaNode>();
        var errors = new List<string>();
        int lineNo = 0;
        foreach (var line in _txt.Text.Split('\n', '\r'))
        {
            var s = line.Trim();
            if (s.Length == 0) continue;
            lineNo++;
            // 服务端 -link 的 peers 输出每行是 “名字  tsubasa://…”：
            // 从行中截取链接部分，让用户可以整段复制粘贴。
            if (!s.StartsWith("tsubasa://", StringComparison.OrdinalIgnoreCase)
                && s.Contains("tsubasa://", StringComparison.Ordinal))
            {
                s = s[s.IndexOf("tsubasa://", StringComparison.Ordinal)..];
            }
            if (!s.StartsWith("tsubasa://", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"第 {lineNo} 行不是 tsubasa:// 链接");
                continue;
            }
            if (TsubasaNode.TryParse(s, out var n, out string err)) parsed.Add(n);
            else errors.Add($"第 {lineNo} 行：{err}");
        }
        if (parsed.Count == 0)
        {
            if (showResult)
                MessageBox.Show(errors.Count > 0
                    ? "没有可导入的节点：\n" + string.Join("\n", errors.Take(8))
                    : "请先粘贴 tsubasa:// 链接", "导入", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        int added = _ctx.ImportNodes(parsed, makeActive: true);
        _ctx.UpdateMenu();
        _ctx.RefreshMainForm();
        if (showResult)
        {
            string msg = $"导入成功：新增 {added} 个节点" +
                         (parsed.Count > added ? $"（{parsed.Count - added} 个已存在）" : "") +
                         (errors.Count > 0 ? "\n\n以下行被忽略：\n" + string.Join("\n", errors.Take(8)) : "");
            if (added > 0 && _ctx.State == AppState.Idle &&
                MessageBox.Show(msg + "\n\n是否立即连接？", "导入",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                Close();
                _ = _ctx.ConnectAsync();
                return;
            }
            MessageBox.Show(msg, "导入", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        if (errors.Count == 0) Close();
    }

    private async Task ImportSubscriptionAsync()
    {
        var url = _txt.Text.Trim();
        if (url.Length == 0 ||
            (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
             !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show("请在文本框中填入订阅地址（http/https 开头）", "订阅",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _btnSub.Enabled = false;
        _btnSub.Text = "获取中…";
        try
        {
            var (added, err) = await _ctx.UpdateSubscriptionAsync(url);
            if (err.Length > 0)
            {
                MessageBox.Show(err, "订阅", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            _ctx.UpdateMenu();
            _ctx.RefreshMainForm();
            MessageBox.Show($"订阅已导入：新增 {added} 个节点（重复的已忽略）", "订阅",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }
        finally
        {
            _btnSub.Enabled = true;
            _btnSub.Text = "按订阅地址导入";
        }
    }
}
