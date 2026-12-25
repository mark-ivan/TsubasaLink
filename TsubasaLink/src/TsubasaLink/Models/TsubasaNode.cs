using System.Text;

namespace TsubasaLink.Models;

/// <summary>
/// 一个 tsubasa:// 分享链接解析出的节点。语义与上游 Go 实现
/// (tsubasa/subscribe/subscribe.go 的 ParseURI) 逐条对齐，包括边界情况：
///  - userinfo 整体作为密码（"user:secret" 中的冒号保留），%XX 解码；
///  - 无 host、无端口、端口越界均拒绝；
///  - transport ∈ udp(默认)/tcp/faketcp/faketcp-auto；
///  - obfs ∈ none/tls；
///  - look=quic 仅限 udp|faketcp-auto、look=tls 仅限 tcp|faketcp，需 sni，且与 obfs 互斥；
///  - via(中继链) 不允许 transport=tcp；
///  - 无名称时回退为 host:port。
/// </summary>
public sealed class TsubasaNode
{
    public string Name = "";
    public string Server = "";          // host:port
    public string Password = "";
    public string Transport = "udp";    // udp | tcp | faketcp | faketcp-auto
    public bool Obfs;
    public string ObfsPrefix = "";      // "none" | "tls"
    public string Sni = "";
    public string Look = "";            // "" | quic | tls
    public string Via = "";             // 中继链密码
    public string Ip = "";              // 服务器给本客户端绑定的隧道地址 (peers 模式)
    public string RawUri = "";

    public override string ToString() => $"{Name} ({Server})";

    // ── 解析 ────────────────────────────────────────────────────────────────

    public static bool TryParse(string uri, out TsubasaNode node, out string error)
    {
        node = new TsubasaNode();
        error = "";
        var s = uri.Trim();
        if (s.Length == 0) { error = "empty link"; return false; }

        if (!s.StartsWith("tsubasa://", StringComparison.OrdinalIgnoreCase))
        {
            error = "not a tsubasa:// link";
            return false;
        }
        string rest = s["tsubasa://".Length..];

        // fragment (#name)
        string fragment = "";
        int hash = rest.IndexOf('#');
        if (hash >= 0)
        {
            fragment = rest[(hash + 1)..];
            rest = rest[..hash];
        }

        // query (?params)
        string query = "";
        int qmark = rest.IndexOf('?');
        if (qmark >= 0)
        {
            query = rest[(qmark + 1)..];
            rest = rest[..qmark];
        }

        // authority (any path after it is ignored)
        string authority = rest;
        int slash = authority.IndexOf('/');
        if (slash >= 0) authority = authority[..slash];
        if (authority.Length == 0) { error = "missing server address"; return false; }

        // userinfo: the whole userinfo is the password (Go uses LastIndex('@'))
        string userinfoRaw = "";
        int at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            userinfoRaw = authority[..at];
            authority = authority[(at + 1)..];
        }

        // host:port
        string hostPart = authority;
        string host, port;
        if (hostPart.StartsWith('['))
        {
            int close = hostPart.IndexOf(']');
            if (close < 0 || close + 1 >= hostPart.Length || hostPart[close + 1] != ':')
            { error = "server must be host:port"; return false; }
            host = hostPart[..(close + 1)];
            port = hostPart[(close + 2)..];
        }
        else
        {
            int colon = hostPart.LastIndexOf(':');
            if (colon < 0) { error = "server must be host:port"; return false; }
            host = hostPart[..colon];
            port = hostPart[(colon + 1)..];
        }
        if (host.Length == 0 || port.Length == 0) { error = "server must be host:port"; return false; }
        if (!int.TryParse(port, out int pn) || pn <= 0 || pn > 0xFFFF)
        { error = $"invalid port {port}"; return false; }

        // password: whole userinfo, %XX-decoded, '+' untouched
        if (userinfoRaw.Length > 0)
        {
            if (!PercentDecode(userinfoRaw, plusToSpace: false, out string pw))
            { error = "invalid % escape in password"; return false; }
            node.Password = pw;
        }
        if (!PercentDecode(host, plusToSpace: false, out string hostDec))
        { error = "invalid % escape in host"; return false; }
        node.Server = hostDec + ":" + pn;

        // query parameters
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string kRaw = eq >= 0 ? pair[..eq] : pair;
            string vRaw = eq >= 0 ? pair[(eq + 1)..] : "";
            if (!PercentDecode(kRaw, true, out string k)) { error = "invalid % escape in parameter name"; return false; }
            if (!PercentDecode(vRaw, true, out string v)) { error = "invalid % escape in parameter value"; return false; }
            switch (k)
            {
                case "transport": node.Transport = v.ToLowerInvariant(); break;
                case "obfs": node.ObfsPrefix = v.ToLowerInvariant(); break;
                case "sni": node.Sni = v; break;
                case "look": node.Look = v.ToLowerInvariant(); break;
                case "via": node.Via = v; break;
                case "ip": node.Ip = v; break;
            }
        }

        // name
        if (!PercentDecode(fragment, plusToSpace: false, out string frag))
        { error = "invalid % escape in node name"; return false; }
        node.Name = frag.Length > 0 ? frag : node.Server;

        // Validation (mirrors the Go implementation)
        if (node.Transport.Length == 0) node.Transport = "udp";
        switch (node.Transport)
        {
            case "udp": case "tcp": case "faketcp": case "faketcp-auto": break;
            default: error = $"invalid transport={node.Transport}"; return false;
        }
        if (node.Via.Length > 0 && node.Transport == "tcp")
        { error = "via is a relay chain (carries UDP datagrams); not with transport=tcp"; return false; }

        switch (node.ObfsPrefix)
        {
            case "": case "none": case "tls": break;
            default: error = $"invalid obfs={node.ObfsPrefix}"; return false;
        }
        node.Obfs = node.ObfsPrefix.Length > 0 && node.ObfsPrefix != "none";

        switch (node.Look)
        {
            case "":
                break;
            case "quic":
            case "tls":
                if (node.Sni.Length == 0)
                { error = $"look={node.Look} needs sni (the site name to ask for)"; return false; }
                string[] allowed = node.Look == "quic"
                    ? new[] { "udp", "faketcp-auto" }
                    : new[] { "tcp", "faketcp" };
                if (!allowed.Contains(node.Transport))
                { error = $"look={node.Look} is only for transport={string.Join("/", allowed)}"; return false; }
                if (node.Obfs)
                { error = $"look={node.Look} takes the place of obfuscation; the link has both"; return false; }
                break;
            default:
                error = $"invalid look={node.Look}"; return false;
        }

        node.RawUri = s;
        return true;
    }

    public static TsubasaNode Parse(string uri)
    {
        if (!TryParse(uri, out var n, out var e)) throw new FormatException(e);
        return n;
    }

    // ── 订阅（明文或 base64 包裹的 URI 列表） ───────────────────────────────

    public const int MaxSubscriptionNodes = 4096;

    /// <summary>解析订阅正文；任何一行 tsubasa:// 格式错误都会让整个导入失败（与上游一致）。</summary>
    public static bool TryParseSubscription(string body, out List<TsubasaNode> nodes, out string error)
    {
        nodes = new List<TsubasaNode>();
        error = "";
        var text = body.Trim();
        if (TryBase64Unwrap(text, out string decoded)) text = decoded;

        foreach (var rawLine in text.Split('\n', '\r'))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith("tsubasa://", StringComparison.Ordinal)) continue;
            if (!TryParse(line, out var n, out error)) return false;
            nodes.Add(n);
            if (nodes.Count > MaxSubscriptionNodes)
            { error = $"subscription exceeds the node limit of {MaxSubscriptionNodes}"; return false; }
        }
        if (nodes.Count == 0) { error = "no tsubasa:// nodes found in body"; return false; }
        return true;
    }

    /// <summary>尝试把正文按 base64 解包；只有解出的内容确实包含 tsubasa:// 才算成功（与上游 tryBase64 一致）。</summary>
    static bool TryBase64Unwrap(string text, out string decoded)
    {
        decoded = "";
        var compact = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        if (compact.Length == 0) return false;
        foreach (var variant in new[]
        {
            (name: "std", pad: true, url: false),
            (name: "rawstd", pad: false, url: false),
            (name: "url", pad: true, url: true),
            (name: "rawurl", pad: false, url: true),
        })
        {
            try
            {
                var s64 = variant.url ? compact.Replace('-', '+').Replace('_', '/') : compact;
                if (!variant.pad && s64.Length % 4 != 0)
                    s64 = s64.PadRight(s64.Length + (4 - s64.Length % 4), '=');
                var bytes = System.Convert.FromBase64String(s64);
                var s = Encoding.UTF8.GetString(bytes);
                if (s.Contains("tsubasa://", StringComparison.Ordinal))
                { decoded = s; return true; }
            }
            catch (FormatException) { }
            catch (ArgumentException) { }
        }
        decoded = "";
        return false;
    }

    // ── 百分号解码（Go net/url 语义） ─────────────────────────────────────────

    static readonly Dictionary<char, int> HexVal = new()
    {
        ['0'] = 0, ['1'] = 1, ['2'] = 2, ['3'] = 3, ['4'] = 4, ['5'] = 5, ['6'] = 6, ['7'] = 7,
        ['8'] = 8, ['9'] = 9, ['a'] = 10, ['b'] = 11, ['c'] = 12, ['d'] = 13, ['e'] = 14, ['f'] = 15,
        ['A'] = 10, ['B'] = 11, ['C'] = 12, ['D'] = 13, ['E'] = 14, ['F'] = 15,
    };

    /// <summary>%XX 解码；孤立的 % 视为无效。query 模式下 '+' 转空格（Go QueryUnescape）。</summary>
    static bool PercentDecode(string s, bool plusToSpace, out string result)
    {
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '%')
            {
                if (i + 2 >= s.Length) { result = ""; return false; }
                if (!HexVal.TryGetValue(s[i + 1], out int hi) || !HexVal.TryGetValue(s[i + 2], out int lo))
                { result = ""; return false; }
                sb.Append((char)((hi << 4) | lo));
                i += 2;
            }
            else if (plusToSpace && c == '+')
            {
                sb.Append(' ');
            }
            else sb.Append(c);
        }
        result = sb.ToString();
        return true;
    }
}
