using System.Text.Json;
using System.Text.Json.Serialization;

namespace TsubasaLink.Models;

/// <summary>应用设置（%APPDATA%\TsubasaLink\settings.json）。节点以原始 tsubasa:// URI 形式保存。</summary>
public sealed class AppSettings
{
    /// <summary>"tun"（全局，需管理员）| "socks"（本地代理，免提权）</summary>
    public string Mode { get; set; } = "tun";

    /// <summary>节点原始链接列表（导入顺序即显示顺序）。</summary>
    public List<string> Nodes { get; set; } = new();

    /// <summary>当前使用的节点名；空 = 用第一个。</summary>
    public string Active { get; set; } = "";

    public string SubscriptionUrl { get; set; } = "";

    /// <summary>并发路径数（仅 UDP 传输生效）；官方推荐弱网 4。</summary>
    public int Paths { get; set; } = 4;

    /// <summary>前向纠错（两端都要开）。</summary>
    public bool Fec { get; set; } = true;

    /// <summary>TCP 走流式承载（要求服务端 -streams）。</summary>
    public bool Streams { get; set; } = true;

    /// <summary>国内地址直连（route.domestic）；"none" 关闭。</summary>
    public string Domestic { get; set; } = "cn";

    public int ControlPort { get; set; } = 9301;
    public int SocksPort { get; set; } = 1080;

    /// <summary>TUN 模式本机隧道地址；链接带 ip= 参数时以链接为准。</summary>
    public string TunAddr { get; set; } = "10.9.0.2/24";

    /// <summary>随 Windows 启动托盘程序（不自动连接）。</summary>
    public bool AutoStart { get; set; }

    /// <summary>托盘程序启动后自动连接。</summary>
    public bool AutoConnect { get; set; }

    [JsonIgnore]
    public bool IsTun => Mode == "tun";

    // ── 持久化 ───────────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path));
                if (s != null) { s.Normalize(); return s; }
            }
        }
        catch { /* 损坏的设置文件回退默认值 */ }
        var fresh = new AppSettings();
        fresh.Normalize();
        return fresh;
    }

    public void Save(string path)
    {
        Normalize();
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOpts));
    }

    void Normalize()
    {
        if (Mode != "tun" && Mode != "socks") Mode = "tun";
        if (Paths is < 1 or > 16) Paths = 4;
        if (ControlPort is < 1 or > 65535) ControlPort = 9301;
        if (SocksPort is < 1 or > 65535) SocksPort = 1080;
        Domestic = Domestic.Trim().ToLowerInvariant();
        if (Domestic.Length == 0) Domestic = "cn";
        if (TunAddr.Trim().Length == 0) TunAddr = "10.9.0.2/24";
        Nodes ??= new List<string>();
    }
}
