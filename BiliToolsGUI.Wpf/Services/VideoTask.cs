using System.Diagnostics;
using System.IO;
using System.Text;

namespace BiliToolsGUI.Wpf.Services;

public enum TaskOptins
{
    OnlyAudio = 0,
    OnlyVideo,
    Mix
}

/// <summary>
/// 单个视频处理任务（由旧项目 VideoTask.vb / MainForm.vb 原样移植）。
/// 所有处理参数在 Start 被调用时一次性快照，因此可以在任意后台线程中执行；
/// 执行过程中的进度通过 StatusChanged 事件上报。
/// </summary>
public sealed class VideoTask
{
    private const int CopyBufferSize = 81920;

    public TaskOptins opt;
    public int DeleteByte;
    public string OutFormat = string.Empty;
    public string OutName = string.Empty;
    public string VideoPath = string.Empty;

    private static string _ffmpegPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");

    public VideoTask()
    {
    }

    public VideoTask(string videoPath, TaskOptins opt, int deleteByte, string outFormat, string outName)
    {
        VideoPath = videoPath;
        this.opt = opt;
        DeleteByte = deleteByte;
        OutFormat = outFormat;
        OutName = outName;
    }

    /// <summary>ffmpeg.exe 的路径，默认与主程序同目录；测试或换机器时可以改写。</summary>
    public static string FfmpegPath
    {
        get => _ffmpegPath;
        set => _ffmpegPath = value;
    }

    private volatile string _status = "等待中";

    /// <summary>最近一次上报的状态文字（后台线程写、UI 线程读）。</summary>
    public string Status => _status;

    /// <summary>状态变化事件。注意：可能在后台线程触发，UI 端需要自行 Dispatcher.Invoke 回主线程。</summary>
    public event EventHandler? StatusChanged;

    /// <summary>带百分比的进度/文件事件。可能在 ffmpeg 输出读取线程触发，UI 端需要回到 UI 线程。</summary>
    public event EventHandler<TaskProgressEventArgs>? ProgressChanged;

    /// <summary>上报当前状态。</summary>
    public void ReportStatus(string message)
    {
        _status = message;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>上报带百分比的进度和当前文件事件。</summary>
    public void ReportProgress(string phase, double progress, string? eventText = null)
    {
        ProgressChanged?.Invoke(this, new TaskProgressEventArgs(progress, phase, eventText));
    }

    /// <summary>
    /// 执行任务。此方法会阻塞，必须在后台线程调用，可在不同线程同时执行不同实例。
    /// 返回 true 表示已经处理并输出；返回 false 表示文件结构不符被跳过。
    /// </summary>
    public bool Start(string outFolder)
    {
        string folderName = Path.GetFileName(VideoPath);
        TaskOptins mode = opt;
        int deleteCount = DeleteByte;
        string extension = OutFormat ?? string.Empty;
        string outName = OutName ?? string.Empty;

        if (string.IsNullOrWhiteSpace(folderName))
        {
            throw new ArgumentException("任务路径无效：" + VideoPath);
        }
        if (!Directory.Exists(VideoPath))
        {
            throw new DirectoryNotFoundException("视频文件夹不存在：" + folderName);
        }
        if (string.IsNullOrWhiteSpace(outFolder))
        {
            throw new ArgumentException("没有设置输出文件夹。");
        }

        if (deleteCount < 0) deleteCount = 0;
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = mode == TaskOptins.OnlyAudio ? "mp3" : "mp4";
        }
        extension = extension.Trim().TrimStart('.');
        if (string.IsNullOrWhiteSpace(outName))
        {
            // 没有填写名称时用文件夹名兜底：既避免生成 ".mp3" 这样的隐藏文件，
            // 也保证多线程同时处理时输出文件不会互相覆盖。
            outName = folderName;
        }

        if (!Directory.Exists(outFolder))
        {
            Directory.CreateDirectory(outFolder);
        }

        ReportStatus("分析文件…");
        ReportProgress("分析缓存文件", 0.03, "扫描缓存目录与媒体文件");

        string[] candidates = Directory.GetFiles(VideoPath, folderName + "*");
        // 本程序会把去掉文件头的中间文件也写回下载目录（和原来一样），
        // 因此优先用 .m4s 原始分片判断，避免再次处理同一文件夹时把中间文件当成媒体文件。
        string[] m4sFiles = candidates
            .Where(f => string.Equals(Path.GetExtension(f), ".m4s", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        string[] files = m4sFiles.Length == 2 ? m4sFiles : candidates;
        if (files.Length != 2)
        {
            ReportStatus("跳过：" + folderName + " 里匹配到的媒体文件有 " + files.Length + " 个（需要 2 个）");
            return false;
        }

        string audioFile;
        string videoFile;
        switch (CompareType(files[0]))
        {
            case 1:
                audioFile = files[0];
                videoFile = files[1];
                break;
            case 2:
                audioFile = files[1];
                videoFile = files[0];
                break;
            default:
                throw new Exception("格式有误，解析的视频不支持自动处理。" + Environment.NewLine + "出错位置：" + folderName);
        }

        ReportProgress("准备处理", 0.04,
            "音频：" + Path.GetFileName(audioFile) + " · 视频：" + Path.GetFileName(videoFile));

        string target;
        switch (mode)
        {
            case TaskOptins.OnlyAudio:
                target = StartAudio(audioFile, deleteCount, outName + "." + extension, folderName, outFolder);
                break;
            case TaskOptins.OnlyVideo:
                target = StartAudio(videoFile, deleteCount, outName + "." + extension, folderName, outFolder);
                break;
            default:
                target = StartCombine(audioFile, videoFile, deleteCount, outName, folderName, outFolder, extension);
                break;
        }

        ReportStatus("完成：" + Path.GetFileName(target));
        return true;
    }

    /// <summary>仅音频 / 仅视频：去掉文件头并交给 ffmpeg 转码。</summary>
    private string StartAudio(string sourcePath, int deleteCount, string fileName, string folderName, string outFolder)
    {
        ReportStatus("去掉文件头 " + deleteCount + " 字节…");
        ReportProgress("去掉文件头 0%", 0.06, "处理文件：" + Path.GetFileName(sourcePath));
        string intermediate = StripHeader(sourcePath, deleteCount, fileName, fraction =>
            ReportProgress("去掉文件头 " + (int)Math.Round(fraction * 100) + "%", 0.06 + 0.24 * fraction));
        string target = Path.Combine(outFolder, Path.GetFileName(intermediate));

        ReportStatus("ffmpeg 转码 " + Path.GetFileName(target) + " …");
        ProcessResult result = RunFfmpeg(
            "-hide_banner -loglevel info -nostats -progress pipe:1 -nostdin -y -i " +
            Quote(intermediate) + " " + Quote(target),
            "转码中", 0.30, 0.98, "输出文件：" + Path.GetFileName(target));
        if (result.ExitCode != 0)
        {
            throw new Exception("ffmpeg 处理失败（退出码 " + result.ExitCode + "）：" + folderName + Environment.NewLine + result.LastError);
        }
        return target;
    }

    /// <summary>合并：分别去掉音频 / 视频的文件头，再用 ffmpeg 无损封装。</summary>
    private string StartCombine(string audioPath, string videoPath, int deleteCount, string outName,
        string folderName, string outFolder, string extension)
    {
        ReportStatus("去掉文件头 " + deleteCount + " 字节…");
        ReportProgress("去掉文件头（音频）0%", 0.06, "处理文件：" + Path.GetFileName(audioPath));
        string newAudio = StripHeader(audioPath, deleteCount, outName + ".mp3", fraction =>
            ReportProgress("去掉文件头（音频）" + (int)Math.Round(fraction * 100) + "%",
                0.06 + 0.12 * fraction));
        ReportProgress("去掉文件头（视频）0%", 0.18, "处理文件：" + Path.GetFileName(videoPath));
        string newVideo = StripHeader(videoPath, deleteCount, outName + ".mp4", fraction =>
            ReportProgress("去掉文件头（视频）" + (int)Math.Round(fraction * 100) + "%",
                0.18 + 0.12 * fraction));
        string target = Path.Combine(outFolder, outName + "." + extension);

        ReportStatus("ffmpeg 合并 " + Path.GetFileName(target) + " …");
        ProcessResult result = RunFfmpeg(
            "-hide_banner -loglevel info -nostats -progress pipe:1 -nostdin -y -i " +
            Quote(newAudio) + " -i " + Quote(newVideo) + " -codec copy " + Quote(target),
            "合并中", 0.30, 0.98, "输出文件：" + Path.GetFileName(target));
        if (result.ExitCode != 0)
        {
            throw new Exception("ffmpeg 处理失败（退出码 " + result.ExitCode + "）：" + folderName + Environment.NewLine + result.LastError);
        }
        return target;
    }

    /// <summary>执行 ffmpeg 并实时读取 stdout(-progress) / stderr 进度与文件事件。</summary>
    private ProcessResult RunFfmpeg(string arguments, string stage, double startOverall,
        double endOverall, string initialEvent)
    {
        var monitor = new FfmpegProgressMonitor(stage, startOverall, endOverall,
            (phase, progress, eventText) => ReportProgress(phase, progress, eventText), initialEvent);
        ProcessResult result = SharedP(FfmpegPath, arguments, true, monitor.OnOutputLine, monitor.OnErrorLine);
        if (result.ExitCode == 0)
        {
            monitor.Complete();
        }
        return result;
    }

    /// <summary>
    /// 跳过开头的若干个字节，把剩余内容写成同目录下的新文件。
    /// 用缓冲区整体拷贝，和原来逐字节 ReadByte/WriteByte 的结果完全相同，但快得多。
    /// </summary>
    private static string StripHeader(string sourcePath, int deleteCount, string fileName, Action<double>? onProgress = null)
    {
        string target = Path.Combine(Path.GetDirectoryName(sourcePath)!, fileName);
        if (string.Equals(target, sourcePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("中间文件与源文件同名，无法写入：" + target);
        }

        using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, CopyBufferSize))
        {
            if (deleteCount >= source.Length)
            {
                throw new IOException("要删除的字节数（" + deleteCount + "）不小于文件大小：" + Path.GetFileName(sourcePath));
            }
            source.Seek(deleteCount, SeekOrigin.Begin);
            using (var dest = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, CopyBufferSize))
            {
                long totalBytes = source.Length - deleteCount;
                var buffer = new byte[CopyBufferSize];
                long copied = 0;
                int lastPercent = -1;
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    dest.Write(buffer, 0, read);
                    copied += read;
                    if (onProgress is null || totalBytes <= 0) continue;
                    int percent = (int)(copied * 100 / totalBytes);
                    if (percent == lastPercent) continue;
                    lastPercent = percent;
                    onProgress(Math.Min(1d, (double)copied / totalBytes));
                }
                onProgress?.Invoke(1d);
            }
        }

        return target;
    }

    /// <summary>
    /// 在文件里查找 "Sound" / "Video" 标记，判断文件是音频轨还是视频轨。
    /// 返回值：1 = 音频，2 = 视频，0 = 无法识别。
    /// </summary>
    internal static int CompareType(string arg)
    {
        byte[] vid = { 0x56, 0x69, 0x64, 0x65, 0x6F }; // "Video"
        byte[] sod = { 0x53, 0x6F, 0x75, 0x6E, 0x64 }; // "Sound"

        using (var f = new FileStream(arg, FileMode.Open, FileAccess.Read, FileShare.Read, 4096))
        {
            int value = f.ReadByte();
            while (value != -1)
            {
                if (value == sod[0] || value == vid[0])
                {
                    var tail = new byte[3];
                    if (ReadBlock(f, tail) == tail.Length)
                    {
                        if (value == sod[0])
                        {
                            if (MatchTail(sod, tail)) return 1;
                        }
                        else
                        {
                            if (MatchTail(vid, tail)) return 2;
                        }
                    }
                }
                value = f.ReadByte();
            }
        }

        return 0;
    }

    /// <summary>尽可能读满缓冲区，返回实际读到的字节数。</summary>
    private static int ReadBlock(Stream stream, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = stream.Read(buffer, total, buffer.Length - total);
            if (read <= 0) break;
            total += read;
        }
        return total;
    }

    /// <summary>比较 4 个字节是否等于标记的第 2~5 个字节。</summary>
    private static bool MatchTail(byte[] token, byte[] tail)
    {
        for (int i = 0; i <= tail.Length - 1; i++)
        {
            if (tail[i] != token[i + 1]) return false;
        }
        return true;
    }

    /// <summary>给命令行参数加双引号，允许路径里带空格或中文。</summary>
    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>进程执行结果。</summary>
    public sealed class ProcessResult
    {
        public int ExitCode;
        public string StandardError = string.Empty;

        /// <summary>错误输出的末尾部分，用于失败提示。</summary>
        public string LastError
        {
            get
            {
                string text = StandardError;
                if (string.IsNullOrEmpty(text)) return string.Empty;
                if (text.Length > 800) text = text.Substring(text.Length - 800);
                return text.Trim();
            }
        }
    }

    /// <summary>
    /// 启动进程并等待结束。stderr / stdout 会被异步读干净，
    /// 避免子进程因为输出缓冲区写满而卡死（多个 ffmpeg 并行时尤其重要）。
    /// </summary>
    public static ProcessResult SharedP(string fileName, string arguments, bool createNoWindow)
    {
        return SharedP(fileName, arguments, createNoWindow, null, null);
    }

    /// <summary>
    /// 启动进程并等待结束；除保留 stderr/stdout 文本外，还可以逐行回调输出，
    /// 用于实时读取 ffmpeg 的 -progress 进度和文件处理事件。
    /// </summary>
    public static ProcessResult SharedP(string fileName, string arguments, bool createNoWindow,
        Action<string>? onOutputLine, Action<string>? onErrorLine)
    {
        var info = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = createNoWindow,
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8
        };

        var standardError = new StringBuilder();
        var standardOutput = new StringBuilder();

        using (var p = new Process())
        {
            p.StartInfo = info;
            p.ErrorDataReceived += (sender, e) =>
            {
                if (e.Data is not null)
                {
                    lock (standardError)
                    {
                        standardError.AppendLine(e.Data);
                    }
                    try
                    {
                        onErrorLine?.Invoke(e.Data);
                    }
                    catch
                    {
                    }
                }
            };
            p.OutputDataReceived += (sender, e) =>
            {
                if (e.Data is not null)
                {
                    lock (standardOutput)
                    {
                        standardOutput.AppendLine(e.Data);
                    }
                    try
                    {
                        onOutputLine?.Invoke(e.Data);
                    }
                    catch
                    {
                    }
                }
            };

            p.Start();
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            // 无参 WaitForExit 会等待异步输出读取完成，再取退出码。
            p.WaitForExit();

            return new ProcessResult { ExitCode = p.ExitCode, StandardError = standardError.ToString() };
        }
    }
}
