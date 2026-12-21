using System.IO;
using System.Text.Json;

namespace BiliToolsGUI.Transcribe.Services;

/// <summary>扫描到的一个可转写缓存视频。</summary>
public sealed class CacheVideo
{
    public string FolderPath { get; init; } = string.Empty;
    public string FolderName { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Bvid { get; init; } = string.Empty;
    public string AudioPath { get; init; } = string.Empty;
}

/// <summary>从缓存根目录扫描视频文件夹，并识别其中的音频 .m4s。</summary>
public static class CacheScanner
{
    /// <summary>
    /// 支持两种选择方式：
    /// 1. 选择缓存根目录：扫描其直接子文件夹；
    /// 2. 直接选择单个视频文件夹：只处理该文件夹。
    /// </summary>
    public static List<CacheVideo> Scan(string root)
    {
        var result = new List<CacheVideo>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return result;

        string? rootAudio = FindAudioFile(root);
        if (rootAudio is not null)
        {
            result.Add(Create(root, rootAudio));
            return result;
        }

        string[] dirs;
        try
        {
            dirs = Directory.GetDirectories(root);
        }
        catch
        {
            return result;
        }

        foreach (string dir in dirs.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            string? audio = FindAudioFile(dir);
            if (audio is not null) result.Add(Create(dir, audio));
        }
        return result;
    }

    private static CacheVideo Create(string dir, string audioPath)
    {
        string folderName = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        (string title, string bvid) = ReadVideoInfo(dir);
        return new CacheVideo
        {
            FolderPath = dir,
            FolderName = folderName,
            Title = title,
            Bvid = bvid,
            AudioPath = audioPath
        };
    }

    private static string? FindAudioFile(string dir)
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(dir, "*.m4s"))
            {
                if (CompareType(file) == 1) return file;
            }
        }
        catch
        {
        }
        return null;
    }

    private static (string title, string bvid) ReadVideoInfo(string dir)
    {
        string jsonPath = Path.Combine(dir, "videoInfo.json");
        if (!File.Exists(jsonPath)) return (string.Empty, string.Empty);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (string.Empty, string.Empty);
            string GetString(string name)
            {
                return root.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String
                    ? el.GetString() ?? string.Empty
                    : string.Empty;
            }
            return (GetString("title"), GetString("bvid"));
        }
        catch
        {
            return (string.Empty, string.Empty);
        }
    }

    /// <summary>查找 "Sound" / "Video" 标记：1 = 音频，2 = 视频，0 = 无法识别。</summary>
    private static int CompareType(string path)
    {
        byte[] vid = { 0x56, 0x69, 0x64, 0x65, 0x6F }; // Video
        byte[] sod = { 0x53, 0x6F, 0x75, 0x6E, 0x64 }; // Sound

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
        int value = stream.ReadByte();
        while (value != -1)
        {
            if (value == sod[0] || value == vid[0])
            {
                var tail = new byte[3];
                int total = 0;
                while (total < tail.Length)
                {
                    int read = stream.Read(tail, total, tail.Length - total);
                    if (read <= 0) break;
                    total += read;
                }
                if (total == tail.Length)
                {
                    byte[] token = value == sod[0] ? sod : vid;
                    bool match = true;
                    for (int i = 0; i < tail.Length; i++)
                    {
                        if (tail[i] != token[i + 1])
                        {
                            match = false;
                            break;
                        }
                    }
                    if (match) return value == sod[0] ? 1 : 2;
                }
            }
            value = stream.ReadByte();
        }
        return 0;
    }
}
