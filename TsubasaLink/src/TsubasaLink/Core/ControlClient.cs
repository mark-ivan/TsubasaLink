using System.Net;
using System.Text.Json;

namespace TsubasaLink.Core;

/// <summary>
/// yamabiko 本地控制面客户端（GET /status、POST /switch、GET /nodes、POST /quit）。
/// localGuard 要求：回环地址、Host 为回环、无 Sec-Fetch-Site/Origin ——
/// 因此 HttpClient 禁用系统代理并直连 127.0.0.1。
/// </summary>
public sealed class ControlClient : IDisposable
{
    private readonly HttpClient _http;

    public ControlClient(int port)
    {
        var handler = new HttpClientHandler
        {
            UseProxy = false,
            Proxy = null,
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
        _http.DefaultRequestHeaders.ConnectionClose = false;
        Base = new Uri($"http://127.0.0.1:{port}/");
    }

    public Uri Base { get; }

    // ── 端点 ────────────────────────────────────────────────────────────────

    /// <summary>GET /healthz → "ok"。内核启动完成的标志。</summary>
    public async Task<bool> IsUpAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync(new Uri(Base, "healthz"), ct);
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>GET /status。返回原始 JsonDocument，字段按需读取（结构见 metrics.Snapshot）。</summary>
    public async Task<JsonDocument?> GetStatusAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync(new Uri(Base, "status"), ct);
            if (!resp.IsSuccessStatusCode) return null;
            var stream = await resp.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        catch { return null; }
    }

    /// <summary>POST /switch?exit=NAME — TUN 模式下节点间无缝切换（先通后断）。</summary>
    public async Task<bool> SwitchAsync(string name, CancellationToken ct = default)
    {
        try
        {
            var url = new Uri(Base, $"/switch?exit={Uri.EscapeDataString(name)}");
            using var resp = await _http.PostAsync(url, content: null, ct);
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>POST /quit — 内核自行清理（移除适配器/路由/DNS）后退出。</summary>
    public async Task<bool> QuitAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsync(new Uri(Base, "quit"), content: null, ct);
            return resp.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>GET /nodes — 逐节点探测（最长 6s+），返回每个节点的 RTT 与可达性。</summary>
    public async Task<List<NodeStat>?> ProbeNodesAsync(CancellationToken ct = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            using var resp = await _http.GetAsync(new Uri(Base, "nodes"), cts.Token);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = await JsonDocument.ParseAsync(
                await resp.Content.ReadAsStreamAsync(cts.Token), cancellationToken: cts.Token);
            var list = new List<NodeStat>();
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                var st = new NodeStat
                {
                    Name = e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                    Server = e.TryGetProperty("server", out var sv) ? sv.GetString() ?? "" : "",
                    Transport = e.TryGetProperty("transport", out var t) ? t.GetString() ?? "" : "",
                    RttMs = e.TryGetProperty("rtt_ms", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt64() : 0,
                    Ok = e.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True,
                };
                list.Add(st);
            }
            return list;
        }
        catch { return null; }
    }

    public void Dispose() => _http.Dispose();
}

public sealed class NodeStat
{
    public string Name = "";
    public string Server = "";
    public string Transport = "";
    public long RttMs;
    public bool Ok;
}

/// <summary>从 /status JSON 提取面向 UI 的字段。</summary>
public sealed class StatusView
{
    public string Active = "";
    public string Version = "";
    public bool HasStats;
    public double RttMs, MinRttMs, BtlBwMbps, LossPct;
    public double BytesUpMb, BytesDownMb;
    public long Delivered, Recovered;
    public bool Secured;
    public string WaitingName = "";
    public string WaitingProblem = "";

    public static StatusView From(JsonDocument doc)
    {
        var v = new StatusView();
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return v;

        if (root.TryGetProperty("active", out var a) && a.ValueKind == JsonValueKind.String)
            v.Active = a.GetString() ?? "";
        if (root.TryGetProperty("version", out var ver) && ver.ValueKind == JsonValueKind.String)
            v.Version = ver.GetString() ?? "";
        if (root.TryGetProperty("waiting", out var w) && w.ValueKind == JsonValueKind.Object)
        {
            v.WaitingName = w.TryGetProperty("name", out var wn) ? wn.GetString() ?? "" : "";
            v.WaitingProblem = w.TryGetProperty("problem", out var wp) ? wp.GetString() ?? "" : "";
        }
        if (root.TryGetProperty("stats", out var st) && st.ValueKind == JsonValueKind.Object)
        {
            v.HasStats = true;
            v.RttMs = Num(st, "rtt_ms");
            v.MinRttMs = Num(st, "min_rtt_ms");
            v.BtlBwMbps = Num(st, "btlbw_mbps");
            v.LossPct = Num(st, "loss_pct");
            v.BytesUpMb = Num(st, "bytes_up") / 1048576.0;
            v.BytesDownMb = Num(st, "bytes_down") / 1048576.0;
            v.Delivered = (long)Num(st, "delivered");
            v.Recovered = (long)Num(st, "recovered");
            v.Secured = st.TryGetProperty("secured", out var sec) && sec.ValueKind == JsonValueKind.True;
        }
        return v;
    }

    static double Num(JsonElement parent, string name)
    {
        if (parent.TryGetProperty(name, out var e))
        {
            if (e.ValueKind == JsonValueKind.Number) return e.GetDouble();
            if (e.ValueKind == JsonValueKind.String && double.TryParse(e.GetString(), out var d)) return d;
        }
        return 0;
    }
}
