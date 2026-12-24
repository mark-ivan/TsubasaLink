namespace TsubasaLink.Core;

/// <summary>文件布局：程序目录下的 core\（官方内核）与 %APPDATA%\TsubasaLink\（用户数据）。</summary>
public static class AppPaths
{
    /// <summary>应用安装目录（发布后 TsubasaLink.exe 所在目录）。</summary>
    public static string BaseDir => AppContext.BaseDirectory;

    /// <summary>捆绑的官方内核目录：yamabiko.exe + wintun.dll + 上游许可文件。</summary>
    public static string CoreDir => Path.Combine(BaseDir, "core");

    public static string CoreExe => Path.Combine(CoreDir, "yamabiko.exe");
    public static string WintunDll => Path.Combine(CoreDir, "wintun.dll");

    /// <summary>用户数据目录。</summary>
    public static string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TsubasaLink");

    public static string SettingsPath => Path.Combine(DataDir, "settings.json");

    /// <summary>每次连接重新生成的内核配置。</summary>
    public static string ConfigPath => Path.Combine(DataDir, "yamabiko.toml");

    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string CoreLogPath => Path.Combine(LogDir, "core.log");

    public static string PipeName => "tsubasa.link.pipe";

    public static void EnsureDataDir()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(LogDir);
    }

    public static bool CorePresent => File.Exists(CoreExe);

    public static bool WintunPresent => File.Exists(WintunDll);
}
