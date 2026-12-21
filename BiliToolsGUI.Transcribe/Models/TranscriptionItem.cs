using System.IO;
using System.Windows;
using BiliToolsGUI.Transcribe.Common;

namespace BiliToolsGUI.Transcribe.Models;

public enum TranscriptionStatus
{
    Waiting,
    Processing,
    Completed,
    Failed,
    Canceled
}

/// <summary>独立转写列表中的一行。</summary>
public sealed class TranscriptionItem : ObservableObject
{
    private bool _isChecked = true;
    private TranscriptionStatus _status = TranscriptionStatus.Waiting;
    private string _statusText = "等待中";
    private string _phaseText = "等待中";
    private string _eventText = string.Empty;
    private string _errorText = string.Empty;
    private string _outputPath = string.Empty;
    private double _progress;

    public string FolderPath { get; init; } = string.Empty;
    public string FolderName { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Bvid { get; init; } = string.Empty;
    public string AudioPath { get; init; } = string.Empty;
    public string OutputFileName { get; init; } = string.Empty;

    public string TitleDisplay => string.IsNullOrWhiteSpace(Title) ? FolderName : Title;
    public string SourceText => string.IsNullOrWhiteSpace(Bvid)
        ? "缓存文件夹：" + FolderName
        : Bvid + " · " + FolderName;

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (!Set(ref _isChecked, value)) return;
            CheckedChanged?.Invoke(this);
        }
    }

    public event Action<TranscriptionItem>? CheckedChanged;

    public TranscriptionStatus Status => _status;
    public string StatusText => _statusText;
    public string PhaseText => _phaseText;
    public string EventText => _eventText;
    public string ErrorText => _errorText;
    public string OutputPath => _outputPath;
    public string OutputPathDisplay => string.IsNullOrEmpty(_outputPath) ? string.Empty : _outputPath;
    public double Progress => _progress;
    public string ProgressPercentText => Math.Round(_progress * 100) + "%";

    public Visibility ProgressVisibility => _status == TranscriptionStatus.Processing
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility ErrorVisibility => _status == TranscriptionStatus.Failed
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility OutputVisibility => _status == TranscriptionStatus.Completed && _outputPath.Length > 0
        ? Visibility.Visible
        : Visibility.Collapsed;
    public Visibility EventVisibility => string.IsNullOrWhiteSpace(_eventText)
        ? Visibility.Collapsed
        : Visibility.Visible;

    public void Reset()
    {
        _status = TranscriptionStatus.Waiting;
        _statusText = "等待中";
        _phaseText = "等待中";
        _eventText = string.Empty;
        _errorText = string.Empty;
        _outputPath = string.Empty;
        _progress = 0d;
        RaiseState();
    }

    public void BeginRun()
    {
        _status = TranscriptionStatus.Processing;
        _statusText = "处理中";
        _phaseText = "准备处理";
        _eventText = string.Empty;
        _errorText = string.Empty;
        _outputPath = string.Empty;
        _progress = 0d;
        RaiseState();
    }

    public void Report(string phase, double progress, string? eventText)
    {
        if (_status != TranscriptionStatus.Processing) return;
        if (!string.IsNullOrWhiteSpace(phase)) _phaseText = phase;
        if (eventText is not null) _eventText = eventText;
        _progress = Math.Max(_progress, Math.Clamp(progress, 0d, 1d));
        OnPropertyChanged(nameof(PhaseText));
        OnPropertyChanged(nameof(EventText));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressPercentText));
        OnPropertyChanged(nameof(EventVisibility));
    }

    public void Complete(string outputPath)
    {
        _status = TranscriptionStatus.Completed;
        _statusText = "已完成";
        _phaseText = "转写完成";
        _eventText = "输出文件：" + Path.GetFileName(outputPath);
        _outputPath = outputPath;
        _progress = 1d;
        RaiseState();
    }

    public void Fail(string message)
    {
        _status = TranscriptionStatus.Failed;
        _statusText = "失败";
        _phaseText = "处理失败";
        _eventText = string.Empty;
        _errorText = message;
        RaiseState();
    }

    public void Cancel()
    {
        _status = TranscriptionStatus.Canceled;
        _statusText = "已取消";
        _phaseText = "已停止";
        _eventText = string.Empty;
        RaiseState();
    }

    private void RaiseState()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(PhaseText));
        OnPropertyChanged(nameof(EventText));
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(OutputPath));
        OnPropertyChanged(nameof(OutputPathDisplay));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressPercentText));
        OnPropertyChanged(nameof(ProgressVisibility));
        OnPropertyChanged(nameof(EventVisibility));
        OnPropertyChanged(nameof(ErrorVisibility));
        OnPropertyChanged(nameof(OutputVisibility));
    }
}
