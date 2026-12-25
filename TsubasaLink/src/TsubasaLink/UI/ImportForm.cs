using System.Drawing;
using TsubasaLink.Core;
using TsubasaLink.Models;

namespace TsubasaLink.UI;

/// <summary>Import dialog (dark theme): paste one or more tsubasa:// links, or a subscription URL.</summary>
public sealed class ImportForm : Form
{
    private readonly TrayContext _ctx;

    private readonly TextBox _txt = new();
    private readonly Button _btnImport = new();
    private readonly Button _btnSub = new();
    private readonly Button _btnPaste = new();
    private readonly Button _btnClose = new();
    private readonly Label _lblSaved = new();

    public ImportForm(TrayContext ctx)
    {
        _ctx = ctx;
        Text = "Import Nodes";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Theme.Window(this);
        AutoScaleMode = AutoScaleMode.None;

        // DPI 缩放：所有坐标按 96dpi 设计，实际乘以当前缩放因子
        int S(int v) => Theme.S(v);
        int W = S(860), H = S(600);
        ClientSize = new Size(W, H);

        var title = new Label { AutoSize = true, Location = new Point(S(32), S(26)), Text = "Import Nodes" };
        Theme.Label(title, Theme.Text, Theme.H1);
        var sub = new Label
        {
            AutoSize = true,
            Location = new Point(S(32), S(68)),
            MaximumSize = new Size(S(800), 0),
            Text = "Paste tsubasa:// node links, one per line. Pasting the whole server output is fine — " +
                   "lines like \"name  tsubasa://…\" are extracted automatically.",
        };
        Theme.Label(sub, Theme.TextDim, Theme.Base);

        _txt.Multiline = true;
        _txt.ScrollBars = ScrollBars.Vertical;
        _txt.Location = new Point(S(32), S(112));
        _txt.Size = new Size(W - S(64), H - S(316));
        _txt.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _txt.PlaceholderText = "tsubasa://password@server:port?obfs=tls#NodeName";
        Theme.Input(_txt);
        _txt.Font = Theme.Mono;

        int btnY = H - S(156);
        Theme.Button(_btnPaste);
        _btnPaste.Text = "Paste";
        _btnPaste.Size = new Size(S(120), S(50));
        _btnPaste.Location = new Point(S(32), btnY);
        _btnPaste.Click += (_, _) =>
        {
            if (Clipboard.ContainsText())
                _txt.Text = Clipboard.GetText().Trim();
        };

        Theme.Button(_btnImport, primary: true);
        _btnImport.Text = "Import Links";
        _btnImport.Font = Theme.H2;
        _btnImport.Size = new Size(S(190), S(50));
        _btnImport.Location = new Point(S(168), btnY);
        _btnImport.Click += (_, _) => TryImport(showResult: true);

        Theme.Button(_btnSub);
        _btnSub.Text = "Import as Subscription";
        _btnSub.Size = new Size(S(230), S(50));
        _btnSub.Location = new Point(S(378), btnY);
        _btnSub.Click += async (_, _) => await ImportSubscriptionAsync();

        Theme.Button(_btnClose, subtle: true);
        _btnClose.Text = "Close";
        _btnClose.Size = new Size(S(110), S(50));
        _btnClose.Location = new Point(W - S(154), btnY);
        _btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnClose.Click += (_, _) => Close();

        Theme.Label(_lblSaved, Theme.TextDim, Theme.Small);
        _lblSaved.AutoSize = true;
        _lblSaved.Location = new Point(S(32), H - S(70));
        _lblSaved.Text = _ctx.Settings.SubscriptionUrl.Length > 0
            ? "Saved subscription: " + _ctx.Settings.SubscriptionUrl
            : "(A subscription is a URL serving a list of tsubasa:// links, plain or base64-wrapped.)";

        Controls.AddRange(new Control[]
        {
            title, sub, _txt, _btnPaste, _btnImport, _btnSub, _btnClose, _lblSaved,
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
            // Server -link peers output is "name  tsubasa://…": extract the link part.
            if (!s.StartsWith("tsubasa://", StringComparison.OrdinalIgnoreCase)
                && s.Contains("tsubasa://", StringComparison.Ordinal))
            {
                s = s[s.IndexOf("tsubasa://", StringComparison.Ordinal)..];
            }
            if (!s.StartsWith("tsubasa://", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"Line {lineNo}: not a tsubasa:// link");
                continue;
            }
            if (TsubasaNode.TryParse(s, out var n, out string err)) parsed.Add(n);
            else errors.Add($"Line {lineNo}: {err}");
        }
        if (parsed.Count == 0)
        {
            if (showResult)
                MessageBox.Show(errors.Count > 0
                    ? "No importable nodes:\n" + string.Join("\n", errors.Take(8))
                    : "Paste a tsubasa:// link first.", "Import",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        int added = _ctx.ImportNodes(parsed, makeActive: true);
        _ctx.UpdateMenu();
        _ctx.RefreshMainForm();
        if (showResult)
        {
            string msg = $"Imported: {added} new node(s)" +
                         (parsed.Count > added ? $" ({parsed.Count - added} already present)" : "") +
                         (errors.Count > 0 ? "\n\nIgnored lines:\n" + string.Join("\n", errors.Take(8)) : "");
            if (added > 0 && _ctx.State == AppState.Idle &&
                MessageBox.Show(msg + "\n\nConnect now?", "Import",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                Close();
                _ = _ctx.ConnectAsync();
                return;
            }
            MessageBox.Show(msg, "Import", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            MessageBox.Show("Enter a subscription URL (http/https) in the text box.", "Subscription",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _btnSub.Enabled = false;
        _btnSub.Text = "Fetching…";
        try
        {
            var (added, err) = await _ctx.UpdateSubscriptionAsync(url);
            if (err.Length > 0)
            {
                MessageBox.Show(err, "Subscription", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            _ctx.UpdateMenu();
            _ctx.RefreshMainForm();
            MessageBox.Show($"Subscription imported: {added} new node(s) (duplicates skipped).", "Subscription",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }
        finally
        {
            _btnSub.Enabled = true;
            _btnSub.Text = "Import as Subscription";
        }
    }
}
