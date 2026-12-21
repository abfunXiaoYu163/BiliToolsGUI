using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace BiliToolsGUI.Transcribe.Services;

/// <summary>
/// 读取 ffmpeg 的 -progress pipe:1 输出和 stderr 日志：
/// - stdout 的 out_time_us / progress 用于计算百分比；
/// - stderr 的 Duration / Input / Output / Stream mapping / 错误行转成文件处理事件。
/// </summary>
internal sealed class FfmpegProgressMonitor
{
    private static readonly Regex DurationRegex = new(@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex InputFileRegex = new(@"from '(.*)':\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex OutputFileRegex = new(@"to '(.*)':\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex StreamMappingRegex = new(@"^\s*Stream #\d+:\d+.*->\s*#\d+:\d+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly object _gate = new();
    private readonly Action<string, double, string?> _report;
    private readonly string _stage;
    private readonly double _startOverall;
    private readonly double _endOverall;
    private double _durationSeconds;
    private double _outTimeSeconds;
    private string? _speedText;
    private string _lastEvent;
    private bool _ended;

    public FfmpegProgressMonitor(string stage, double startOverall, double endOverall,
        Action<string, double, string?> report, string? initialEvent = null)
    {
        _stage = stage;
        _startOverall = startOverall;
        _endOverall = endOverall;
        _report = report;
        _lastEvent = string.IsNullOrWhiteSpace(initialEvent) ? "启动 ffmpeg" : initialEvent;
    }

    public void OnOutputLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        if (line.StartsWith("out_time_us=", StringComparison.Ordinal))
        {
            if (double.TryParse(line.AsSpan("out_time_us=".Length), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double us))
            {
                lock (_gate) _outTimeSeconds = us / 1_000_000d;
            }
        }
        else if (line.StartsWith("out_time_ms=", StringComparison.Ordinal))
        {
            // ffmpeg 的 out_time_ms 实际单位也是微秒；旧版本可能没有 out_time_us。
            if (double.TryParse(line.AsSpan("out_time_ms=".Length), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double us))
            {
                lock (_gate) _outTimeSeconds = us / 1_000_000d;
            }
        }
        else if (line.StartsWith("out_time=", StringComparison.Ordinal))
        {
            string value = line.Substring("out_time=".Length).Trim();
            if (!value.StartsWith("-", StringComparison.Ordinal) &&
                TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out TimeSpan time))
            {
                lock (_gate) _outTimeSeconds = time.TotalSeconds;
            }
        }
        else if (line.StartsWith("speed=", StringComparison.Ordinal))
        {
            string value = line.Substring("speed=".Length).Trim();
            if (!string.IsNullOrEmpty(value) && value != "N/A")
            {
                lock (_gate) _speedText = value;
            }
        }
        else if (line.StartsWith("progress=", StringComparison.Ordinal))
        {
            bool end = string.Equals(line.Substring("progress=".Length).Trim(), "end", StringComparison.OrdinalIgnoreCase);
            ReportProgress(end);
        }
    }

    public void OnErrorLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        string? eventText = null;

        if (line.StartsWith("Input #0", StringComparison.Ordinal))
        {
            eventText = "输入：" + ExtractFileName(line, InputFileRegex);
        }
        else if (line.StartsWith("Output #0", StringComparison.Ordinal))
        {
            eventText = "输出：" + ExtractFileName(line, OutputFileRegex);
        }
        else if (line.StartsWith("Stream mapping:", StringComparison.Ordinal))
        {
            eventText = "开始映射音视频流";
        }
        else if (StreamMappingRegex.IsMatch(line))
        {
            eventText = "流映射：" + TrimForUi(line.Trim());
        }
        else if (line.Contains("Duration:", StringComparison.Ordinal))
        {
            Match match = DurationRegex.Match(line);
            if (match.Success)
            {
                double seconds = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 3600d +
                                 int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 60d +
                                 double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                lock (_gate) _durationSeconds = seconds;
                eventText = "时长：" + FormatClock(seconds);
            }
        }
        else if (IsErrorLine(line))
        {
            eventText = "ffmpeg：" + TrimForUi(line.Trim());
        }

        if (eventText is null) return;
        lock (_gate) _lastEvent = eventText;
        ReportProgress(false);
    }

    /// <summary>ffmpeg 正常退出后确保进度落到结束位置。</summary>
    public void Complete()
    {
        ReportProgress(true);
    }

    private void ReportProgress(bool end)
    {
        double progress;
        string phase;
        string eventText;
        lock (_gate)
        {
            if (end && _ended) return;
            double internalProgress = 1d;
            if (!end)
            {
                internalProgress = _durationSeconds > 0
                    ? Math.Clamp(_outTimeSeconds / _durationSeconds, 0d, 1d)
                    : 0d;
            }
            progress = _startOverall + (_endOverall - _startOverall) * internalProgress;
            _ended |= end;
            string elapsed = FormatClock(_outTimeSeconds);
            string duration = _durationSeconds > 0 ? FormatClock(_durationSeconds) : "--:--";
            phase = end
                ? _stage + " 完成"
                : _stage + " " + elapsed + " / " + duration +
                  (string.IsNullOrWhiteSpace(_speedText) ? string.Empty : " · " + _speedText);
            eventText = _lastEvent;
        }
        _report(phase, progress, eventText);
    }

    private static string ExtractFileName(string line, Regex regex)
    {
        Match match = regex.Match(line.TrimEnd());
        if (!match.Success) return "媒体流";
        string path = match.Groups[1].Value;
        try
        {
            return Path.GetFileName(path);
        }
        catch
        {
            return TrimForUi(path);
        }
    }

    private static bool IsErrorLine(string line)
    {
        return line.Contains("Error", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Invalid data", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Conversion failed", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("No such file", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Permission denied", StringComparison.OrdinalIgnoreCase);
    }

    private static string TrimForUi(string text, int maxLength = 220)
    {
        return text.Length <= maxLength ? text : text.Substring(0, maxLength) + "…";
    }

    private static string FormatClock(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
        TimeSpan time = TimeSpan.FromSeconds(seconds);
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes:00}:{time.Seconds:00}";
    }
}
