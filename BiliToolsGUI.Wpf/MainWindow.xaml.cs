using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using BiliToolsGUI.Wpf.Common;
using BiliToolsGUI.Wpf.Models;
using BiliToolsGUI.Wpf.ViewModels;

namespace BiliToolsGUI.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private PreviewWindow? _previewWindow;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        UpdateWindowStateVisual();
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

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        UpdateWindowStateVisual();
    }

    private void UpdateWindowStateVisual()
    {
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeIcon.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreIcon.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await _vm.InitializeAsync();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_vm.IsRunning)
        {
            MessageBoxResult result = MessageBox.Show(
                this,
                "还有任务正在处理，确定要退出吗？正在处理的任务会被中断。",
                "缓存视频管理器",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            _vm.CancelRun();
        }
        _vm.SaveConfig();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Oem2 && Keyboard.Modifiers == ModifierKeys.None &&
            Keyboard.FocusedElement is not System.Windows.Controls.TextBox)
        {
            SearchInput.Focus();
            Keyboard.Focus(SearchInput);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Keyboard.FocusedElement == SearchInput && !string.IsNullOrEmpty(_vm.SearchText))
        {
            _vm.SearchText = string.Empty;
            e.Handled = true;
        }
    }

    private void CopyBvid_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is VideoItem item && !string.IsNullOrEmpty(item.Bvid))
        {
            Clipboard.SetText(item.Bvid);
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is VideoItem item && Directory.Exists(item.FolderPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + item.FolderPath + "\"")
            {
                UseShellExecute = true
            });
        }
    }

    private void VideoRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 2) return;
        if (e.OriginalSource is DependencyObject source &&
            (IsInside<CheckBox>(source) || IsInside<System.Windows.Controls.Primitives.ScrollBar>(source)))
        {
            return;
        }
        if ((sender as FrameworkElement)?.DataContext is not VideoItem video) return;
        OpenPreview(video);
        e.Handled = true;
    }

    private void OpenPreview(VideoItem video)
    {
        if (_previewWindow is { IsLoaded: true } existing)
        {
            existing.LoadVideo(video);
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }

        // 预览窗口作为独立顶层窗口，不随主窗口最小化/关闭
        var window = new PreviewWindow(video)
        {
            ShowInTaskbar = true
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_previewWindow, window)) _previewWindow = null;
        };
        _previewWindow = window;
        window.Show();
    }

    private static bool IsInside<T>(DependencyObject source) where T : DependencyObject
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (current is T) return true;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }
}
