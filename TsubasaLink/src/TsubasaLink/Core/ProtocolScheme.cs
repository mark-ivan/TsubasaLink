using Microsoft.Win32;

namespace TsubasaLink.Core;

/// <summary>
/// tsubasa:// URL 协议注册（HKCU\Software\Classes，无需管理员）：
/// 浏览器点击 tsubasa:// 链接 → 系统唤起本程序并传入链接参数。
/// </summary>
public static class ProtocolScheme
{
    private const string ClassesKey = @"Software\Classes\tsubasa";

    public static string ExePath =>
        Path.Combine(AppContext.BaseDirectory, "TsubasaLink.exe");

    public static void Register()
    {
        using var k = Registry.CurrentUser.CreateSubKey(ClassesKey);
        k.SetValue(null, "URL:Tsubasa Node");
        k.SetValue("URL Protocol", "");
        using var cmd = Registry.CurrentUser.CreateSubKey(ClassesKey + @"\shell\open\command");
        cmd.SetValue(null, $"\"{ExePath}\" \"%1\"");
    }

    public static void Unregister()
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(ClassesKey); }
        catch (ArgumentException) { /* 本就不存在 */ }
    }

    /// <summary>当前可执行文件路径是否已注册为协议处理者。</summary>
    public static bool IsRegisteredForThisExe()
    {
        try
        {
            using var cmd = Registry.CurrentUser.OpenSubKey(ClassesKey + @"\shell\open\command");
            var v = cmd?.GetValue(null) as string;
            return v != null && v.Contains(ExePath, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }
}

/// <summary>HKCU Run 键：托盘程序随 Windows 启动（非提权、不自动连接）。</summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "TsubasaLink";

    public static void Set(bool enable)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enable) k.SetValue(ValueName, $"\"{ProtocolScheme.ExePath}\"");
        else
        {
            try { k.DeleteValue(ValueName); } catch { }
        }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(ValueName) is string;
        }
        catch { return false; }
    }
}
