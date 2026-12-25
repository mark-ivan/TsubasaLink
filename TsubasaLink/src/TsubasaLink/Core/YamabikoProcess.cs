using System.Diagnostics;
using System.Text;

namespace TsubasaLink.Core;

public enum CoreMode { Tun, Socks }

/// <summary>
/// 官方内核 yamabiko.exe 的生命周期管理。
/// TUN 模式经 ShellExecute "runas" 以管理员启动（UAC），本程序本身保持非提权，
/// 通过内核的本地控制面 (127.0.0.1 HTTP) 与之通信；SOCKS 模式直接启动。
/// </summary>
public sealed class YamabikoProcess : IDisposable
{
    private Process? _proc;

    /// <summary>内核进程退出时触发（参数为退出码）。</summary>
    public event Action<int>? CoreExited;

    public bool IsRunning => _proc is { HasExited: false };
    public int Pid => _proc?.Id ?? 0;

    /// <summary>
    /// 启动内核。TUN 模式触发 UAC；用户取消提权返回 false，错误经 message 带出。
    /// </summary>
    public bool Start(string configPath, CoreMode mode, string logPath, out string message)
    {
        message = "";
        if (!AppPaths.CorePresent)
        {
            message = $"Core not found: {AppPaths.CoreExe}";
            return false;
        }
        if (mode == CoreMode.Tun && !AppPaths.WintunPresent)
        {
            message = $"Missing {AppPaths.WintunDll} (required for TUN; must sit beside the core)";
            return false;
        }

        var psi = new ProcessStartInfo
        {
            FileName = AppPaths.CoreExe,
            Arguments = $"-config {Quote(configPath)} -log {Quote(logPath)}",
            WorkingDirectory = AppPaths.CoreDir,
        };
        if (mode == CoreMode.Tun)
        {
            psi.UseShellExecute = true;
            psi.Verb = "runas"; // UAC：创建 Wintun 适配器与路由需要管理员
            psi.WindowStyle = ProcessWindowStyle.Hidden; // 不让控制台窗口冒出来
        }
        else
        {
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
        }

        try
        {
            _proc?.Dispose();
            _proc = Process.Start(psi);
            if (_proc == null) { message = "core failed to start"; return false; }
            _proc.EnableRaisingEvents = true;
            _proc.Exited += (_, _) =>
            {
                int code = 0;
                try { code = _proc.ExitCode; } catch { }
                CoreExited?.Invoke(code);
            };
            if (mode == CoreMode.Tun && _proc.Id > 0)
            {
                // 提权的控制台应用有时仍会短暂弹出窗口：持续数秒隐藏该进程的所有窗口
                int pid = _proc.Id;
                _ = Task.Run(async () =>
                {
                    for (int i = 0; i < 20; i++)
                    {
                        try { HideWindowsOf(pid); } catch { }
                        await Task.Delay(300);
                    }
                });
            }
            return true;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            // 1223 = user declined the UAC prompt
            message = ex.NativeErrorCode == 1223
                ? "Administrator authorization cancelled (TUN needs elevation; or switch to SOCKS in Settings)"
                : $"Core failed to start: {ex.Message}";
            return false;
        }
        catch (Exception ex)
        {
            message = $"Core failed to start: {ex.Message}";
            return false;
        }
    }

    /// <summary>尽力终止：先走控制面 POST /quit（内核会自清理适配器与路由）。</summary>
    public async Task<bool> StopAsync(Func<Task<bool>> requestQuit, int gracefulMs = 8000)
    {
        if (_proc == null || _proc.HasExited) return true;
        try { await requestQuit(); } catch { }

        try
        {
            if (!_proc.WaitForExit(gracefulMs))
            {
                // 非提权的本进程杀不掉提权内核；SOCKS 模式可以。
                try { _proc.Kill(true); } catch { /* TUN 提权进程预期内失败 */ }
                return _proc.WaitForExit(2000);
            }
            return true;
        }
        catch
        {
            return _proc.HasExited;
        }
    }

    /// <summary>读取内核日志尾部（进程快速崩溃时向用户展示原因）。</summary>
    public static string TailLog(int lines = 12)
    {
        try
        {
            if (!File.Exists(AppPaths.CoreLogPath)) return "";
            var all = File.ReadAllLines(AppPaths.CoreLogPath, Encoding.UTF8);
            return string.Join(Environment.NewLine, all.TakeLast(lines)).Trim();
        }
        catch { return ""; }
    }

    // ── 隐藏提权核心的控制台窗口 ─────────────────────────────────────────────

    private delegate bool EnumWindowsProc(IntPtr h, IntPtr l);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr h);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr h, int cmd);

    private static void HideWindowsOf(int pid)
    {
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint wpid);
            if (wpid == (uint)pid && IsWindowVisible(h))
                ShowWindowAsync(h, 0 /* SW_HIDE */);
            return true;
        }, IntPtr.Zero);
    }

    private static string Quote(string p) => $"\"{p}\"";

    public void Dispose() => _proc?.Dispose();
}
