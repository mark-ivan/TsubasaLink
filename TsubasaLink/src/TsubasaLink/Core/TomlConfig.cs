using TsubasaLink.Models;

namespace TsubasaLink.Core;

/// <summary>
/// 为官方内核 yamabiko 生成 yamabiko.toml。每次连接前重新生成。
/// 只输出上游 knownKeys 白名单里的键（yamabiko 拒绝未知键），
/// 且所有顶层键位于任何 [table] 之前（TOML 语义要求）。
/// </summary>
public static class TomlConfig
{
    /// <summary>检查节点列表是否有重名（yamabiko 会拒绝重名节点）。</summary>
    public static string? DuplicateNameError(IEnumerable<TsubasaNode> nodes)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var n in nodes)
        {
            if (!seen.Add(n.Name)) return $"节点名重复：“{n.Name}”（yamabiko 不接受重名节点，请在导入时改名）";
        }
        return null;
    }

    /// <summary>
    /// TUN 全局模式：nodes 原生链接模型（每个节点自带密码/传输/混淆）。
    /// </summary>
    public static string GenerateTun(AppSettings s, IReadOnlyList<TsubasaNode> nodes, TsubasaNode active)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("# 由 TsubasaLink 生成 — 连接时会被覆盖，请勿手工编辑");
        sb.AppendLine();
        if (s.Active.Length > 0)
            sb.AppendLine($"active = {Tq(s.Active)}");
        sb.AppendLine("nodes = [");
        foreach (var n in nodes) sb.AppendLine($"  {Tq(n.RawUri)},");
        sb.AppendLine("]");
        // 链接带 ip=（peers 服务器给每个客户端的地址）时优先；否则用全局默认。
        sb.AppendLine($"tun-addr = {Tq(active.Ip.Length > 0 ? active.Ip : s.TunAddr)}");
        sb.AppendLine($"control = {Tq($"127.0.0.1:{s.ControlPort}")}");
        sb.AppendLine("mode = \"adapter\"");
        if (s.Paths > 1 && IsUdpish(active.Transport))
            sb.AppendLine($"paths = {s.Paths}");
        sb.AppendLine();
        sb.AppendLine("[fec]");
        sb.AppendLine($"enabled = {(s.Fec ? "true" : "false")}");
        sb.AppendLine();
        sb.AppendLine("[route]");
        sb.AppendLine($"domestic = {Tq(s.Domestic)}");
        sb.AppendLine();
        sb.AppendLine("[names]");
        sb.AppendLine("enabled = true");
        sb.AppendLine();
        sb.AppendLine("[streams]");
        sb.AppendLine($"tcp = {(s.Streams ? "true" : "false")}");
        sb.AppendLine();
        return sb.ToString();
    }

    /// <summary>
    /// SOCKS 代理模式：上游限制 nodes 不能用于 socks 模式
    /// （configvalidate.go: "socks-listen needs exits/server; nodes are not supported in socks mode yet"），
    /// 因此把当前节点翻译成 exits + 全局 password/transport/obfs/look。
    /// </summary>
    public static string GenerateSocks(AppSettings s, TsubasaNode active)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("# 由 TsubasaLink 生成 — 连接时会被覆盖，请勿手工编辑");
        sb.AppendLine();
        sb.AppendLine($"exits = [{Tq($"{active.Name}={active.Server}")}]");
        sb.AppendLine($"active = {Tq(active.Name)}");
        if (active.Password.Length > 0)
            sb.AppendLine($"password = {Tq(active.Password)}");
        if (active.Transport != "udp")
            sb.AppendLine($"transport = {Tq(active.Transport)}");
        if (active.Look.Length > 0)
        {
            sb.AppendLine($"look = {Tq(active.Look)}");
            sb.AppendLine($"look-name = {Tq(active.Sni)}");
        }
        else if (active.Transport == "tcp" && active.Sni.Length > 0)
        {
            sb.AppendLine($"tcp-sni = {Tq(active.Sni)}");
        }
        sb.AppendLine($"socks-listen = {Tq($"127.0.0.1:{s.SocksPort}")}");
        sb.AppendLine($"control = {Tq($"127.0.0.1:{s.ControlPort}")}");
        sb.AppendLine("mode = \"proxy\"");
        if (s.Paths > 1 && IsUdpish(active.Transport))
            sb.AppendLine($"paths = {s.Paths}");
        sb.AppendLine();
        sb.AppendLine("[fec]");
        sb.AppendLine($"enabled = {(s.Fec ? "true" : "false")}");
        if (active.Obfs)
        {
            sb.AppendLine();
            sb.AppendLine("[obfs]");
            sb.AppendLine("enabled = true");
            sb.AppendLine($"prefix = {Tq(active.ObfsPrefix.Length > 0 ? active.ObfsPrefix : "tls")}");
        }
        sb.AppendLine();
        return sb.ToString();
    }

    static bool IsUdpish(string transport) =>
        transport is "udp" or "faketcp-auto";

    /// <summary>TOML 基本字符串转义。</summary>
    static string Tq(string v)
    {
        var sb = new System.Text.StringBuilder(v.Length + 2);
        sb.Append('"');
        foreach (var c in v)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (char.IsControl(c)) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
