using System.IO;
using BiliToolsGUI.Wpf.Common;

namespace BiliToolsGUI.Wpf.Services;

/// <summary>
/// 为缓存视频生成可直接播放的临时 mp4：从 .m4s 分片识别音视频，
/// 去掉 9 字节缓存头后在临时目录用 ffmpeg 无损合并，不污染原始缓存目录。
/// </summary>
public static class PreviewService
{
    private const int CopyBufferSize = 81920;

    public static string CreatePreview(string folderPath, CancellationToken token = default)
    {
        string? pathError = PathRules.ValidatePath(folderPath);
        if (pathError is not null) throw new InvalidOperationException("源路径无效：" + pathError);

        string folderName = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string[] candidates = Directory.GetFiles(folderPath, folderName + "*");
        string[] m4sFiles = candidates
            .Where(f => string.Equals(Path.GetExtension(f), ".m4s", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        string[] files = m4sFiles.Length == 2 ? m4sFiles : candidates;
        if (files.Length != 2)
        {
            throw new InvalidOperationException("视频结构不完整：" + folderName + " 里匹配到的媒体文件有 " + files.Length + " 个（需要 2 个）");
        }

        string audio;
        string video;
        switch (VideoTask.CompareType(files[0]))
        {
            case 1:
                audio = files[0];
                video = files[1];
                break;
            case 2:
                audio = files[1];
                video = files[0];
                break;
            default:
                throw new InvalidOperationException("格式有误，无法识别音频/视频分片：" + folderName);
        }

        string previewRoot = GetPreviewRoot();
        string safeName = PathRules.SanitizeFileName(folderName);
        string previewPath = Path.Combine(previewRoot, "preview_" + safeName + ".mp4");
        token.ThrowIfCancellationRequested();

        DateTime newest = Max(File.GetLastWriteTimeUtc(audio), File.GetLastWriteTimeUtc(video));
        if (File.Exists(previewPath) && new FileInfo(previewPath).Length > 0 &&
            File.GetLastWriteTimeUtc(previewPath) >= newest)
        {
            return previewPath;
        }

        string workDir = Path.Combine(previewRoot, "work_" + safeName);
        if (Directory.Exists(workDir)) Directory.Delete(workDir, true);
        Directory.CreateDirectory(workDir);
        try
        {
            string audioPart = Path.Combine(workDir, "audio.mp4");
            string videoPart = Path.Combine(workDir, "video.mp4");
            CopyWithoutHeader(audio, audioPart);
            CopyWithoutHeader(video, videoPart);
            token.ThrowIfCancellationRequested();

            string tempOutput = Path.Combine(workDir, "preview.mp4");
            var result = VideoTask.SharedP(VideoTask.FfmpegPath,
                "-hide_banner -loglevel error -nostdin -y -i " + Quote(audioPart) +
                " -i " + Quote(videoPart) + " -codec copy " + Quote(tempOutput), true);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException("ffmpeg 生成预览失败（退出码 " + result.ExitCode + "）：" + result.LastError);
            }
            if (!File.Exists(tempOutput) || new FileInfo(tempOutput).Length == 0)
            {
                throw new InvalidOperationException("ffmpeg 没有生成预览文件");
            }

            if (File.Exists(previewPath)) File.Delete(previewPath);
            File.Move(tempOutput, previewPath);
            return previewPath;
        }
        finally
        {
            try
            {
                if (Directory.Exists(workDir)) Directory.Delete(workDir, true);
            }
            catch
            {
            }
        }
    }

    public static void TryDeletePreview(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
        }
    }

    private static string GetPreviewRoot()
    {
        string candidate = Path.Combine(Path.GetTempPath(), "BiliToolsGUI", "preview");
        if (PathRules.ValidatePath(candidate) is null)
        {
            Directory.CreateDirectory(candidate);
            return candidate;
        }
        candidate = Path.Combine(AppContext.BaseDirectory, "preview");
        if (PathRules.ValidatePath(candidate) is null)
        {
            Directory.CreateDirectory(candidate);
            return candidate;
        }
        throw new InvalidOperationException("预览临时目录路径包含空格或不支持的字符");
    }

    private static void CopyWithoutHeader(string sourcePath, string targetPath)
    {
        using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, CopyBufferSize);
        int offset = 0;
        if (source.Length >= 9)
        {
            var head = new byte[9];
            int read = 0;
            while (read < head.Length)
            {
                int n = source.Read(head, read, head.Length - read);
                if (n <= 0) break;
                read += n;
            }
            if (read == 9 && head.All(b => b == 0x30)) offset = 9; // B 站 m4s 的 9 个 '0' 头
        }
        source.Seek(offset, SeekOrigin.Begin);
        using var target = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, CopyBufferSize);
        source.CopyTo(target, CopyBufferSize);
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;
}
