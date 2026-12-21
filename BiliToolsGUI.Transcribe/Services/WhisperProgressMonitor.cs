using System.Globalization;
using System.Text.RegularExpressions;

namespace BiliToolsGUI.Transcribe.Services;

/// <summary>
/// 读取 whisper-cli 的控制台输出：
/// - stderr 的 "progress = N%" 映射到任务百分比；
/// - stdout 的转写片段作为当前文件事件。
/// </summary>
internal sealed class WhisperProgressMonitor
{
    private static readonly Regex ProgressRegex = new(@"progress\s*=\s*(\d+(?:\.\d+)?)\s*%",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SegmentRegex =
        new(@"^\s*\[(?<start>\d{2}:\d{2}:\d{2}[.,]\d{3})\s*-->\s*(?<end>\d{2}:\d{2}:\d{2}[.,]\d{3})\]\s*(?<text>.*)$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly object _gate = new();
    private readonly Action<string, double, string?> _report;
    private readonly double _startOverall;
    private readonly double _endOverall;
    private double _percent;
    private string _phase = "准备语音转写";
    private string _lastEvent = "加载语音模型";
    private bool _completed;

    public WhisperProgressMonitor(double startOverall, double endOverall,
        Action<string, double, string?> report)
    {
        _startOverall = startOverall;
        _endOverall = endOverall;
        _report = report;
    }

    public void OnOutputLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        Match match = SegmentRegex.Match(line.TrimEnd());
        if (!match.Success) return;
        string text = match.Groups["text"].Value.Trim();
        if (text.Length > 0)
        {
            lock (_gate)
            {
                _lastEvent = "转写：" + TrimForUi(text, 180);
                ReportLocked();
            }
        }
    }

    public void OnErrorLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;

        Match progress = ProgressRegex.Match(line);
        if (progress.Success &&
            double.TryParse(progress.Groups[1].Value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out double percent))
        {
            lock (_gate)
            {
                _percent = Math.Max(_percent, Math.Clamp(percent, 0d, 100d));
                _phase = "转写中 " + (int)Math.Round(_percent) + "%";
                ReportLocked();
            }
            return;
        }

        string? eventText = null;
        if (line.Contains("loading model", StringComparison.OrdinalIgnoreCase))
        {
            eventText = "加载语音模型";
        }
        else if (line.Contains("read_audio_data:", StringComparison.OrdinalIgnoreCase))
        {
            eventText = "读取音频数据";
        }
        else if (line.Contains("main: processing", StringComparison.OrdinalIgnoreCase))
        {
            eventText = "开始语音转写";
        }
        else if (line.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
                 line.Contains("error", StringComparison.OrdinalIgnoreCase))
        {
            eventText = "whisper：" + TrimForUi(line.Trim());
        }
        if (eventText is not null)
        {
            lock (_gate)
            {
                _lastEvent = eventText;
                ReportLocked();
            }
        }
    }

    public void Complete()
    {
        lock (_gate)
        {
            _percent = 100d;
            _completed = true;
            _phase = "转写完成";
            _lastEvent = "语音识别完成";
            ReportLocked();
        }
    }

    /// <summary>必须在持有 _gate 时调用；让进度和事件按读取顺序落到 UI 队列。</summary>
    private void ReportLocked()
    {
        double ratio = _completed ? 1d : Math.Clamp(_percent / 100d, 0d, 1d);
        double progress = _startOverall + (_endOverall - _startOverall) * ratio;
        _report(_phase, progress, _lastEvent);
    }

    private static string TrimForUi(string text, int maxLength = 220)
    {
        return text.Length <= maxLength ? text : text[..maxLength] + "…";
    }
}
