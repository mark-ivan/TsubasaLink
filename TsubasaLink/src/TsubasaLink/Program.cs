using System.IO.Pipes;
using System.Text;
using TsubasaLink.Core;
using TsubasaLink.Models;

namespace TsubasaLink;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {

        // ── --demo <main|import|settings>：直接展示窗体（UI 走查/截图）──────
        string? demo = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] != "--demo") continue;
            demo = i + 1 < args.Length
                && !args[i + 1].StartsWith('-')
                && !args[i + 1].StartsWith("tsubasa://", StringComparison.OrdinalIgnoreCase)
                ? args[i + 1] : "main";
        }

        // ── 调试/自动化命令（不启动 GUI）──────────────────────────────────────
        // 用法:
        //   TsubasaLink.exe --parse-uri "tsubasa://…"
        //   TsubasaLink.exe --print-config [--mode tun|socks] [--active NAME]
        //   TsubasaLink.exe --parse-subscription <file>
        if (demo == null && args.Length > 0 && args[0].StartsWith("--"))
        {
            Environment.ExitCode = RunDebugCommand(args);
            return;
        }

        string? incoming = args.FirstOrDefault(
            a => a.StartsWith("tsubasa://", StringComparison.OrdinalIgnoreCase));

        using var mutex = new Mutex(true, "TsubasaLink.SingleInstance", out bool first);
        if (!first)
        {
            // 已在运行：把链接经管道交给首个实例后退出
            if (incoming is { Length: > 0 } && TryForwardLink(incoming))
                return;
            // 没有链接或管道不通 → 唤起主实例窗口
            TryForwardLink("tsb:show");
            return;
        }

        ApplicationConfiguration.Initialize();
        // ApplicationContext 构造发生在 Application.Run 之前，此时 WinForms
        // 尚未安装同步上下文；显式装上，保证 TrayContext 能向 UI 线程投递。
        SynchronizationContext.SetSynchronizationContext(
            SynchronizationContext.Current is null
                ? new System.Windows.Forms.WindowsFormsSynchronizationContext()
                : SynchronizationContext.Current);
        using var ctx = new TrayContext(incoming, demo);
        Application.Run(ctx);
        GC.KeepAlive(mutex);
    }

    private static int RunDebugCommand(string[] args)
    {
        try
        {
            switch (args[0])
            {
                case "--parse-uri" when args.Length > 1:
                    return PrintParse(TsubasaNode.TryParse(args[1], out var parsed, out var perr)
                        ? Describe(parsed) : "ERROR: " + perr);

                case "--parse-subscription" when args.Length > 1:
                {
                    var body = File.ReadAllText(args[1]);
                    if (!TsubasaNode.TryParseSubscription(body, out var list, out var err))
                        return PrintParse("ERROR: " + err);
                    foreach (var n in list) Console.WriteLine(Describe(n));
                    return 0;
                }

                case "--print-config":
                {
                    var s = AppSettings.Load(AppPaths.SettingsPath);
                    for (int i = 1; i < args.Length - 1; i++)
                    {
                        if (args[i] == "--mode" && args[i + 1] is "tun" or "socks") s.Mode = args[i + 1];
                        if (args[i] == "--active") s.Active = args[i + 1];
                    }
                    var nodes = new List<TsubasaLink.Models.TsubasaNode>();
                    foreach (var u in s.Nodes)
                        if (TsubasaNode.TryParse(u, out var each, out _)) nodes.Add(each);
                    if (nodes.Count == 0)
                        return PrintParse("ERROR: no nodes in settings (import one, or set Nodes in %APPDATA%\\TsubasaLink\\settings.json)");
                    var act = s.Active.Length > 0
                        ? nodes.FirstOrDefault(x => x.Name == s.Active) ?? nodes[0]
                        : nodes[0];
                    Console.WriteLine(s.IsTun
                        ? TomlConfig.GenerateTun(s, nodes, act)
                        : TomlConfig.GenerateSocks(s, act));
                    return 0;
                }

                default:
                    Console.Error.WriteLine("unknown command " + args[0]);
                    return 2;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static string Describe(TsubasaNode n) =>
        $"name={n.Name} server={n.Server} transport={n.Transport} obfs={(n.Obfs ? n.ObfsPrefix : "off")}" +
        $" sni={n.Sni} look={n.Look} via={(n.Via.Length > 0 ? "set" : "")} ip={n.Ip} pw={n.Password}";

    private static int PrintParse(string line)
    {
        Console.WriteLine(line);
        return line.StartsWith("ERROR") ? 1 : 0;
    }

    /// <summary>向已运行实例的管道发送一条消息。</summary>
    private static bool TryForwardLink(string line)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", AppPaths.PipeName, PipeDirection.Out);
            client.Connect(2000);
            using var sw = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            sw.WriteLine(line);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
