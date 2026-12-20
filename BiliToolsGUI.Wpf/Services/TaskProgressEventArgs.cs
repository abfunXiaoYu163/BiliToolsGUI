namespace BiliToolsGUI.Wpf.Services;

/// <summary>任务进度事件：包含阶段文字、整体进度和最近一条文件处理事件。</summary>
public sealed class TaskProgressEventArgs : EventArgs
{
    public TaskProgressEventArgs(double progress, string phase, string? eventText = null)
    {
        Progress = Math.Clamp(progress, 0d, 1d);
        Phase = phase ?? string.Empty;
        EventText = eventText;
    }

    /// <summary>任务整体进度，0~1。</summary>
    public double Progress { get; }

    /// <summary>当前阶段/进度文字，例如“合并中 00:15 / 04:33 · 2.1x”。</summary>
    public string Phase { get; }

    /// <summary>最近一条文件处理事件；null 表示沿用上一次事件文字。</summary>
    public string? EventText { get; }
}
