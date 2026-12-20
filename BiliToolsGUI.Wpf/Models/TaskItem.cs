using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using BiliToolsGUI.Wpf.Common;
using BiliToolsGUI.Wpf.Services;
using BiliToolsGUI.Wpf.Themes;

namespace BiliToolsGUI.Wpf.Models;

public enum TaskStatusKind
{
    Waiting,
    Processing,
    Completed,
    Skipped,
    Failed,
    Canceled
}

/// <summary>
/// 队列卡片的数据对象：包装旧项目的 VideoTask，并把状态/选项转成界面可绑定的属性。
/// 处理逻辑仍然全部在 VideoTask / TaskRunner 里。
/// </summary>
public sealed class TaskItem : ObservableObject
{
    private readonly VideoItem _video;
    private readonly Dispatcher _dispatcher;
    private readonly Action<TaskItem> _toggleExpanded;
    private readonly Action<TaskItem> _removeRequested;
    private readonly Func<string> _outFolderProvider;
    private readonly Action? _statusChanged;
    private readonly string _groupName = "mode_" + Guid.NewGuid().ToString("N");

    private int _index;
    private bool _isExpanded;
    private string _displayStatus = "等待中";
    private TaskStatusKind _statusKind = TaskStatusKind.Waiting;
    private string _phaseText = "等待中";
    private string _progressEventText = string.Empty;
    private double _progress;
    private string _outputFileName = string.Empty;
    private string _deleteByteText;

    public TaskItem(VideoItem video, VideoTask task, Dispatcher dispatcher,
                    Action<TaskItem> toggleExpanded, Action<TaskItem> removeRequested,
                    Func<string> outFolderProvider, Action? statusChanged = null)
    {
        _video = video;
        VideoTask = task;
        _dispatcher = dispatcher;
        _toggleExpanded = toggleExpanded;
        _removeRequested = removeRequested;
        _outFolderProvider = outFolderProvider;
        _statusChanged = statusChanged;
        _deleteByteText = task.DeleteByte.ToString();

        ToggleExpandedCommand = new RelayCommand(() => _toggleExpanded(this));
        RemoveCommand = new RelayCommand(() => _removeRequested(this));
        OpenOutputLocationCommand = new RelayCommand(OpenOutputLocation, () => StatusKind == TaskStatusKind.Completed);
        OpenCacheLocationCommand = new RelayCommand(OpenCacheLocation);
        AutoFillOutputNameCommand = new RelayCommand(FillOutputName);

        VideoTask.StatusChanged += OnVideoTaskStatusChanged;
        VideoTask.ProgressChanged += OnVideoTaskProgressChanged;
        ThemeManager.ThemeChanged += OnThemeChanged;
    }

    public VideoTask VideoTask { get; }

    public string Title => _video.TitleDisplay;
    public string Bvid => _video.BvidDisplay;
    public string FolderName => _video.FolderName;
    public string VideoPath => _video.FolderPath;

    public RelayCommand ToggleExpandedCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand OpenOutputLocationCommand { get; }
    public RelayCommand OpenCacheLocationCommand { get; }
    public RelayCommand AutoFillOutputNameCommand { get; }

    public string GroupName => _groupName;

    private static readonly string[] FormatOptionsValue = { "mp3", "mp4" };
    public IReadOnlyList<string> FormatOptions => FormatOptionsValue;

    public int Index
    {
        get => _index;
        set
        {
            if (Set(ref _index, value)) OnPropertyChanged(nameof(IndexText));
        }
    }

    public string IndexText => Index.ToString("00");

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (!Set(ref _isExpanded, value)) return;
            RaiseVisualState();
        }
    }

    public string DisplayStatus => _displayStatus;
    public TaskStatusKind StatusKind => _statusKind;
    public string PhaseText => _phaseText;
    public string ProgressEventText => _progressEventText;
    public double Progress => _progress;
    public string ProgressPercentText => Math.Round(_progress * 100) + "%";
    public Visibility ProgressEventVisibility => string.IsNullOrWhiteSpace(_progressEventText)
        ? Visibility.Collapsed
        : Visibility.Visible;

    public string StatusLabel => _statusKind switch
    {
        TaskStatusKind.Waiting => "等待中",
        TaskStatusKind.Processing => "处理中",
        TaskStatusKind.Completed => "已完成",
        TaskStatusKind.Skipped => "已跳过",
        TaskStatusKind.Failed => "失败",
        TaskStatusKind.Canceled => "已取消",
        _ => "等待中"
    };

    public Brush StatusBackground => _statusKind switch
    {
        TaskStatusKind.Processing => ThemeManager.Brush("StatusProcessingBg"),
        TaskStatusKind.Completed => ThemeManager.Brush("StatusDoneBg"),
        TaskStatusKind.Failed => ThemeManager.Brush("StatusFailedBg"),
        TaskStatusKind.Skipped => ThemeManager.Brush("StatusSkippedBg"),
        _ => ThemeManager.Brush("StatusWaitingBg")
    };

    public Brush StatusForeground => _statusKind switch
    {
        TaskStatusKind.Processing => ThemeManager.Brush("StatusProcessingFg"),
        TaskStatusKind.Completed => ThemeManager.Brush("StatusDoneFg"),
        TaskStatusKind.Failed => ThemeManager.Brush("StatusFailedFg"),
        TaskStatusKind.Skipped => ThemeManager.Brush("StatusSkippedFg"),
        _ => ThemeManager.Brush("StatusWaitingFg")
    };

    public Brush CardBorderBrush
    {
        get
        {
            if (_statusKind == TaskStatusKind.Failed) return ThemeManager.Brush("CoralLineBrush");
            if (_statusKind == TaskStatusKind.Processing || _isExpanded) return ThemeManager.Brush("BlueLineBrush");
            return ThemeManager.Brush("LineBrush");
        }
    }

    public Brush CardBackground => _statusKind switch
    {
        TaskStatusKind.Failed => ThemeManager.Brush("CardFailedBg"),
        TaskStatusKind.Completed => ThemeManager.Brush("CardDoneBg"),
        _ => ThemeManager.Brush("CardBgBrush")
    };

    public bool IsDone => _statusKind == TaskStatusKind.Completed;
    public bool IsFailed => _statusKind == TaskStatusKind.Failed;
    public bool IsSkipped => _statusKind == TaskStatusKind.Skipped;

    public Visibility SettingsVisibility => _isExpanded ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SummaryVisibility => _isExpanded ? Visibility.Collapsed : Visibility.Visible;
    public Visibility ProgressVisibility => _statusKind == TaskStatusKind.Processing ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DoneResultVisibility => _isExpanded && _statusKind == TaskStatusKind.Completed ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ErrorResultVisibility => _isExpanded && (_statusKind == TaskStatusKind.Failed || _statusKind == TaskStatusKind.Skipped) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DotVisibility => _statusKind is TaskStatusKind.Waiting or TaskStatusKind.Skipped or TaskStatusKind.Canceled ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SpinnerVisibility => _statusKind == TaskStatusKind.Processing ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CheckVisibility => _statusKind == TaskStatusKind.Completed ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AlertVisibility => _statusKind == TaskStatusKind.Failed ? Visibility.Visible : Visibility.Collapsed;

    public string ErrorText => _displayStatus;

    public string OutputFilePath
    {
        get
        {
            if (string.IsNullOrEmpty(_outputFileName)) return string.Empty;
            string folder = _outFolderProvider();
            return string.IsNullOrWhiteSpace(folder) ? _outputFileName : Path.Combine(folder, _outputFileName);
        }
    }

    public string SummaryText => _statusKind switch
    {
        TaskStatusKind.Completed => _outputFileName,
        TaskStatusKind.Failed or TaskStatusKind.Skipped => _displayStatus,
        _ => OutputFileName
    };

    // ---------------- 设置项（对应旧 SingleTask 控件） ----------------

    public bool IsAudioMode
    {
        get => VideoTask.opt == TaskOptins.OnlyAudio;
        set
        {
            if (value) SetMode(TaskOptins.OnlyAudio);
        }
    }

    public bool IsVideoMode
    {
        get => VideoTask.opt == TaskOptins.OnlyVideo;
        set
        {
            if (value) SetMode(TaskOptins.OnlyVideo);
        }
    }

    public bool IsMixMode
    {
        get => VideoTask.opt == TaskOptins.Mix;
        set
        {
            if (value) SetMode(TaskOptins.Mix);
        }
    }

    private void SetMode(TaskOptins mode)
    {
        if (VideoTask.opt == mode) return;
        VideoTask.opt = mode;
        OnPropertyChanged(nameof(IsAudioMode));
        OnPropertyChanged(nameof(IsVideoMode));
        OnPropertyChanged(nameof(IsMixMode));
        // 与旧 SingleTask 的 RadioButton_CheckedChanged 行为一致：切换模式时重置默认格式
        OutFormatText = mode == TaskOptins.OnlyAudio ? "mp3" : "mp4";
        OnPropertyChanged(nameof(OutputFileName));
        OnPropertyChanged(nameof(SummaryText));
    }

    public string OutFormatText
    {
        get => VideoTask.OutFormat ?? string.Empty;
        set
        {
            string v = value ?? string.Empty;
            string cleaned = PathRules.SanitizeFileName(v);
            bool changed = (VideoTask.OutFormat ?? string.Empty) != cleaned;
            if (changed)
            {
                VideoTask.OutFormat = cleaned;
                OnPropertyChanged();
                OnPropertyChanged(nameof(OutputFileName));
                OnPropertyChanged(nameof(SummaryText));
            }
            else if (v != cleaned)
            {
                OnPropertyChanged(); // 把含空格/非法字符的输入推回清理后的值
            }
        }
    }

    public string OutName
    {
        get => VideoTask.OutName ?? string.Empty;
        set
        {
            string v = value ?? string.Empty;
            string cleaned = PathRules.SanitizeFileName(v);
            bool changed = (VideoTask.OutName ?? string.Empty) != cleaned;
            if (changed)
            {
                VideoTask.OutName = cleaned;
                OnPropertyChanged();
                OnPropertyChanged(nameof(OutputFileName));
                OnPropertyChanged(nameof(SummaryText));
            }
            else if (v != cleaned)
            {
                OnPropertyChanged(); // 实时移除空格/非法字符
            }
        }
    }

    public string DeleteByteText
    {
        get => _deleteByteText;
        set
        {
            string v = value ?? string.Empty;
            var sb = new StringBuilder(v.Length);
            foreach (char c in v)
            {
                if (c >= '0' && c <= '9') sb.Append(c);
            }
            string digits = sb.ToString();
            if (digits.Length > 9) digits = digits.Substring(0, 9);
            if (!Set(ref _deleteByteText, digits))
            {
                if (v != digits) OnPropertyChanged(); // 推回只含数字的值
                return;
            }
            if (int.TryParse(digits, out int parsed)) VideoTask.DeleteByte = parsed;
            if (v != digits) OnPropertyChanged();
        }
    }

    public string OutputFileName
    {
        get
        {
            string name = string.IsNullOrWhiteSpace(OutName) ? FolderName : OutName.Trim();
            string ext = string.IsNullOrWhiteSpace(OutFormatText)
                ? (VideoTask.opt == TaskOptins.OnlyAudio ? "mp3" : "mp4")
                : OutFormatText.Trim().TrimStart('.');
            return name + "." + ext;
        }
    }

    // ---------------- 状态 ----------------

    public void ResetForRun()
    {
        _outputFileName = string.Empty;
        _progressEventText = string.Empty;
        VideoTask.ReportStatus("等待中");
        ApplyStatus("等待中");
        OnPropertyChanged(nameof(ProgressEventText));
        OnPropertyChanged(nameof(ProgressEventVisibility));
    }

    public void Detach()
    {
        VideoTask.StatusChanged -= OnVideoTaskStatusChanged;
        VideoTask.ProgressChanged -= OnVideoTaskProgressChanged;
        ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged()
    {
        OnPropertyChanged(nameof(StatusBackground));
        OnPropertyChanged(nameof(StatusForeground));
        OnPropertyChanged(nameof(CardBorderBrush));
        OnPropertyChanged(nameof(CardBackground));
    }

    public void NotifyOutFolderChanged()
    {
        OnPropertyChanged(nameof(OutputFilePath));
    }

    private void OnVideoTaskStatusChanged(object? sender, EventArgs e)
    {
        string status = VideoTask.Status;
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished) return;
        try
        {
            _dispatcher.BeginInvoke(new Action(() => ApplyStatus(status)), DispatcherPriority.Background);
        }
        catch
        {
        }
    }

    private void OnVideoTaskProgressChanged(object? sender, TaskProgressEventArgs e)
    {
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished) return;
        try
        {
            _dispatcher.BeginInvoke(new Action(() => ApplyProgress(e)), DispatcherPriority.Background);
        }
        catch
        {
        }
    }

    private void ApplyProgress(TaskProgressEventArgs e)
    {
        if (_statusKind is TaskStatusKind.Completed or TaskStatusKind.Failed or
            TaskStatusKind.Skipped or TaskStatusKind.Canceled)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(e.Phase)) _phaseText = e.Phase;
        if (e.EventText is not null) _progressEventText = e.EventText;
        _progress = Math.Clamp(e.Progress, 0d, 1d);

        OnPropertyChanged(nameof(PhaseText));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressPercentText));
        OnPropertyChanged(nameof(ProgressEventText));
        OnPropertyChanged(nameof(ProgressEventVisibility));
    }

    private void ApplyStatus(string status)
    {
        _displayStatus = status ?? string.Empty;
        (TaskStatusKind kind, string phase, double progress, string? output) = ParseStatus(_displayStatus, _outputFileName);
        _statusKind = kind;
        _phaseText = phase;
        _progress = progress;
        if (output is not null) _outputFileName = output;

        OnPropertyChanged(nameof(DisplayStatus));
        OnPropertyChanged(nameof(StatusKind));
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(PhaseText));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressPercentText));
        OnPropertyChanged(nameof(StatusBackground));
        OnPropertyChanged(nameof(StatusForeground));
        OnPropertyChanged(nameof(CardBorderBrush));
        OnPropertyChanged(nameof(CardBackground));
        OnPropertyChanged(nameof(IsDone));
        OnPropertyChanged(nameof(IsFailed));
        OnPropertyChanged(nameof(IsSkipped));
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(OutputFilePath));
        OnPropertyChanged(nameof(SummaryText));
        RaiseVisualState();
        OpenOutputLocationCommand.RaiseCanExecuteChanged();
        _statusChanged?.Invoke();
    }

    private void RaiseVisualState()
    {
        OnPropertyChanged(nameof(SettingsVisibility));
        OnPropertyChanged(nameof(SummaryVisibility));
        OnPropertyChanged(nameof(ProgressVisibility));
        OnPropertyChanged(nameof(DoneResultVisibility));
        OnPropertyChanged(nameof(ErrorResultVisibility));
        OnPropertyChanged(nameof(DotVisibility));
        OnPropertyChanged(nameof(SpinnerVisibility));
        OnPropertyChanged(nameof(CheckVisibility));
        OnPropertyChanged(nameof(AlertVisibility));
        OnPropertyChanged(nameof(CardBorderBrush));
    }

    private static (TaskStatusKind kind, string phase, double progress, string? outputName) ParseStatus(string status, string currentOutput)
    {
        if (string.IsNullOrWhiteSpace(status) || status == "等待中")
        {
            return (TaskStatusKind.Waiting, "等待中", 0, currentOutput);
        }
        if (status == "已取消")
        {
            return (TaskStatusKind.Canceled, "已取消", 0, currentOutput);
        }
        if (status == "完成" || status.StartsWith("完成：", StringComparison.Ordinal))
        {
            string name = status.StartsWith("完成：", StringComparison.Ordinal)
                ? status.Substring("完成：".Length)
                : currentOutput;
            return (TaskStatusKind.Completed, "处理完成", 1.0, name);
        }
        if (status.StartsWith("跳过", StringComparison.Ordinal))
        {
            return (TaskStatusKind.Skipped, status, 0, currentOutput);
        }
        if (status.StartsWith("失败", StringComparison.Ordinal))
        {
            return (TaskStatusKind.Failed, "处理失败", 0, currentOutput);
        }
        if (status == "开始处理…")
        {
            return (TaskStatusKind.Processing, "准备中", 0.01, currentOutput);
        }
        if (status == "分析文件…")
        {
            return (TaskStatusKind.Processing, "分析文件", 0.03, currentOutput);
        }
        if (status.StartsWith("去掉文件头", StringComparison.Ordinal))
        {
            return (TaskStatusKind.Processing, status.TrimEnd('…'), 0.06, currentOutput);
        }
        if (status.StartsWith("ffmpeg 转码", StringComparison.Ordinal))
        {
            return (TaskStatusKind.Processing, status.TrimEnd('…'), 0.30, currentOutput);
        }
        if (status.StartsWith("ffmpeg 合并", StringComparison.Ordinal))
        {
            return (TaskStatusKind.Processing, status.TrimEnd('…'), 0.30, currentOutput);
        }
        return (TaskStatusKind.Processing, status.TrimEnd('…'), 0.1, currentOutput);
    }

    private void OpenOutputLocation()
    {
        try
        {
            string path = OutputFilePath;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
                return;
            }
            string folder = _outFolderProvider();
            if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true });
            }
        }
        catch
        {
        }
    }

    private void OpenCacheLocation()
    {
        try
        {
            if (Directory.Exists(VideoPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + VideoPath + "\"") { UseShellExecute = true });
            }
        }
        catch
        {
        }
    }

    /// <summary>用视频标题生成一个合法的输出文件名（不含扩展名），并写入 OutName。</summary>
    private void FillOutputName()
    {
        string title = _video.TitleDisplay;
        string name = PathRules.SanitizeFileName(title);
        if (name.Length > 80) name = name.Substring(0, 80).TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(name)) name = PathRules.SanitizeFileName(FolderName);
        OutName = name;
    }

    /// <summary>供一键处理规则调用：按视频标题填充输出文件名。</summary>
    public void ApplyAutoFillOutputName()
    {
        FillOutputName();
    }
}
