using System.Drawing;

namespace TsubasaLink.UI;

/// <summary>
/// 深色主题：颜色、字体与控件美化，三处窗体共用。
/// </summary>
internal static class Theme
{
    // ── 调色板 ────────────────────────────────────────────────────────────────
    public static readonly Color Bg        = Color.FromArgb(23, 27, 38);    // 窗口底
    public static readonly Color Hero      = Color.FromArgb(30, 37, 58);    // 顶部状态条
    public static readonly Color Surface   = Color.FromArgb(31, 37, 52);    // 卡片/面板
    public static readonly Color SurfaceHi = Color.FromArgb(40, 48, 68);   // 悬浮高亮 / 表头
    public static readonly Color Border    = Color.FromArgb(52, 62, 86);
    public static readonly Color Text      = Color.FromArgb(233, 237, 245);
    public static readonly Color TextDim   = Color.FromArgb(146, 157, 181);
    public static readonly Color Accent    = Color.FromArgb(84, 128, 255);  // tsubasa 蓝
    public static readonly Color AccentHi  = Color.FromArgb(108, 148, 255);
    public static readonly Color AccentDim = Color.FromArgb(58, 82, 158);   // 选中行
    public static readonly Color Ok        = Color.FromArgb(76, 200, 152);
    public static readonly Color Warn      = Color.FromArgb(235, 176, 88);
    public static readonly Color Err       = Color.FromArgb(235, 108, 118);
    public static readonly Color InputBg   = Color.FromArgb(19, 23, 33);

    // ── 字体（英文界面，Segoe UI）───────────────────────────────────────────
    public static readonly Font H1    = new("Segoe UI", 18F, FontStyle.Bold);
    public static readonly Font H2    = new("Segoe UI", 13F, FontStyle.Bold);
    public static readonly Font Base  = new("Segoe UI", 11F);
    public static readonly Font Value = new("Segoe UI", 15F, FontStyle.Bold);
    public static readonly Font Small = new("Segoe UI", 9.75F);
    public static readonly Font Mono  = new("Consolas", 12F);

    // ── 通用样式 ────────────────────────────────────────────────────────────

    public static void Window(Form f)
    {
        f.BackColor = Bg;
        f.ForeColor = Text;
        f.Font = Base;
    }

    /// <summary>primary: 蓝底白字（主操作）；subtle: 无底灰字（弱操作）；默认: 卡片底描边。</summary>
    public static void Button(Button b, bool primary = false, bool subtle = false)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.Cursor = Cursors.Hand;
        b.TabStop = false;
        var area = b.FlatAppearance;
        if (primary)
        {
            b.BackColor = Accent; b.ForeColor = Color.White;
            area.BorderSize = 0;
            area.MouseOverBackColor = AccentHi;
            area.MouseDownBackColor = AccentDim;
        }
        else if (subtle)
        {
            b.BackColor = Bg; b.ForeColor = TextDim;
            area.BorderSize = 0;
            area.MouseOverBackColor = SurfaceHi;
            area.MouseDownBackColor = SurfaceHi;
        }
        else
        {
            b.BackColor = Surface; b.ForeColor = Text;
            area.BorderColor = Border; area.BorderSize = 1;
            area.MouseOverBackColor = SurfaceHi;
            area.MouseDownBackColor = SurfaceHi;
        }
    }

    public static void Input(TextBox t)
    {
        t.BackColor = InputBg;
        t.ForeColor = Text;
        t.BorderStyle = BorderStyle.FixedSingle;
        t.Font = Base;
    }

    public static void Label(Label l, Color? fore = null, Font? font = null)
    {
        l.BackColor = Color.Transparent;
        l.ForeColor = fore ?? Text;
        l.Font = font ?? Base;
    }

    /// <summary>数值卡片：暗色面板 + 顶部小标题 + 大号数值。</summary>
    public static Panel Card(string title, out Label value, int w, int h)
    {
        var p = new Panel
        {
            Size = new Size(w, h),
            BackColor = Surface,
        };
        var head = new Label
        {
            AutoSize = true,
            Location = new Point(16, 12),
            Text = title,
        };
        Label(head, TextDim, Small);
        value = new Label
        {
            AutoSize = true,
            Location = new Point(16, 44),
            Text = "—",
        };
        Label(value, Text, Value);
        p.Controls.AddRange(new Control[] { head, value });
        return p;
    }

    /// <summary>双缓冲（ListView 自绘防闪烁用）。</summary>
    public static void DoubleBuffer(Control c)
    {
        typeof(Control)
            .GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(c, true, null);
    }

    /// <summary>自绘单元格内边距。</summary>
    public static Rectangle Pad(Rectangle b, int left = 8)
        => new(b.X + left, b.Y, b.Width - left, b.Height);

    // ── DPI 缩放（坐标按逻辑 96dpi 设计，乘以当前监视器缩放）───────────────

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [System.Runtime.InteropServices.DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmon, uint type, out uint dx, out uint dy);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    /// <summary>当前监视器的 DPI 缩放因子（2.0 = 200%）。失败返回 1。</summary>
    public static float DpiFactor()
    {
        try
        {
            var p = Cursor.Position;
            var mon = MonitorFromPoint(new POINT { X = p.X, Y = p.Y }, 2 /*MONITOR_DEFAULTTONEAREST*/);
            if (mon != IntPtr.Zero && GetDpiForMonitor(mon, 0 /*EFFECTIVE*/, out uint dx, out _) == 0)
                return Math.Max(1f, dx / 96f);
        }
        catch { }
        return 1f;
    }

    /// <summary>把 96dpi 设计值按当前 DPI 放大。</summary>
    public static int S(int v) => (int)Math.Round(v * DpiFactor());
}
