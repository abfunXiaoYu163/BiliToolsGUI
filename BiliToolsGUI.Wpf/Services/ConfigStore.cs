using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BiliToolsGUI.Wpf.Services;

public sealed class AppConfig
{
    public string VideoPath { get; set; } = string.Empty;
    public string OutFolder { get; set; } = string.Empty;
    public bool DarkTheme { get; set; }
}

/// <summary>
/// 配置读写：优先 config.json；如果没有，会尝试从旧版 WinForms 的 config.dat
/// （BinaryFormatter 格式）里提取路径并迁移，旧文件保持不动。
/// </summary>
public static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly Regex PathRegex = new(@"^[A-Za-z]:\\[^\x00-\x1F]+$", RegexOptions.Compiled);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static string ConfigJsonPath => Path.Combine(AppContext.BaseDirectory, "config.json");

    public static string LegacyConfigPath => Path.Combine(AppContext.BaseDirectory, "config.dat");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigJsonPath))
            {
                AppConfig? cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigJsonPath, Encoding.UTF8), JsonOptions);
                if (cfg is not null)
                {
                    cfg.VideoPath ??= string.Empty;
                    cfg.OutFolder ??= string.Empty;
                    return cfg;
                }
            }
        }
        catch
        {
        }

        try
        {
            if (File.Exists(LegacyConfigPath))
            {
                AppConfig migrated = TryReadLegacy(File.ReadAllBytes(LegacyConfigPath)) ?? new AppConfig();
                Save(migrated);
                return migrated;
            }
        }
        catch
        {
        }

        return new AppConfig();
    }

    public static void Save(AppConfig cfg)
    {
        try
        {
            File.WriteAllText(ConfigJsonPath, JsonSerializer.Serialize(cfg, JsonOptions), Encoding.UTF8);
        }
        catch
        {
        }
    }

    /// <summary>
    /// 旧 config.dat 是 BinaryFormatter 序列化的 Config 对象，字符串是“7位长度前缀 + UTF-8”。
    /// 这里按字节扫描形如 "X:\..." 的字符串，前两个就是 VideoPath 和 OutFolder。
    /// </summary>
    private static AppConfig? TryReadLegacy(byte[] bytes)
    {
        var found = new List<string>();
        int i = 0;
        while (i < bytes.Length)
        {
            int len = bytes[i];
            if (len >= 3 && len <= 127 && i + 1 + len <= bytes.Length)
            {
                try
                {
                    string s = StrictUtf8.GetString(bytes, i + 1, len);
                    if (!s.Contains('\0') && !s.Contains('\n') && !s.Contains('\r') && PathRegex.IsMatch(s))
                    {
                        if (!found.Contains(s))
                        {
                            found.Add(s);
                            i += 1 + len;
                            continue;
                        }
                    }
                }
                catch
                {
                }
            }
            i++;
        }

        if (found.Count == 0) return null;
        var cfg = new AppConfig();
        cfg.VideoPath = found[0];
        if (found.Count > 1) cfg.OutFolder = found[1];
        return cfg;
    }
}
