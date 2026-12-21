using System.IO;
using System.Text;

namespace BiliToolsGUI.Transcribe.Services;

/// <summary>
/// 单个缓存视频的转写流程：
/// 去掉 m4s 文件头 -> ffmpeg 提取 16kHz 单声道 WAV -> whisper-cli 转写 -> 敏感词替换 -> 写入 SRT。
/// </summary>
public static class TranscriptionPipeline
{
    private const int HeaderBytes = 9;

    public static string Run(string audioPath, string outputFileName, TranscriptionConfig config,
        CancellationToken cancellationToken, Action<string, double, string?> report)
    {
        if (string.IsNullOrWhiteSpace(config.OutputFolder))
        {
            throw new ArgumentException("没有设置输出目录。");
        }

        string ffmpegPath = TranscriptionSettingsStore.ResolvePath(config.FfmpegExecutable);
        string whisperPath = TranscriptionSettingsStore.ResolvePath(config.WhisperExecutable);
        string modelPath = TranscriptionSettingsStore.ResolvePath(config.WhisperModel);
        if (string.IsNullOrWhiteSpace(ffmpegPath) || !File.Exists(ffmpegPath))
        {
            throw new FileNotFoundException(
                "找不到 FFmpeg 可执行文件：" + ffmpegPath + "。请在设置中配置 ffmpeg.exe。");
        }
        if (string.IsNullOrWhiteSpace(whisperPath) || !File.Exists(whisperPath))
        {
            throw new FileNotFoundException(
                "找不到 Whisper 可执行文件：" + whisperPath +
                "。请下载 whisper.cpp 的 Windows 发行包，并在设置中配置 whisper-cli.exe（需保留同目录 DLL）。");
        }
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
        {
            throw new FileNotFoundException(
                "找不到 Whisper 模型文件：" + modelPath +
                "。请在设置中配置 GGML 模型（推荐 ggml-base.bin 或更大模型）。");
        }

        Directory.CreateDirectory(config.OutputFolder);
        string target = Path.Combine(config.OutputFolder, outputFileName);
        string tempDir = Path.Combine(Path.GetTempPath(), "BiliToolsGUI.Transcribe",
            "transcribe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            report("去掉文件头 0%", 0.05, "处理文件：" + Path.GetFileName(audioPath));
            string stripped = StripHeader(audioPath, HeaderBytes, "audio_source.mp4",
                fraction => report("去掉文件头 " + (int)Math.Round(fraction * 100) + "%",
                    0.05 + 0.10 * fraction, null), tempDir, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            string wav = Path.Combine(tempDir, "audio.wav");
            report("ffmpeg 提取音频", 0.15, "准备语音转写");
            var ffmpegMonitor = new FfmpegProgressMonitor("提取音频中", 0.15, 0.35,
                report, "准备语音转写");
            ProcessResult extract = ProcessRunner.Run(ffmpegPath,
                "-hide_banner -loglevel info -nostats -progress pipe:1 -nostdin -y -i " +
                Quote(stripped) + " -vn -ac 1 -ar 16000 -c:a pcm_s16le " + Quote(wav),
                true, ffmpegMonitor.OnOutputLine, ffmpegMonitor.OnErrorLine, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (extract.ExitCode != 0)
            {
                throw new Exception("ffmpeg 提取音频失败（退出码 " + extract.ExitCode + "）：" +
                                    Environment.NewLine + extract.LastError);
            }
            ffmpegMonitor.Complete();

            cancellationToken.ThrowIfCancellationRequested();
            string prefix = Path.Combine(tempDir, "transcript");
            string language = string.IsNullOrWhiteSpace(config.Language) ? "zh" : config.Language.Trim();
            string whisperArgs = "-m " + Quote(modelPath) + " -f " + Quote(wav) +
                                 " -l " + Quote(language) + " -osrt -of " + Quote(prefix) + " -pp";
            report("whisper 转写", 0.35, "加载语音模型");
            var whisperMonitor = new WhisperProgressMonitor(0.35, 0.95, report);
            ProcessResult whisper = ProcessRunner.Run(whisperPath, whisperArgs, true,
                whisperMonitor.OnOutputLine, whisperMonitor.OnErrorLine, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (whisper.ExitCode != 0)
            {
                throw new Exception("whisper 转写失败（退出码 " + whisper.ExitCode + "）：" +
                                    Environment.NewLine + whisper.LastError);
            }
            whisperMonitor.Complete();

            string tempSrt = prefix + ".srt";
            if (!File.Exists(tempSrt))
            {
                throw new Exception("whisper-cli 已退出，但没有生成 SRT 文件。");
            }

            cancellationToken.ThrowIfCancellationRequested();
            report("替换敏感词", 0.95, "读取语音转写结果");
            string srt = File.ReadAllText(tempSrt, Encoding.UTF8);
            IReadOnlyList<SensitiveWordRule> rules = config.SensitiveWordRules ?? new List<SensitiveWordRule>();
            string replaced = SensitiveWordReplacer.ApplyToSrt(srt, rules, out int replaceCount);
            string replaceEvent = replaceCount > 0
                ? "敏感词替换：" + replaceCount + " 处"
                : (rules.Count > 0 ? "敏感词规则未命中" : "未配置敏感词规则");
            report("写入字幕", 0.98, replaceEvent);
            File.WriteAllText(target, replaced, new UTF8Encoding(false));
            report("字幕生成完成", 0.98, "输出文件：" + Path.GetFileName(target));
            return target;
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
            catch
            {
            }
        }
    }

    private static string StripHeader(string sourcePath, int deleteCount, string fileName,
        Action<double>? onProgress, string targetDirectory, CancellationToken cancellationToken)
    {
        string target = Path.Combine(targetDirectory, fileName);
        if (string.Equals(target, sourcePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("中间文件与源文件同名，无法写入：" + target);
        }

        using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920);
        if (deleteCount >= source.Length)
        {
            throw new IOException("要删除的字节数（" + deleteCount + "）不小于文件大小：" +
                                  Path.GetFileName(sourcePath));
        }
        source.Seek(deleteCount, SeekOrigin.Begin);
        using var dest = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 81920);
        long totalBytes = source.Length - deleteCount;
        var buffer = new byte[81920];
        long copied = 0;
        int lastPercent = -1;
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            dest.Write(buffer, 0, read);
            copied += read;
            if (onProgress is null || totalBytes <= 0) continue;
            int percent = (int)(copied * 100 / totalBytes);
            if (percent == lastPercent) continue;
            lastPercent = percent;
            onProgress(Math.Min(1d, (double)copied / totalBytes));
        }
        onProgress?.Invoke(1d);
        return target;
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
