using System.IO;
using System.Windows;
using BiliToolsGUI.Wpf.Services;
using BiliToolsGUI.Wpf.Themes;

namespace BiliToolsGUI.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        VideoTask.FfmpegPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        ThemeManager.Apply(ConfigStore.Load().DarkTheme);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
