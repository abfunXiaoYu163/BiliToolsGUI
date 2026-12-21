using System.IO;
using System.Text;
using System.Text.Json;
using BiliToolsGUI.Transcribe.Common;

namespace BiliToolsGUI.Transcribe.Services;

/// <summary>一条敏感词替换规则：把字幕文本里的 From 替换为 To。</summary>
public sealed class SensitiveWordRule : ObservableObject
{
    private string _from = string.Empty;
    private string _to = string.Empty;

    public string From
    {
        get => _from;
        set => Set(ref _from, value ?? string.Empty);
    }

    public string To
    {
        get => _to;
        set => Set(ref _to, value ?? string.Empty);
    }
}

/// <summary>独立转写项目的配置：目录、FFmpeg、Whisper 和敏感词规则。</summary>
public sealed class TranscriptionConfig
{
    public string CacheRoot { get; set; } = string.Empty;
    public string OutputFolder { get; set; } = string.Empty;
    public string FfmpegExecutable { get; set; } = "ffmpeg.exe";
    public string WhisperExecutable { get; set; } = "whisper-cli.exe";
    public string WhisperModel { get; set; } = Path.Combine("models", "ggml-base.bin");
    public string Language { get; set; } = "zh";
    public List<SensitiveWordRule> SensitiveWordRules { get; set; } = new();
}

/// <summary>
/// 读写程序目录下的 transcribe-config.json。缓存目录和输出目录由主窗口保存，
/// 其余转写设置由设置对话框保存；所有保存都通过本类保留其它字段。
/// </summary>
public static class TranscriptionSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static string _configPath = Path.Combine(AppContext.BaseDirectory, "transcribe-config.json");

    /// <summary>配置文件路径；测试时可改写。</summary>
    public static string ConfigPath
    {
        get => _configPath;
        set => _configPath = value;
    }

    public static TranscriptionConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                TranscriptionConfig? cfg = JsonSerializer.Deserialize<TranscriptionConfig>(
                    File.ReadAllText(ConfigPath, Encoding.UTF8), JsonOptions);
                if (cfg is not null) return Normalize(cfg);
            }
        }
        catch
        {
        }
        return new TranscriptionConfig();
    }

    public static void Save(TranscriptionConfig config)
    {
        string? directory = Path.GetDirectoryName(ConfigPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(Normalize(config), JsonOptions),
            new UTF8Encoding(false));
    }

    /// <summary>相对路径以程序目录为基准；绝对路径保持不变。</summary>
    public static string ResolvePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        string value = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        return Path.IsPathRooted(value)
            ? Path.GetFullPath(value)
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, value));
    }

    private static TranscriptionConfig Normalize(TranscriptionConfig config)
    {
        config.CacheRoot = (config.CacheRoot ?? string.Empty).Trim();
        config.OutputFolder = (config.OutputFolder ?? string.Empty).Trim();
        config.FfmpegExecutable = string.IsNullOrWhiteSpace(config.FfmpegExecutable)
            ? "ffmpeg.exe"
            : config.FfmpegExecutable.Trim();
        config.WhisperExecutable = string.IsNullOrWhiteSpace(config.WhisperExecutable)
            ? "whisper-cli.exe"
            : config.WhisperExecutable.Trim();
        config.WhisperModel = string.IsNullOrWhiteSpace(config.WhisperModel)
            ? Path.Combine("models", "ggml-base.bin")
            : config.WhisperModel.Trim();
        config.Language = string.IsNullOrWhiteSpace(config.Language) ? "zh" : config.Language.Trim();

        var rules = new List<SensitiveWordRule>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (config.SensitiveWordRules is not null)
        {
            foreach (SensitiveWordRule? rule in config.SensitiveWordRules)
            {
                if (rule is null) continue;
                string from = (rule.From ?? string.Empty).Trim();
                if (from.Length == 0 || !seen.Add(from)) continue;
                rules.Add(new SensitiveWordRule { From = from, To = rule.To ?? string.Empty });
            }
        }
        config.SensitiveWordRules = rules;
        return config;
    }
}
