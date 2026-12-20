using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using BiliToolsGUI.Wpf.Common;
using BiliToolsGUI.Wpf.Models;
using BiliToolsGUI.Wpf.Services;

namespace BiliToolsGUI.Wpf;

public partial class PreviewWindow : Window
{
    private readonly DispatcherTimer _timer;
    private CancellationTokenSource? _loadCts;
    private VideoItem? _video;
    private string? _previewPath;
    private IReadOnlyList<DanmakuItem> _danmaku = Array.Empty<DanmakuItem>();
    private bool _isPlaying;
    private bool _danmakuEnabled = true;
    private bool _updatingSlider;
    private bool _isSeeking;
    private bool _uiReady;
    private bool _mediaOpened;
    private bool _pendingPlay = true;
    private int _uiTick;
    private string _lastTimeText = string.Empty;

    public PreviewWindow(VideoItem video)
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += Timer_Tick;
        _uiReady = true;
        LoadVideo(video);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(WndProc);
        }
        WindowAnimationHelper.EnableNativeAnimations(this);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WindowBoundsHelper.WM_GETMINMAXINFO)
        {
            WindowBoundsHelper.Apply(hwnd, lParam, MinWidth, MinHeight);
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void LoadVideo(VideoItem video)
    {
        _video = video;
        Title = video.TitleDisplay + " - 视频预览";
        TitleText.Text = video.TitleDisplay;
        TitleText.ToolTip = video.TitleDisplay;

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _loadCts = cts;

        _timer.Stop();
        _mediaOpened = false;
        _isPlaying = false;
        _isSeeking = false;
        _pendingPlay = true;
        try
        {
            Media.Stop();
            Media.Close();
        }
        catch
        {
        }
        Media.Source = null;
        DanmakuLayer.SetItems(null);
        DanmakuCountText.Text = string.Empty;
        DanmakuToggleText.Text = "弹幕";
        DanmakuToggleButton.IsEnabled = false;
        DanmakuToggleButton.Opacity = 1;
        _danmaku = Array.Empty<DanmakuItem>();
        _danmakuEnabled = true;
        DanmakuLayer.DanmakuEnabled = true;

        LoadingOverlay.Visibility = Visibility.Visible;
        ErrorOverlay.Visibility = Visibility.Collapsed;
        LoadingText.Text = "正在准备预览…";
        CurrentTimeText.Text = "00:00";
        _lastTimeText = "00:00";
        _uiTick = 0;
        DurationText.Text = "00:00";
        _updatingSlider = true;
        ProgressSlider.Maximum = 1;
        ProgressSlider.Value = 0;
        _updatingSlider = false;
        PlayPauseButton.IsEnabled = false;
        UpdatePlayIcon();
        DeleteOldPreview();

        _ = LoadAsync(video, cts.Token);
    }

    private async Task LoadAsync(VideoItem video, CancellationToken token)
    {
        try
        {
            string? pathError = PathRules.ValidatePath(video.FolderPath);
            if (pathError is not null) throw new InvalidOperationException("源路径无效：" + pathError);

            LoadingText.Text = "正在准备预览…";
            string previewPath = await Task.Run(() => PreviewService.CreatePreview(video.FolderPath, token), token);
            token.ThrowIfCancellationRequested();

            LoadingText.Text = "正在读取弹幕…";
            List<DanmakuItem> danmaku = await Task.Run(() => DanmakuParser.LoadFromFolder(video.FolderPath), token);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_video, video)) return;

            _previewPath = previewPath;
            _danmaku = danmaku;
            DanmakuLayer.SetItems(danmaku);
            int vipCount = danmaku.Count(d => d.IsVipGradient);
            DanmakuCountText.Text = danmaku.Count > 0
                ? "弹幕 " + danmaku.Count + " 条" + (vipCount > 0 ? "（大会员渐变 " + vipCount + " 条）" : string.Empty)
                : "无弹幕";
            DanmakuToggleButton.IsEnabled = danmaku.Count > 0;
            DanmakuToggleText.Text = danmaku.Count > 0 ? "弹幕 开" : "无弹幕";

            LoadingText.Text = "正在加载视频…";
            Media.Volume = VolumeSlider.Value;
            Media.Source = new Uri(previewPath, UriKind.Absolute);
            Media.Play();
            _isPlaying = true;
            _pendingPlay = false;
            UpdatePlayIcon();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) ShowError(ex.Message);
        }
    }

    private void ShowError(string message)
    {
        LoadingOverlay.Visibility = Visibility.Collapsed;
        ErrorOverlay.Visibility = Visibility.Visible;
        ErrorText.Text = "无法预览：" + message;
        PlayPauseButton.IsEnabled = false;
        _timer.Stop();
        DanmakuLayer.Pause();
    }

    private void Media_MediaOpened(object sender, RoutedEventArgs e)
    {
        _mediaOpened = true;
        LoadingOverlay.Visibility = Visibility.Collapsed;
        ErrorOverlay.Visibility = Visibility.Collapsed;
        double durationSeconds = Media.NaturalDuration.HasTimeSpan ? Media.NaturalDuration.TimeSpan.TotalSeconds : 0;
        DurationText.Text = FormatTime(TimeSpan.FromSeconds(durationSeconds));
        _updatingSlider = true;
        ProgressSlider.Maximum = Math.Max(1, durationSeconds);
        ProgressSlider.Value = 0;
        _updatingSlider = false;
        Media.Volume = VolumeSlider.Value;
        PlayPauseButton.IsEnabled = true;
        if (_pendingPlay)
        {
            Media.Play();
            _isPlaying = true;
            _pendingPlay = false;
            UpdatePlayIcon();
        }
        DanmakuLayer.Resume();
        DanmakuLayer.SeekTo(0);
        _timer.Start();
    }

    private void Media_MediaEnded(object sender, RoutedEventArgs e)
    {
        _isPlaying = false;
        UpdatePlayIcon();
        _timer.Stop();
        DanmakuLayer.SetTime(Media.Position.TotalMilliseconds);
        DanmakuLayer.Pause();
    }

    private void Media_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        _isPlaying = false;
        UpdatePlayIcon();
        ShowError("视频播放失败：" + e.ErrorException?.Message);
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e) => TogglePlay();

    private void TogglePlay()
    {
        if (!_mediaOpened || Media.Source is null) return;
        if (_isPlaying)
        {
            Media.Pause();
            _isPlaying = false;
            DanmakuLayer.Pause();
        }
        else
        {
            if (Media.NaturalDuration.HasTimeSpan &&
                Media.Position >= Media.NaturalDuration.TimeSpan - TimeSpan.FromMilliseconds(100))
            {
                Media.Position = TimeSpan.Zero;
                DanmakuLayer.SeekTo(0);
            }
            Media.Play();
            _isPlaying = true;
            _timer.Start();
            DanmakuLayer.Resume();
        }
        UpdatePlayIcon();
    }

    private void UpdatePlayIcon()
    {
        PlayIcon.Visibility = _isPlaying ? Visibility.Collapsed : Visibility.Visible;
        PauseIcon.Visibility = _isPlaying ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (!_mediaOpened || _isSeeking) return;
        TimeSpan position = Media.Position;
        DanmakuLayer.SetTime(position.TotalMilliseconds);
        string timeText = FormatTime(position);
        if (timeText != _lastTimeText)
        {
            _lastTimeText = timeText;
            CurrentTimeText.Text = timeText;
        }
        _uiTick++;
        if (_uiTick % 6 == 0)
        {
            _updatingSlider = true;
            ProgressSlider.Value = Math.Min(ProgressSlider.Maximum, position.TotalSeconds);
            _updatingSlider = false;
        }
    }

    private void ProgressSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isSeeking = true;
        DanmakuLayer.Pause();
    }

    private void ProgressSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSeeking) return;
        _isSeeking = false;
        SeekTo(ProgressSlider.Value);
        if (_isPlaying) DanmakuLayer.Resume();
    }

    private void ProgressSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_uiReady || _updatingSlider || !_mediaOpened) return;
        if (_isSeeking)
        {
            CurrentTimeText.Text = FormatTime(TimeSpan.FromSeconds(e.NewValue));
        }
        else
        {
            SeekTo(e.NewValue);
        }
    }

    private void SeekTo(double seconds)
    {
        if (!_mediaOpened) return;
        double max = Media.NaturalDuration.HasTimeSpan ? Media.NaturalDuration.TimeSpan.TotalSeconds : ProgressSlider.Maximum;
        seconds = Math.Max(0, Math.Min(max, seconds));
        Media.Position = TimeSpan.FromSeconds(seconds);
        _lastTimeText = FormatTime(TimeSpan.FromSeconds(seconds));
        CurrentTimeText.Text = _lastTimeText;
        DanmakuLayer.SeekTo(seconds * 1000);
        _updatingSlider = true;
        ProgressSlider.Value = seconds;
        _updatingSlider = false;
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_uiReady) return;
        Media.Volume = e.NewValue;
    }

    private void DanmakuToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_danmaku.Count == 0) return;
        _danmakuEnabled = !_danmakuEnabled;
        DanmakuLayer.DanmakuEnabled = _danmakuEnabled;
        DanmakuToggleText.Text = _danmakuEnabled ? "弹幕 开" : "弹幕 关";
        DanmakuToggleButton.Opacity = _danmakuEnabled ? 1 : 0.55;
    }

    private void OpenExternal_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_previewPath) && File.Exists(_previewPath))
        {
            try
            {
                Process.Start(new ProcessStartInfo(_previewPath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开外部播放器：" + ex.Message, "视频预览",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        else
        {
            MessageBox.Show(this, "预览文件还没准备好。", "视频预览",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.ButtonBase &&
            Keyboard.FocusedElement is not System.Windows.Controls.Slider &&
            Keyboard.FocusedElement is not System.Windows.Controls.TextBox)
        {
            TogglePlay();
            e.Handled = true;
        }
        else if (e.Key == Key.Left && _mediaOpened)
        {
            SeekTo(Media.Position.TotalSeconds - 5);
            e.Handled = true;
        }
        else if (e.Key == Key.Right && _mediaOpened)
        {
            SeekTo(Media.Position.TotalSeconds + 5);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _loadCts?.Cancel();
        _timer.Stop();
        try
        {
            Media.Stop();
            Media.Close();
        }
        catch
        {
        }
        Media.Source = null;
        DanmakuLayer.SetItems(null);
        DeleteOldPreview();
    }

    private void DeleteOldPreview()
    {
        PreviewService.TryDeletePreview(_previewPath);
        _previewPath = null;
    }

    private static string FormatTime(TimeSpan time)
    {
        if (time.TotalHours >= 1)
        {
            return $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}";
        }
        return $"{time.Minutes:00}:{time.Seconds:00}";
    }
}
