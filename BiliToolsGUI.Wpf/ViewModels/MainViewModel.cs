using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BiliToolsGUI.Wpf.Common;
using BiliToolsGUI.Wpf.Models;
using BiliToolsGUI.Wpf.Services;
using BiliToolsGUI.Wpf.Themes;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace BiliToolsGUI.Wpf.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly Dispatcher _dispatcher;
    private readonly ObservableCollection<VideoItem> _videos = new();
    private readonly ObservableCollection<TaskItem> _queue = new();
    private readonly ICollectionView _videosView;
    private CancellationTokenSource? _loadCts;
    private TaskRunner? _runner;

    private string _videoPath = string.Empty;
    private string _outFolder = string.Empty;
    private string _searchText = string.Empty;
    private bool _isRunning;
    private bool _isLoading;
    private bool? _allSelected;
    private bool _suppressSelection;
    private int _finishedCount;
    private string _footerMessage = string.Empty;

    public MainViewModel()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        _videosView = CollectionViewSource.GetDefaultView(_videos);
        _videosView.Filter = FilterVideo;

        SelectCacheFolderCommand = new RelayCommand(() => _ = SelectCacheFolderAsync(), () => !IsRunning);
        SelectOutputFolderCommand = new RelayCommand(SelectOutputFolder, () => !IsRunning);
        RefreshCommand = new RelayCommand(() => _ = ReloadLibraryAsync(), () => !IsRunning);
        ClearSearchCommand = new RelayCommand(() => SearchText = string.Empty);
        AddToQueueCommand = new RelayCommand(AddToQueue, () => !IsRunning);
        BatchRuleCommand = new RelayCommand(ApplyBatchRule, () => !IsRunning && _queue.Count > 0);
        ClearQueueCommand = new RelayCommand(ClearQueue, () => !IsRunning && _queue.Count > 0);
        ClearQueueLocalFilesCommand = new RelayCommand(() => _ = ClearQueueLocalFilesAsync(), () => !IsRunning && _queue.Count > 0);
        ClearLocalVideosCommand = new RelayCommand(() => _ = ClearLocalVideosAsync(), () => !IsRunning && !string.IsNullOrWhiteSpace(VideoPath));
        StartCommand = new RelayCommand(StartProcessing, () => CanStart);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
    }

    public ObservableCollection<TaskItem> Queue => _queue;
    public ICollectionView VideosView => _videosView;

    public RelayCommand SelectCacheFolderCommand { get; }
    public RelayCommand SelectOutputFolderCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand ClearSearchCommand { get; }
    public RelayCommand AddToQueueCommand { get; }
    public RelayCommand BatchRuleCommand { get; }
    public RelayCommand ClearQueueCommand { get; }
    public RelayCommand ClearQueueLocalFilesCommand { get; }
    public RelayCommand ClearLocalVideosCommand { get; }
    public RelayCommand StartCommand { get; }
    public RelayCommand ToggleThemeCommand { get; }

    public Visibility MoonVisibility => ThemeManager.IsDark ? Visibility.Collapsed : Visibility.Visible;
    public Visibility SunVisibility => ThemeManager.IsDark ? Visibility.Visible : Visibility.Collapsed;

    public string VideoPath
    {
        get => _videoPath;
        set
        {
            if (!Set(ref _videoPath, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(VideoPathText));
            OnPropertyChanged(nameof(EmptyTitle));
            OnPropertyChanged(nameof(EmptyDesc));
            ClearLocalVideosCommand.RaiseCanExecuteChanged();
        }
    }

    public string OutFolder
    {
        get => _outFolder;
        set
        {
            if (!Set(ref _outFolder, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(OutFolderText));
            foreach (TaskItem item in _queue) item.NotifyOutFolderChanged();
        }
    }

    public string VideoPathText => string.IsNullOrWhiteSpace(VideoPath) ? "未选择缓存目录" : VideoPath;
    public string OutFolderText => string.IsNullOrWhiteSpace(OutFolder) ? "未选择输出目录" : OutFolder;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!Set(ref _searchText, value ?? string.Empty)) return;
            VideosView.Refresh();
            UpdateSelectionState();
            UpdateLibrarySummary();
            OnPropertyChanged(nameof(EmptyTitle));
            OnPropertyChanged(nameof(EmptyDesc));
            OnPropertyChanged(nameof(SearchClearVisibility));
            OnPropertyChanged(nameof(SearchHintVisibility));
        }
    }

    public Visibility SearchClearVisibility => string.IsNullOrWhiteSpace(SearchText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility SearchHintVisibility => string.IsNullOrWhiteSpace(SearchText) ? Visibility.Visible : Visibility.Collapsed;

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (!Set(ref _isLoading, value)) return;
            OnPropertyChanged(nameof(LibrarySummary));
            OnPropertyChanged(nameof(LibraryEmptyVisibility));
            OnPropertyChanged(nameof(EmptyTitle));
            OnPropertyChanged(nameof(EmptyDesc));
        }
    }

    public string LibrarySummary
    {
        get
        {
            if (IsLoading) return "正在加载缓存列表…";
            int total = _videos.Count;
            if (total == 0) return "共 0 个缓存视频";
            if (string.IsNullOrWhiteSpace(SearchText)) return "共 " + total + " 个缓存视频";
            return "匹配 " + CountVisibleVideos() + " / 共 " + total + " 个缓存视频";
        }
    }

    public int CheckedCount => _videos.Count(v => v.IsChecked);

    public bool? AllSelected
    {
        get => _allSelected;
        set
        {
            if (_suppressSelection)
            {
                if (_allSelected != value)
                {
                    _allSelected = value;
                    OnPropertyChanged();
                }
                return;
            }
            if (!value.HasValue)
            {
                UpdateSelectionState();
                return;
            }
            _suppressSelection = true;
            try
            {
                foreach (VideoItem item in GetVisibleVideos())
                {
                    item.IsChecked = value.Value;
                }
            }
            finally
            {
                _suppressSelection = false;
            }
            UpdateSelectionState();
        }
    }

    public string EmptyTitle
    {
        get
        {
            if (IsLoading) return "正在加载缓存…";
            if (string.IsNullOrWhiteSpace(VideoPath)) return "还没有选择缓存目录";
            if (_videos.Count == 0) return "缓存目录里没有视频";
            return "没有找到匹配的视频";
        }
    }

    public string EmptyDesc
    {
        get
        {
            if (IsLoading) return "正在读取缓存目录中的视频信息。";
            if (string.IsNullOrWhiteSpace(VideoPath)) return "点击右上角“缓存目录”选择 B 站客户端的下载文件夹。";
            if (_videos.Count == 0) return "确认缓存目录是否正确，或点击右上角刷新。";
            return "试试更短的关键词，或搜索 BV 号、文件夹名。";
        }
    }

    public Visibility LibraryEmptyVisibility => IsLoading || CountVisibleVideos() > 0 ? Visibility.Collapsed : Visibility.Visible;
    public Visibility ClearSearchEmptyVisibility => string.IsNullOrWhiteSpace(SearchText) ? Visibility.Collapsed : Visibility.Visible;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!Set(ref _isRunning, value)) return;
            OnPropertyChanged(nameof(IsSettingsEnabled));
            OnPropertyChanged(nameof(StartButtonLabel));
            OnPropertyChanged(nameof(StartButtonCountVisibility));
            OnPropertyChanged(nameof(FooterHeadline));
            UpdateCommands();
        }
    }

    public bool IsSettingsEnabled => !_isRunning;
    public bool CanStart => !_isRunning && _queue.Count > 0;
    public string StartButtonLabel => _isRunning ? "处理中…" : "开始处理";
    public string StartButtonCount => _queue.Count.ToString();
    public Visibility StartButtonCountVisibility => !_isRunning && _queue.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility QueueEmptyVisibility => _queue.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public string QueueSummary
    {
        get
        {
            if (_queue.Count == 0) return "尚未加入任何视频";
            return _queue.Count + " 项 · " + QueuePartsText;
        }
    }

    public string QueuePartsText
    {
        get
        {
            if (_queue.Count == 0) return string.Empty;
            int processing = 0, waiting = 0, failed = 0, skipped = 0, done = 0, canceled = 0;
            foreach (TaskItem item in _queue)
            {
                switch (item.StatusKind)
                {
                    case TaskStatusKind.Processing: processing++; break;
                    case TaskStatusKind.Waiting: waiting++; break;
                    case TaskStatusKind.Failed: failed++; break;
                    case TaskStatusKind.Skipped: skipped++; break;
                    case TaskStatusKind.Completed: done++; break;
                    case TaskStatusKind.Canceled: canceled++; break;
                }
            }
            var parts = new List<string>();
            if (processing > 0) parts.Add(processing + " 项处理中");
            if (waiting > 0) parts.Add(waiting + " 项待处理");
            if (failed > 0) parts.Add(failed + " 项失败");
            if (skipped > 0) parts.Add(skipped + " 项已跳过");
            if (done > 0) parts.Add(done + " 项已完成");
            if (canceled > 0) parts.Add(canceled + " 项已取消");
            return string.Join(" · ", parts);
        }
    }

    public string FooterHeadline
    {
        get
        {
            if (_queue.Count == 0) return "尚未加入任务";
            if (_isRunning) return "处理中 " + _finishedCount + " / " + _queue.Count;
            if (_queue.All(t => t.StatusKind == TaskStatusKind.Completed)) return "全部完成";
            return "共 " + _queue.Count + " 项";
        }
    }

    public string FooterSubText => !string.IsNullOrEmpty(_footerMessage) ? _footerMessage : (string.IsNullOrEmpty(QueuePartsText) ? "—" : QueuePartsText);

    public async Task InitializeAsync()
    {
        AppConfig cfg = ConfigStore.Load();
        ThemeManager.Apply(cfg.DarkTheme);
        OnPropertyChanged(nameof(MoonVisibility));
        OnPropertyChanged(nameof(SunVisibility));
        VideoPath = cfg.VideoPath ?? string.Empty;
        OutFolder = cfg.OutFolder ?? string.Empty;
        await ReloadLibraryAsync();
    }

    public async Task ReloadLibraryAsync()
    {
        _loadCts?.Cancel();
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        string path = VideoPath;
        IsLoading = true;
        try
        {
            List<VideoItem> loaded = await System.Threading.Tasks.Task.Run(() => LoadVideos(path, cts.Token), cts.Token);
            if (cts.IsCancellationRequested) return;

            _suppressSelection = true;
            try
            {
                foreach (VideoItem v in _videos) v.CheckedChanged -= OnVideoCheckedChanged;
                _videos.Clear();
                foreach (VideoItem v in loaded)
                {
                    v.CheckedChanged += OnVideoCheckedChanged;
                    _videos.Add(v);
                }
            }
            finally
            {
                _suppressSelection = false;
            }

            VideosView.Refresh();
            UpdateSelectionState();
            UpdateLibrarySummary();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts)) IsLoading = false;
        }
    }

    public void SaveConfig()
    {
        ConfigStore.Save(new AppConfig { VideoPath = VideoPath, OutFolder = OutFolder, DarkTheme = ThemeManager.IsDark });
    }

    private void ToggleTheme()
    {
        ThemeManager.Toggle();
        OnPropertyChanged(nameof(MoonVisibility));
        OnPropertyChanged(nameof(SunVisibility));
        SaveConfig();
    }

    public void CancelRun()
    {
        _runner?.Cancel();
    }

    private async Task SelectCacheFolderAsync()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "选择客户端下载的根文件夹",
            Multiselect = false
        };
        if (Directory.Exists(VideoPath)) dlg.InitialDirectory = VideoPath;
        bool? result = ShowFolderDialog(dlg);
        if (result == true)
        {
            string selected = dlg.FolderName;
            string? error = PathRules.ValidatePath(selected);
            if (error is not null)
            {
                ShowMessage("缓存目录路径无效：" + error + Environment.NewLine + selected);
                return;
            }
            VideoPath = selected;
            SaveConfig();
            await ReloadLibraryAsync();
        }
    }

    private void SelectOutputFolder()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "选择输出文件夹",
            Multiselect = false
        };
        if (Directory.Exists(OutFolder)) dlg.InitialDirectory = OutFolder;
        bool? result = ShowFolderDialog(dlg);
        if (result == true)
        {
            string selected = dlg.FolderName;
            string? error = PathRules.ValidatePath(selected);
            if (error is not null)
            {
                ShowMessage("输出目录路径无效：" + error + Environment.NewLine + selected);
                return;
            }
            OutFolder = selected;
            SaveConfig();
        }
    }

    private static bool? ShowFolderDialog(OpenFolderDialog dialog)
    {
        Window? owner = Application.Current?.MainWindow;
        return owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
    }

    private void AddToQueue()
    {
        if (IsRunning) return;
        ClearQueueCore();

        foreach (VideoItem video in _videos.Where(v => v.IsChecked))
        {
            var task = new VideoTask(video.FolderPath, TaskOptins.OnlyAudio, 9, "mp3", string.Empty);
            var item = new TaskItem(video, task, _dispatcher, ToggleExpand, RemoveTask, () => OutFolder, OnTaskItemStatusChanged);
            _queue.Add(item);
        }

        ReindexQueue();
        if (_queue.Count > 0) _queue[0].IsExpanded = true;
        _footerMessage = string.Empty;
        UpdateQueueDerived();
    }

    /// <summary>
    /// 一键处理规则：只修改当前队列中的任务；之后重新加入队列时仍按原逻辑创建默认任务。
    /// </summary>
    private void ApplyBatchRule()
    {
        if (IsRunning || _queue.Count == 0) return;

        var dialog = new BatchRuleDialog(_queue.Count);
        Window? owner = Application.Current?.MainWindow;
        if (owner is not null) dialog.Owner = owner;
        bool? result = dialog.ShowDialog();
        if (result != true) return;

        ApplyBatchRuleToQueue(dialog.UseDefaultNaming, dialog.OutputMode, dialog.OutputFormat, dialog.DeleteBytes);
    }

    private void ApplyBatchRuleToQueue(bool useDefaultNaming, TaskOptins outputMode, string format, int deleteBytes)
    {
        if (_queue.Count == 0) return;
        foreach (TaskItem item in _queue)
        {
            if (useDefaultNaming)
            {
                item.OutName = string.Empty;
            }
            else
            {
                item.ApplyAutoFillOutputName();
            }

            switch (outputMode)
            {
                case TaskOptins.OnlyAudio:
                    item.IsAudioMode = true;
                    break;
                case TaskOptins.OnlyVideo:
                    item.IsVideoMode = true;
                    break;
                default:
                    item.IsMixMode = true;
                    break;
            }

            // 设置模式时任务卡片会重置默认格式，所以统一格式必须在模式之后写入。
            item.OutFormatText = format;
            item.DeleteByteText = deleteBytes.ToString();
        }

        _footerMessage = "已对当前队列的 " + _queue.Count + " 个任务应用一键处理规则";
        UpdateQueueDerived();
    }

    private void ClearQueue()
    {
        if (IsRunning) return;
        ClearQueueCore();
        _footerMessage = string.Empty;
        UpdateQueueDerived();
    }

    private void ClearQueueCore()
    {
        foreach (TaskItem item in _queue) item.Detach();
        _queue.Clear();
        ReindexQueue();
    }

    private void RemoveTask(TaskItem item)
    {
        if (IsRunning) return;
        item.Detach();
        _queue.Remove(item);
        ReindexQueue();
        UpdateQueueDerived();
    }

    private void ToggleExpand(TaskItem target)
    {
        bool expand = !target.IsExpanded;
        foreach (TaskItem item in _queue)
        {
            item.IsExpanded = ReferenceEquals(item, target) && expand;
        }
    }

    private void ReindexQueue()
    {
        for (int i = 0; i < _queue.Count; i++) _queue[i].Index = i + 1;
    }

    private async Task ClearLocalVideosAsync()
    {
        if (IsRunning) return;
        if (!Confirm("确定要清空本地的下载文件？确定后可以在回收站找到你删除的文件！")) return;
        if (string.IsNullOrWhiteSpace(VideoPath)) return;
        try
        {
            FileSystem.DeleteDirectory(VideoPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
        catch (Exception ex)
        {
            ShowMessage("删除失败：" + ex.Message, MessageBoxImage.Exclamation);
        }
        await ReloadLibraryAsync();
    }

    private async Task ClearQueueLocalFilesAsync()
    {
        if (IsRunning || _queue.Count == 0) return;
        if (!Confirm("确定要清空序列的本地文件？确定后可以在回收站找到你删除的文件！")) return;
        foreach (TaskItem item in _queue.ToList())
        {
            if (!Directory.Exists(item.VideoPath)) continue;
            try
            {
                FileSystem.DeleteDirectory(item.VideoPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            catch (Exception ex)
            {
                ShowMessage("删除失败：" + ex.Message, MessageBoxImage.Exclamation);
            }
        }
        await ReloadLibraryAsync();
    }

    private void StartProcessing()
    {
        if (_runner is not null) return;
        if (_queue.Count == 0)
        {
            ShowMessage("处理队列里还没有任务：请先在左侧勾选视频并加入队列。");
            return;
        }
        if (string.IsNullOrWhiteSpace(OutFolder))
        {
            ShowMessage("还没设置输出文件夹。");
            return;
        }
        string? outError = PathRules.ValidatePath(OutFolder);
        if (outError is not null)
        {
            ShowMessage("输出目录路径无效：" + outError + Environment.NewLine + OutFolder);
            return;
        }
        if (!Directory.Exists(OutFolder))
        {
            ShowMessage("输出文件夹不存在：" + OutFolder);
            return;
        }

        var problems = new List<string>();
        foreach (TaskItem item in _queue)
        {
            string? sourceError = PathRules.ValidatePath(item.VideoPath);
            if (sourceError is not null)
            {
                problems.Add("源路径（" + item.FolderName + "）：" + sourceError);
            }
            string? nameError = PathRules.ValidateFileName(item.OutName);
            if (nameError is not null)
            {
                problems.Add("输出文件名（" + item.Title + "）：" + nameError);
            }
            string? formatError = PathRules.ValidateFileName(item.OutFormatText);
            if (formatError is not null)
            {
                problems.Add("输出格式（" + item.Title + "）：" + formatError);
            }
        }
        if (problems.Count > 0)
        {
            ShowMessage("路径/文件名不符合 ffmpeg 要求，无法开始处理：" + Environment.NewLine +
                        string.Join(Environment.NewLine, problems));
            return;
        }

        var tasks = _queue.Select(q => q.VideoTask).ToList();
        foreach (TaskItem item in _queue) item.ResetForRun();

        var runner = new TaskRunner(tasks, OutFolder);
        runner.TaskFinished += OnRunnerTaskFinished;
        runner.ProgressChanged += OnRunnerProgressChanged;
        runner.AllCompleted += OnRunnerAllCompleted;
        _runner = runner;
        _finishedCount = 0;
        IsRunning = true;
        _footerMessage = "开始处理：共 " + runner.Total + " 个任务，并行线程数 " + runner.MaxParallel;
        OnPropertyChanged(nameof(FooterSubText));
        OnPropertyChanged(nameof(FooterHeadline));
        _ = System.Threading.Tasks.Task.Run(() => runner.Run());
    }

    private void OnRunnerTaskFinished(VideoTask task, TaskOutcome outcome, string message)
    {
        Dispatch(() =>
        {
            _footerMessage = message;
            OnPropertyChanged(nameof(FooterSubText));
        });
    }

    private void OnRunnerProgressChanged(int succeeded, int skipped, int failed, int finished, int total)
    {
        Dispatch(() =>
        {
            _finishedCount = finished;
            _footerMessage = "已完成 " + finished + " / " + total + "（成功 " + succeeded + "，跳过 " + skipped + "，失败 " + failed + "）";
            OnPropertyChanged(nameof(FooterHeadline));
            OnPropertyChanged(nameof(FooterSubText));
            OnPropertyChanged(nameof(QueueSummary));
            OnPropertyChanged(nameof(QueuePartsText));
        });
    }

    private void OnRunnerAllCompleted(TaskRunSummary summary)
    {
        Dispatch(() =>
        {
            if (_runner is not null)
            {
                _runner.TaskFinished -= OnRunnerTaskFinished;
                _runner.ProgressChanged -= OnRunnerProgressChanged;
                _runner.AllCompleted -= OnRunnerAllCompleted;
                _runner = null;
            }
            IsRunning = false;
            _finishedCount = summary.Total;
            _footerMessage = "处理结束：" + summary.Text;
            UpdateQueueDerived();
            if (summary.Failed > 0)
            {
                ShowMessage("以下任务失败：" + Environment.NewLine + string.Join(Environment.NewLine, summary.Failures), MessageBoxImage.Exclamation);
            }
        });
    }

    private void OnTaskItemStatusChanged()
    {
        UpdateQueueDerived();
    }

    private void UpdateQueueDerived()
    {
        OnPropertyChanged(nameof(QueueSummary));
        OnPropertyChanged(nameof(QueuePartsText));
        OnPropertyChanged(nameof(FooterHeadline));
        OnPropertyChanged(nameof(FooterSubText));
        OnPropertyChanged(nameof(QueueEmptyVisibility));
        OnPropertyChanged(nameof(StartButtonLabel));
        OnPropertyChanged(nameof(StartButtonCount));
        OnPropertyChanged(nameof(StartButtonCountVisibility));
        UpdateCommands();
    }

    private void UpdateCommands()
    {
        SelectCacheFolderCommand.RaiseCanExecuteChanged();
        SelectOutputFolderCommand.RaiseCanExecuteChanged();
        RefreshCommand.RaiseCanExecuteChanged();
        AddToQueueCommand.RaiseCanExecuteChanged();
        BatchRuleCommand.RaiseCanExecuteChanged();
        ClearQueueCommand.RaiseCanExecuteChanged();
        ClearQueueLocalFilesCommand.RaiseCanExecuteChanged();
        ClearLocalVideosCommand.RaiseCanExecuteChanged();
        StartCommand.RaiseCanExecuteChanged();
    }

    private void UpdateSelectionState()
    {
        List<VideoItem> visible = GetVisibleVideos();
        bool? state = visible.Count == 0
            ? false
            : visible.All(v => v.IsChecked) ? true : visible.Any(v => v.IsChecked) ? null : false;
        if (_allSelected != state)
        {
            _allSelected = state;
            OnPropertyChanged(nameof(AllSelected));
        }
        OnPropertyChanged(nameof(CheckedCount));
    }

    private void UpdateLibrarySummary()
    {
        OnPropertyChanged(nameof(LibrarySummary));
        OnPropertyChanged(nameof(LibraryEmptyVisibility));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyDesc));
        OnPropertyChanged(nameof(ClearSearchEmptyVisibility));
    }

    private void OnVideoCheckedChanged(VideoItem item)
    {
        if (_suppressSelection) return;
        UpdateSelectionState();
    }

    private bool FilterVideo(object obj)
    {
        return obj is not VideoItem item || item.Matches(_searchText);
    }

    private List<VideoItem> GetVisibleVideos()
    {
        try
        {
            return VideosView.Cast<VideoItem>().ToList();
        }
        catch
        {
            return new List<VideoItem>();
        }
    }

    private int CountVisibleVideos()
    {
        try
        {
            return VideosView.Cast<VideoItem>().Count();
        }
        catch
        {
            return 0;
        }
    }

    private static List<VideoItem> LoadVideos(string path, CancellationToken token)
    {
        var list = new List<VideoItem>();
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return list;

        string[] dirs;
        try
        {
            dirs = Directory.GetDirectories(path);
        }
        catch
        {
            return list;
        }

        foreach (string dir in dirs)
        {
            if (token.IsCancellationRequested) break;
            try
            {
                list.Add(LoadVideo(dir));
            }
            catch
            {
                // 单个文件夹读取失败不影响整个列表
            }
        }
        return list;
    }

    private static VideoItem LoadVideo(string dir)
    {
        string folderName = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string title = string.Empty, bvid = string.Empty, uname = string.Empty;
        int duration = 0;
        long size = 0;

        string jsonPath = Path.Combine(dir, "videoInfo.json");
        if (File.Exists(jsonPath))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(jsonPath, Encoding.UTF8));
                JsonElement root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    title = GetString(root, "title");
                    bvid = GetString(root, "bvid");
                    uname = GetString(root, "uname");
                    duration = (int)GetLong(root, "duration");
                    size = GetLong(root, "totalSize");
                }
            }
            catch
            {
            }
        }

        if (size <= 0)
        {
            try
            {
                foreach (string file in Directory.GetFiles(dir, "*.m4s"))
                {
                    size += new FileInfo(file).Length;
                }
            }
            catch
            {
            }
        }

        BitmapImage? thumbnail = LoadThumbnail(Path.Combine(dir, "image.jpg"), Path.Combine(dir, "group.jpg"));
        return new VideoItem
        {
            FolderPath = dir,
            FolderName = folderName,
            Title = title,
            Bvid = bvid,
            Uname = uname,
            DurationSeconds = duration,
            SizeBytes = size,
            Thumbnail = thumbnail
        };
    }

    private static string GetString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? el.GetString() ?? string.Empty
            : string.Empty;
    }

    private static long GetLong(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out JsonElement el)) return 0;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out long number)) return number;
        if (el.ValueKind == JsonValueKind.String && long.TryParse(el.GetString(), out long parsed)) return parsed;
        return 0;
    }

    private static BitmapImage? LoadThumbnail(params string[] candidates)
    {
        try
        {
            string? path = candidates.FirstOrDefault(File.Exists);
            if (path is null) return null;
            var bmp = new BitmapImage();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 256;
                bmp.StreamSource = fs;
                bmp.EndInit();
                bmp.Freeze();
            }
            return bmp;
        }
        catch
        {
            return null;
        }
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

    private static void ShowMessage(string message, MessageBoxImage image = MessageBoxImage.Information)
    {
        Window? owner = Application.Current?.MainWindow;
        if (owner is not null)
        {
            MessageBox.Show(owner, message, "缓存视频管理器", MessageBoxButton.OK, image);
        }
        else
        {
            MessageBox.Show(message, "缓存视频管理器", MessageBoxButton.OK, image);
        }
    }

    private static bool Confirm(string message)
    {
        Window? owner = Application.Current?.MainWindow;
        MessageBoxResult result = owner is not null
            ? MessageBox.Show(owner, message, "缓存视频管理器", MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(message, "缓存视频管理器", MessageBoxButton.YesNo, MessageBoxImage.Question);
        return result == MessageBoxResult.Yes;
    }
}
