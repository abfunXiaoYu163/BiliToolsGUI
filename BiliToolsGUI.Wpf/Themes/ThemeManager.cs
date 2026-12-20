using System.Windows;
using System.Windows.Media;

namespace BiliToolsGUI.Wpf.Themes;

/// <summary>
/// 运行时主题切换：直接修改 ResourceDictionary 里共享的 SolidColorBrush.Color，
/// 这样用 StaticResource 引用这些画刷的样式/模板也会一起刷新。
/// </summary>
public static class ThemeManager
{
    private static readonly Dictionary<string, Dictionary<string, Color>> Palettes = new();

    private static readonly Dictionary<string, Color> Light = new();
    private static readonly Dictionary<string, Color> Dark = new();
    private static readonly Dictionary<string, SolidColorBrush> BrushCache = new();

    static ThemeManager()
    {
        // 基础
        Add("BgBrush", "#EDF0F3", "#12181F");
        Add("PanelBrush", "#FFFFFF", "#1A222B");
        Add("PanelSoftBrush", "#F7F9FB", "#202A34");
        Add("CardBgBrush", "#FFFFFF", "#1D2630");
        Add("SubtleBgBrush", "#FAFBFC", "#161E26");
        Add("LineBrush", "#E2E7EC", "#2A3540");
        Add("LineStrongBrush", "#CBD4DC", "#3A4855");
        Add("DividerBrush", "#E3E9EE", "#2A3540");
        Add("InkBrush", "#16222C", "#E8EEF4");
        Add("Ink2Brush", "#46545F", "#C2CED9");
        Add("Ink3Brush", "#788692", "#8D9BA8");
        Add("Ink4Brush", "#A5B0BA", "#5E6B78");
        Add("MutedTextBrush", "#8D9AA5", "#7A8794");

        // 强调色
        Add("BlueBrush", "#1593CC", "#2F9FD4");
        Add("Blue600Brush", "#0F7FB4", "#5FBBE4");
        Add("BlueSoftBrush", "#E8F5FB", "#1B3342");
        Add("BlueLineBrush", "#9AD5EE", "#2E6F8C");
        Add("CoralBrush", "#E8617A", "#E8617A");
        Add("CoralSoftBrush", "#FDEEF1", "#3A232A");
        Add("CoralInkBrush", "#C24A61", "#F08CA0");
        Add("CoralLineBrush", "#F0B7C2", "#7A3C4A");
        Add("GreenBrush", "#1E9A6A", "#3CB88A");
        Add("GreenSoftBrush", "#E6F5EF", "#16332A");
        Add("GreenInkBrush", "#177E56", "#6BD3A8");

        // 交互状态
        Add("HoverBgBrush", "#F1F4F7", "#232E39");
        Add("HoverBgStrongBrush", "#EBEFF3", "#26323D");
        Add("IconMutedBrush", "#93A1AD", "#6E7C89");
        Add("DisabledBgBrush", "#F1F4F6", "#1C242D");
        Add("DisabledFgBrush", "#8B99A5", "#5F6B77");
        Add("DisabledBtnBgBrush", "#DFE6EC", "#2A343E");
        Add("ChipBgBrush", "#F6F8FA", "#202A34");
        Add("ProgressTrackBrush", "#E6ECF1", "#2A3540");
        Add("ScrollThumbBrush", "#C7D1DA", "#3E4B57");
        Add("ScrollThumbHoverBrush", "#A6B4BF", "#56656F");

        // 输入与列表
        Add("InputBgBrush", "#FFFFFF", "#131B23");
        Add("FieldBgBrush", "#F7F9FB", "#202A34");
        Add("FieldLineBrush", "#E7EDF2", "#2A3540");
        Add("SegBgBrush", "#E8EDF1", "#141B22");
        Add("SegSelectedBgBrush", "#FFFFFF", "#2A3642");
        Add("RowHoverBrush", "#F5F8FA", "#1F2A35");
        Add("RowCheckedBgBrush", "#F1F9FD", "#1A2E3B");
        Add("RowCheckedBorderBrush", "#CFEAF6", "#2E5368");
        Add("CheckBorderBrush", "#B6C1CB", "#4A5866");
        Add("CheckBgBrush", "#FFFFFF", "#131B23");
        Add("InputHoverBorderBrush", "#A9B7C3", "#56656F");
        Add("KbdBgBrush", "#FFFFFF", "#1A222B");
        Add("KbdBorderBrush", "#D8DFE5", "#35424E");
        Add("ThumbBgBrush", "#DCE3E9", "#2A3642");

        // 按钮与结果面板
        Add("SoftButtonBgBrush", "#F1FAFD", "#1E3442");
        Add("SoftButtonBorderBrush", "#CFE7F3", "#2E6F8C");
        Add("SoftButtonHoverBgBrush", "#E3F4FB", "#24465A");
        Add("SoftButtonHoverBorderBrush", "#B6DEEF", "#3E8CB0");
        Add("SoftButtonPressedBgBrush", "#D8EFF9", "#2A5068");
        Add("DoneResultBgBrush", "#F4FBF8", "#17271F");
        Add("DoneResultBorderBrush", "#CDEBDF", "#2F5A48");
        Add("DoneResultIconBgBrush", "#D6F0E5", "#223F33");
        Add("ErrorResultBgBrush", "#FFF7F8", "#2A1B20");
        Add("ErrorResultBorderBrush", "#F5D2D9", "#5A3038");
        Add("ErrorResultIconBgBrush", "#FBE0E5", "#3D2229");

        // 提示框
        Add("TooltipBgBrush", "#16222C", "#26323D");
        Add("TooltipFgBrush", "#F3F7FA", "#F3F7FA");
        Add("TooltipLabelBrush", "#93A7B6", "#A9B7C4");
        Add("TooltipAccentBrush", "#8FD9F6", "#8FD9F6");
        Add("TooltipSeparatorBrush", "#21FFFFFF", "#2BFFFFFF");
        Add("TooltipValueBrush", "#FFFFFF", "#FFFFFF");

        // 任务状态
        Add("StatusWaitingBg", "#F0F3F6", "#26313C");
        Add("StatusWaitingFg", "#46545F", "#A9B7C4");
        Add("StatusProcessingBg", "#E8F5FB", "#1B3342");
        Add("StatusProcessingFg", "#0F7FB4", "#5FBBE4");
        Add("StatusDoneBg", "#E6F5EF", "#16332A");
        Add("StatusDoneFg", "#1E9A6A", "#6BD3A8");
        Add("StatusFailedBg", "#FDEEF1", "#3A232A");
        Add("StatusFailedFg", "#C24A61", "#F08CA0");
        Add("StatusSkippedBg", "#FFF4E2", "#3A2F1B");
        Add("StatusSkippedFg", "#B07515", "#E0B25C");
        Add("CardDoneBg", "#FBFCFD", "#171F27");
        Add("CardFailedBg", "#FFFAFB", "#241B1F");

        Palettes["light"] = Light;
        Palettes["dark"] = Dark;
    }

    public static bool IsDark { get; private set; }

    public static event Action? ThemeChanged;

    public static void Apply(bool dark)
    {
        IsDark = dark;
        Dictionary<string, Color> palette = dark ? Dark : Light;
        Application? app = Application.Current;
        if (app is not null)
        {
            foreach (KeyValuePair<string, Color> pair in palette)
            {
                // 编译后的 BAML 资源画刷会被冻结，不能直接改 Color；
                // 统一用新画刷覆盖 Application 级资源，XAML 侧通过 DynamicResource 跟随更新。
                var brush = new SolidColorBrush(pair.Value);
                brush.Freeze();
                app.Resources[pair.Key] = brush;
            }
        }
        BrushCache.Clear();
        ThemeChanged?.Invoke();
    }

    public static void Toggle() => Apply(!IsDark);

    public static SolidColorBrush Brush(string key)
    {
        if (BrushCache.TryGetValue(key, out SolidColorBrush? cached)) return cached;
        Application? app = Application.Current;
        if (app?.TryFindResource(key) is SolidColorBrush brush)
        {
            BrushCache[key] = brush;
            return brush;
        }
        var fallback = new SolidColorBrush(Colors.Transparent);
        fallback.Freeze();
        return fallback;
    }

    private static void Add(string key, string lightHex, string darkHex)
    {
        Light[key] = ToColor(lightHex);
        Dark[key] = ToColor(darkHex);
    }

    private static Color ToColor(string hex)
    {
        return (Color)ColorConverter.ConvertFromString(hex);
    }
}
