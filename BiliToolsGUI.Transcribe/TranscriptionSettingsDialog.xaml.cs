using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using BiliToolsGUI.Transcribe.Services;
using Microsoft.Win32;

namespace BiliToolsGUI.Transcribe;

public partial class TranscriptionSettingsDialog : Window
{
    private readonly ObservableCollection<SensitiveWordRule> _rules = new();

    public TranscriptionSettingsDialog()
    {
        InitializeComponent();

        TranscriptionConfig config = TranscriptionSettingsStore.Load();
        FfmpegBox.Text = config.FfmpegExecutable;
        WhisperExeBox.Text = config.WhisperExecutable;
        WhisperModelBox.Text = config.WhisperModel;
        LanguageBox.ItemsSource = new[] { "zh", "auto", "en", "ja", "ko" };
        LanguageBox.Text = config.Language;
        foreach (SensitiveWordRule rule in config.SensitiveWordRules)
        {
            _rules.Add(new SensitiveWordRule { From = rule.From, To = rule.To });
        }
        RulesItems.ItemsSource = _rules;
        UpdateEmptyHint();
    }

    private void BrowseFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        BrowseFile(FfmpegBox, "选择 ffmpeg.exe",
            "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*");
    }

    private void BrowseWhisper_Click(object sender, RoutedEventArgs e)
    {
        BrowseFile(WhisperExeBox, "选择 whisper-cli.exe",
            "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*");
    }

    private void BrowseModel_Click(object sender, RoutedEventArgs e)
    {
        BrowseFile(WhisperModelBox, "选择 GGML 模型文件",
            "GGML 模型 (*.bin)|*.bin|所有文件 (*.*)|*.*");
    }

    private void BrowseFile(TextBox target, string title, string filter)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true
        };
        string resolved = TranscriptionSettingsStore.ResolvePath(target.Text);
        string? directory = Path.GetDirectoryName(resolved);
        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            dialog.InitialDirectory = directory;
        }
        if (dialog.ShowDialog(this) == true)
        {
            target.Text = dialog.FileName;
        }
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        _rules.Add(new SensitiveWordRule { From = string.Empty, To = "***" });
        UpdateEmptyHint();
    }

    private void RemoveRule_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SensitiveWordRule rule)
        {
            _rules.Remove(rule);
            UpdateEmptyHint();
        }
    }

    private void UpdateEmptyHint()
    {
        EmptyRulesHint.Visibility = _rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string ffmpeg = (FfmpegBox.Text ?? string.Empty).Trim();
        string executable = (WhisperExeBox.Text ?? string.Empty).Trim();
        string model = (WhisperModelBox.Text ?? string.Empty).Trim();
        string language = (LanguageBox.Text ?? string.Empty).Trim();
        if (ffmpeg.Length == 0)
        {
            MessageBox.Show(this, "请填写 ffmpeg.exe 的路径。", "转写设置",
                MessageBoxButton.OK, MessageBoxImage.Information);
            FfmpegBox.Focus();
            return;
        }
        if (executable.Length == 0)
        {
            MessageBox.Show(this, "请填写 whisper-cli.exe 的路径。", "转写设置",
                MessageBoxButton.OK, MessageBoxImage.Information);
            WhisperExeBox.Focus();
            return;
        }
        if (model.Length == 0)
        {
            MessageBox.Show(this, "请填写 GGML 模型文件的路径。", "转写设置",
                MessageBoxButton.OK, MessageBoxImage.Information);
            WhisperModelBox.Focus();
            return;
        }
        if (language.Length == 0) language = "zh";

        var rules = new List<SensitiveWordRule>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (SensitiveWordRule rule in _rules)
        {
            string from = (rule.From ?? string.Empty).Trim();
            if (from.Length == 0 || !seen.Add(from)) continue;
            rules.Add(new SensitiveWordRule { From = from, To = rule.To ?? string.Empty });
        }

        TranscriptionConfig config = TranscriptionSettingsStore.Load();
        config.FfmpegExecutable = ffmpeg;
        config.WhisperExecutable = executable;
        config.WhisperModel = model;
        config.Language = language;
        config.SensitiveWordRules = rules;
        try
        {
            TranscriptionSettingsStore.Save(config);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存转写设置失败：" + ex.Message, "转写设置",
                MessageBoxButton.OK, MessageBoxImage.Exclamation);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
