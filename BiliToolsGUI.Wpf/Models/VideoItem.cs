using System.Windows;
using System.Windows.Media.Imaging;
using BiliToolsGUI.Wpf.Common;

namespace BiliToolsGUI.Wpf.Models;

public sealed class VideoItem : ObservableObject
{
    public string FolderPath { get; init; } = string.Empty;
    public string FolderName { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Bvid { get; init; } = string.Empty;
    public string Uname { get; init; } = string.Empty;
    public int DurationSeconds { get; init; }
    public long SizeBytes { get; init; }
    public BitmapImage? Thumbnail { get; init; }

    public string TitleDisplay => string.IsNullOrWhiteSpace(Title) ? FolderName : Title;
    public string UnameDisplay => string.IsNullOrWhiteSpace(Uname) ? "未知 UP 主" : Uname;
    public string BvidDisplay => string.IsNullOrWhiteSpace(Bvid) ? "—" : Bvid;
    public string DurationText => FormatDuration(DurationSeconds);
    public Visibility DurationVisibility => DurationSeconds > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string SizeText => "缓存 " + FormatSize(SizeBytes);

    private bool _isChecked;
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (!Set(ref _isChecked, value)) return; // 通知行内复选框/行背景立即刷新
            CheckedChanged?.Invoke(this);
        }
    }

    public event Action<VideoItem>? CheckedChanged;

    public bool Matches(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        string q = query.Trim();
        return TitleDisplay.Contains(q, StringComparison.OrdinalIgnoreCase)
            || Uname.Contains(q, StringComparison.OrdinalIgnoreCase)
            || Bvid.Contains(q, StringComparison.OrdinalIgnoreCase)
            || FolderName.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatDuration(int seconds)
    {
        if (seconds <= 0) return "00:00";
        int h = seconds / 3600;
        int m = seconds % 3600 / 60;
        int s = seconds % 60;
        return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m:00}:{s:00}";
    }

    private static string FormatSize(long bytes)
    {
        const double kb = 1024d;
        const double mb = kb * 1024;
        const double gb = mb * 1024;
        if (bytes >= gb) return (bytes / gb).ToString("0.00") + " GB";
        if (bytes >= mb) return (bytes / mb).ToString("0.0") + " MB";
        if (bytes >= kb) return (bytes / kb).ToString("0") + " KB";
        return bytes + " B";
    }
}
