using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using BiliToolsGUI.Transcribe.Common;
using BiliToolsGUI.Transcribe.ViewModels;

namespace BiliToolsGUI.Transcribe;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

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

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_vm.IsRunning) return;
        MessageBox.Show(this,
            "还有转写任务正在运行。请先点击“停止”，等待当前任务结束后再关闭窗口。",
            "BiliToolsGUI.Transcribe",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
        e.Cancel = true;
    }
}
