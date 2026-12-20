namespace BiliToolsGUI.Wpf.Models;

/// <summary>一条弹幕（从 B 站缓存目录的 dm1/dm2... protobuf 文件解析）。</summary>
public sealed class DanmakuItem
{
    public int TimeMs { get; init; }
    public int Mode { get; init; }
    public int FontSize { get; init; }
    public uint Color { get; init; }
    public string Content { get; init; } = string.Empty;
    /// <summary>B 站大会员专属渐变色弹幕（DanmakuElem.colorful = 60001）。</summary>
    public bool IsVipGradient { get; init; }

    // 由 DanmakuCanvas 计算出来的布局信息
    public int Lane { get; set; } = -1;
    public bool Visible { get; set; }
}
