using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BiliToolsGUI.Transcribe.Common;
using BiliToolsGUI.Transcribe.Models;
using BiliToolsGUI.Transcribe.Services;
using Microsoft.Win32;

namespace BiliToolsGUI.Transcribe.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly Dispatcher _dispatcher;
    private readonly ObservableCollection<TranscriptionItem> _items = new();
    private string _cacheRoot = string.Empty;
    private string _outputFolder = string.Empty;
    private bool _isRunning;
    private bool _isScanning;
    private bool _suppressSelectionEvents;
    private string _footerMessage = "请选择缓存目录，然后点击“扫描缓存”。";
    private CancellationTokenSource? _runCts;

    public MainViewModel()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        TranscriptionConfig cfg = TranscriptionSettingsStore.Load();
        _cacheRoot = cfg.CacheRoot;
        _outputFolder = cfg.OutputFolder;

        SelectCacheFolderCommand = new RelayCommand(() => _ = SelectCacheFolderAsync(), () => IsIdle);
        SelectOutputFolderCommand = new RelayCommand(SelectOutputFolder, () => IsIdle);
        SettingsCommand = new RelayCommand(OpenSettings, () => IsIdle);
        RefreshCommand = new RelayCommand(() => _ = ReloadAsync(),
            () => IsIdle && !string.IsNullOrWhiteSpace(CacheRoot));
        SelectAllCommand = new RelayCommand(() => SetAllChecked(true),
            () => IsIdle && _items.Count > 0);
        ClearSelectionCommand = new RelayCommand(() => SetAllChecked(false),
            () => IsIdle && _items.Count > 0);
        OpenOutputFolderCommand = new RelayCommand(OpenOutputFolder,
            () => IsIdle && Directory.Exists(OutputFolder));
        StartCommand = new RelayCommand(() => _ = StartAsync(), () => CanStart);
        StopCommand = new RelayCommand(Stop, () => IsRunning);
    }

    public ObservableCollection<TranscriptionItem> Items => _items;

    public RelayCommand SelectCacheFolderCommand { get; }
    public RelayCommand SelectOutputFolderCommand { get; }
    public RelayCommand SettingsCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand ClearSelectionCommand { get; }
    public RelayCommand OpenOutputFolderCommand { get; }
    public RelayCommand StartCommand { get; }
    public RelayCommand StopCommand { get; }

    public string CacheRoot
    {
        get => _cacheRoot;
        set
        {
            if (!Set(ref _cacheRoot, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(CacheRootText));
            OnPropertyChanged(nameof(EmptyTitle));
            OnPropertyChanged(nameof(EmptyDesc));
            UpdateCommands();
        }
    }

    public string OutputFolder
    {
        get => _outputFolder;
        set
        {
            if (!Set(ref _outputFolder, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(OutputFolderText));
            UpdateCommands();
        }
    }

    public string CacheRootText => string.IsNullOrWhiteSpace(CacheRoot) ? "未选择缓存目录" : CacheRoot;
    public string OutputFolderText => string.IsNullOrWhiteSpace(OutputFolder) ? "未选择输出目录" : OutputFolder;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!Set(ref _isRunning, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(StartButtonLabel));
            OnPropertyChanged(nameof(StopVisibility));
            UpdateSummary();
            UpdateCommands();
        }
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (!Set(ref _isScanning, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(EmptyTitle));
            OnPropertyChanged(nameof(EmptyDesc));
            UpdateSummary();
            UpdateCommands();
        }
    }

    public bool IsIdle => !IsRunning && !IsScanning;
    public bool CanStart => IsIdle && SelectedCount > 0 && !string.IsNullOrWhiteSpace(OutputFolder);
    public int SelectedCount => _items.Count(item => item.IsChecked);
    public string StartButtonLabel => IsRunning ? "转写中…" : "开始转写";
    public Visibility StopVisibility => IsRunning ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EmptyVisibility => _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public string EmptyTitle
    {
        get
        {
            if (IsScanning) return "正在扫描缓存…";
            if (string.IsNullOrWhiteSpace(CacheRoot)) return "还没有选择缓存目录";
            return "没有找到可转写的视频";
        }
    }

    public string EmptyDesc
    {
        get
        {
            if (IsScanning) return "正在读取缓存目录中的视频信息和音频轨。";
            if (string.IsNullOrWhiteSpace(CacheRoot)) return "选择 B 站客户端的下载根目录后，点击“扫描缓存”。";
            return "请确认缓存目录下存在带音频轨的 .m4s 视频文件夹，然后点击“扫描缓存”。";
        }
    }

    public string SummaryText
    {
        get
        {
            if (_items.Count == 0) return "尚未扫描到视频";
            int done = _items.Count(i => i.Status == TranscriptionStatus.Completed);
            int failed = _items.Count(i => i.Status == TranscriptionStatus.Failed);
            string text = "共 " + _items.Count + " 个视频 · 已选 " + SelectedCount + " 个";
            if (done > 0) text += " · 完成 " + done;
            if (failed > 0) text += " · 失败 " + failed;
            return text;
        }
    }

    public string FooterMessage
    {
        get => _footerMessage;
        private set => Set(ref _footerMessage, value ?? string.Empty);
    }

    public async Task InitializeAsync()
    {
        if (!string.IsNullOrWhiteSpace(CacheRoot) && Directory.Exists(CacheRoot))
        {
            await ReloadAsync();
        }
    }

    public async Task ReloadAsync()
    {
        if (IsRunning || IsScanning) return;
        string root = CacheRoot;
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            ClearItems();
            FooterMessage = "请选择有效的缓存目录。";
            UpdateSummary();
            return;
        }

        IsScanning = true;
        FooterMessage = "正在扫描缓存目录…";
        List<CacheVideo> found;
        try
        {
            found = await System.Threading.Tasks.Task.Run(() => CacheScanner.Scan(root));
        }
        catch (Exception ex)
        {
            FooterMessage = "扫描失败：" + ex.Message;
            IsScanning = false;
            return;
        }

        ClearItems();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CacheVideo video in found)
        {
            string outputName = BuildOutputFileName(video, usedNames);
            var item = new TranscriptionItem
            {
                FolderPath = video.FolderPath,
                FolderName = video.FolderName,
                Title = video.Title,
                Bvid = video.Bvid,
                AudioPath = video.AudioPath,
                OutputFileName = outputName
            };
            item.CheckedChanged += OnItemCheckedChanged;
            _items.Add(item);
        }

        IsScanning = false;
        FooterMessage = found.Count > 0
            ? "已扫描到 " + found.Count + " 个带音频轨的缓存视频。转写前请确认输出目录和转写设置。"
            : "没有找到带音频轨的缓存视频。";
        OnPropertyChanged(nameof(EmptyVisibility));
        UpdateSummary();
    }

    private void ClearItems()
    {
        _suppressSelectionEvents = true;
        try
        {
            foreach (TranscriptionItem item in _items) item.CheckedChanged -= OnItemCheckedChanged;
            _items.Clear();
        }
        finally
        {
            _suppressSelectionEvents = false;
        }
    }

    private static string BuildOutputFileName(CacheVideo video, HashSet<string> used)
    {
        string baseName = PathRules.SanitizeFileName(video.Title);
        if (baseName.Length > 80) baseName = baseName.Substring(0, 80).TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(baseName)) baseName = PathRules.SanitizeFileName(video.FolderName);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "subtitle";

        string candidate = baseName;
        if (used.Contains(candidate + ".srt"))
        {
            string folder = PathRules.SanitizeFileName(video.FolderName);
            candidate = folder.Length > 0 ? baseName + "_" + folder : baseName + "_1";
            int index = 2;
            while (used.Contains(candidate + ".srt"))
            {
                candidate = baseName + "_" + folder + "_" + index;
                index++;
            }
        }
        used.Add(candidate + ".srt");
        return candidate + ".srt";
    }

    private void OnItemCheckedChanged(TranscriptionItem item)
    {
        if (_suppressSelectionEvents) return;
        UpdateSelectionState();
    }

    private void SetAllChecked(bool value)
    {
        _suppressSelectionEvents = true;
        try
        {
            foreach (TranscriptionItem item in _items) item.IsChecked = value;
        }
        finally
        {
            _suppressSelectionEvents = false;
        }
        UpdateSelectionState();
    }

    private void UpdateSelectionState()
    {
        OnPropertyChanged(nameof(SelectedCount));
        UpdateSummary();
        UpdateCommands();
    }

    private void UpdateSummary()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(EmptyVisibility));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyDesc));
        OnPropertyChanged(nameof(StartButtonLabel));
        OnPropertyChanged(nameof(StopVisibility));
    }

    private void UpdateCommands()
    {
        SelectCacheFolderCommand.RaiseCanExecuteChanged();
        SelectOutputFolderCommand.RaiseCanExecuteChanged();
        SettingsCommand.RaiseCanExecuteChanged();
        RefreshCommand.RaiseCanExecuteChanged();
        SelectAllCommand.RaiseCanExecuteChanged();
        ClearSelectionCommand.RaiseCanExecuteChanged();
        OpenOutputFolderCommand.RaiseCanExecuteChanged();
        StartCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
    }

    private void OpenSettings()
    {
        if (!IsIdle) return;
        var dialog = new TranscriptionSettingsDialog();
        Window? owner = Application.Current?.MainWindow;
        if (owner is not null) dialog.Owner = owner;
        bool? result = dialog.ShowDialog();
        if (result == true) FooterMessage = "转写设置已保存。";
    }

    private async Task SelectCacheFolderAsync()
    {
        if (!IsIdle) return;
        var dialog = new OpenFolderDialog
        {
            Title = "选择缓存根目录",
            Multiselect = false
        };
        if (Directory.Exists(CacheRoot)) dialog.InitialDirectory = CacheRoot;
        if (ShowFolderDialog(dialog) != true) return;
        if (!Directory.Exists(dialog.FolderName))
        {
            ShowMessage("选择的缓存目录不存在。");
            return;
        }
        CacheRoot = dialog.FolderName;
        SaveFolders();
        await ReloadAsync();
    }

    private void SelectOutputFolder()
    {
        if (!IsIdle) return;
        var dialog = new OpenFolderDialog
        {
            Title = "选择输出目录",
            Multiselect = false
        };
        if (Directory.Exists(OutputFolder)) dialog.InitialDirectory = OutputFolder;
        if (ShowFolderDialog(dialog) != true) return;
        if (!Directory.Exists(dialog.FolderName))
        {
            ShowMessage("选择的输出目录不存在。");
            return;
        }
        OutputFolder = dialog.FolderName;
        SaveFolders();
        FooterMessage = "输出目录已更新。";
    }

    private static bool? ShowFolderDialog(OpenFolderDialog dialog)
    {
        Window? owner = Application.Current?.MainWindow;
        return owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
    }

    private void SaveFolders()
    {
        try
        {
            TranscriptionConfig config = TranscriptionSettingsStore.Load();
            config.CacheRoot = CacheRoot;
            config.OutputFolder = OutputFolder;
            TranscriptionSettingsStore.Save(config);
        }
        catch (Exception ex)
        {
            FooterMessage = "保存配置失败：" + ex.Message;
        }
    }

    private void OpenOutputFolder()
    {
        if (!Directory.Exists(OutputFolder)) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + OutputFolder + "\"")
            {
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    private async Task StartAsync()
    {
        if (!IsIdle) return;
        List<TranscriptionItem> selected = _items.Where(item => item.IsChecked).ToList();
        if (selected.Count == 0)
        {
            ShowMessage("请先勾选要转写的视频。");
            return;
        }
        if (string.IsNullOrWhiteSpace(OutputFolder) || !Directory.Exists(OutputFolder))
        {
            ShowMessage("请先选择有效的输出目录。");
            return;
        }

        TranscriptionConfig config = TranscriptionSettingsStore.Load();
        config.CacheRoot = CacheRoot;
        config.OutputFolder = OutputFolder;
        string ffmpeg = TranscriptionSettingsStore.ResolvePath(config.FfmpegExecutable);
        string whisper = TranscriptionSettingsStore.ResolvePath(config.WhisperExecutable);
        string model = TranscriptionSettingsStore.ResolvePath(config.WhisperModel);
        if (string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg))
        {
            ShowMessage("找不到 FFmpeg：" + Environment.NewLine + ffmpeg +
                        Environment.NewLine + "请在“转写设置”中配置 ffmpeg.exe。");
            return;
        }
        if (string.IsNullOrWhiteSpace(whisper) || !File.Exists(whisper))
        {
            ShowMessage("找不到 Whisper 程序：" + Environment.NewLine + whisper +
                        Environment.NewLine +
                        "请在“转写设置”中配置 whisper-cli.exe（需保留同目录 DLL）。");
            return;
        }
        if (string.IsNullOrWhiteSpace(model) || !File.Exists(model))
        {
            ShowMessage("找不到 Whisper 模型：" + Environment.NewLine + model +
                        Environment.NewLine + "请在“转写设置”中配置 ggml-base.bin 或更大的 GGML 模型。");
            return;
        }
        try
        {
            TranscriptionSettingsStore.Save(config);
        }
        catch (Exception ex)
        {
            ShowMessage("保存转写设置失败：" + ex.Message);
            return;
        }

        _runCts = new CancellationTokenSource();
        CancellationToken token = _runCts.Token;
        IsRunning = true;
        foreach (TranscriptionItem item in selected) item.Reset();
        FooterMessage = "开始转写：共 " + selected.Count + " 个视频。";
        int success = 0;
        int failed = 0;
        bool canceled = false;
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                if (token.IsCancellationRequested)
                {
                    canceled = true;
                    break;
                }
                TranscriptionItem item = selected[i];
                item.BeginRun();
                FooterMessage = "正在转写 " + (i + 1) + " / " + selected.Count + "：" + item.TitleDisplay;
                try
                {
                    string path = await System.Threading.Tasks.Task.Run(() =>
                        TranscriptionPipeline.Run(item.AudioPath, item.OutputFileName, config, token,
                            (phase, progress, eventText) =>
                                Dispatch(() => item.Report(phase, progress, eventText))), token);
                    if (token.IsCancellationRequested)
                    {
                        item.Cancel();
                        canceled = true;
                        break;
                    }
                    item.Complete(path);
                    success++;
                    UpdateSummary();
                }
                catch (OperationCanceledException)
                {
                    item.Cancel();
                    canceled = true;
                    break;
                }
                catch (Exception ex)
                {
                    item.Fail(ex.Message);
                    failed++;
                    UpdateSummary();
                }
            }
            FooterMessage = canceled
                ? "已停止：成功 " + success + " 个，失败 " + failed + " 个。"
                : "转写完成：共 " + selected.Count + " 个，成功 " + success + " 个，失败 " + failed + " 个。";
        }
        finally
        {
            _runCts?.Dispose();
            _runCts = null;
            IsRunning = false;
            UpdateSummary();
        }
    }

    private void Stop()
    {
        if (!IsRunning) return;
        FooterMessage = "正在停止当前转写…";
        _runCts?.Cancel();
    }

    private void Dispatch(Action action)
    {
        if (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished) return;
        try
        {
            _dispatcher.BeginInvoke(action, DispatcherPriority.Background);
        }
        catch
        {
        }
    }

    private static void ShowMessage(string message)
    {
        Window? owner = Application.Current?.MainWindow;
        if (owner is not null)
        {
            MessageBox.Show(owner, message, "BiliToolsGUI.Transcribe", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(message, "BiliToolsGUI.Transcribe", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
