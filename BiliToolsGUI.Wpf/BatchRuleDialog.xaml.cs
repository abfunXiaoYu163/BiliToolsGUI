using System.Windows;
using System.Windows.Controls;
using BiliToolsGUI.Wpf.Common;
using BiliToolsGUI.Wpf.Services;

namespace BiliToolsGUI.Wpf;

public partial class BatchRuleDialog : Window
{
    private bool _ready;

    public BatchRuleDialog(int queueCount)
    {
        _ready = false;
        InitializeComponent();
        ScopeText.Text = "仅应用当前处理队列中的 " + queueCount +
                         " 个任务；后续重新加入队列时会按原逻辑覆盖，不继承本次规则。";
        FormatBox.ItemsSource = new[] { "mp3", "mp4" };
        FormatBox.Text = "mp3";
        DeleteByteBox.Text = "9";
        _ready = true;
    }

    public bool UseDefaultNaming => DefaultNameRadio.IsChecked == true;

    public TaskOptins OutputMode
    {
        get
        {
            if (AudioModeRadio.IsChecked == true) return TaskOptins.OnlyAudio;
            if (VideoModeRadio.IsChecked == true) return TaskOptins.OnlyVideo;
            return TaskOptins.Mix;
        }
    }

    public string OutputFormat { get; private set; } = "mp3";

    public int DeleteBytes { get; private set; } = 9;

    private void ModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        FormatBox.Text = AudioModeRadio.IsChecked == true ? "mp3" : "mp4";
    }

    private void DeleteByteBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) return;
        string value = DeleteByteBox.Text ?? string.Empty;
        char[] digits = value.Where(char.IsDigit).Take(9).ToArray();
        string cleaned = new string(digits);
        if (!string.Equals(value, cleaned, StringComparison.Ordinal))
        {
            int caret = DeleteByteBox.CaretIndex;
            DeleteByteBox.Text = cleaned;
            DeleteByteBox.CaretIndex = Math.Min(caret, cleaned.Length);
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        string format = PathRules.SanitizeFileName(FormatBox.Text ?? string.Empty).Trim().TrimStart('.');
        if (string.IsNullOrWhiteSpace(format))
        {
            MessageBox.Show(this, "请填写输出格式名称，例如 mp3 或 mp4。", "一键处理规则",
                MessageBoxButton.OK, MessageBoxImage.Information);
            FormatBox.Focus();
            return;
        }

        if (!int.TryParse(DeleteByteBox.Text?.Trim(), out int deleteBytes) || deleteBytes < 0)
        {
            MessageBox.Show(this, "删除字节数必须是非负整数，默认是 9。", "一键处理规则",
                MessageBoxButton.OK, MessageBoxImage.Information);
            DeleteByteBox.Focus();
            return;
        }

        OutputFormat = format;
        DeleteBytes = deleteBytes;
        DialogResult = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
