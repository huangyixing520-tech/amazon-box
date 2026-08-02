using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Shopick;

public partial class App : Application
{
    private static Process? _localApiProcess;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
            desktop.Exit += (_, _) => StopLocalApi();
        }

        EnsureLocalApiStarted();
        base.OnFrameworkInitializationCompleted();
    }

    public static bool EnsureLocalApiStarted()
    {
        if (_localApiProcess is { HasExited: false })
        {
            return true;
        }

        var executable = Path.Combine(
            AppContext.BaseDirectory,
            OperatingSystem.IsWindows() ? "Shopick.Api.exe" : "Shopick.Api");
        var apiKey = PlatformServices.GetStoredApiKey();
        if (!File.Exists(executable) || string.IsNullOrWhiteSpace(apiKey))
        {
            return false;
        }

        var startInfo = new ProcessStartInfo(executable)
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.Environment["OPENAI_API_KEY"] = apiKey;
        startInfo.Environment["ASPNETCORE_URLS"] = AppSettings.LocalApiBaseUrl;
        _localApiProcess = Process.Start(startInfo);
        return _localApiProcess is not null;
    }

    private static void StopLocalApi()
    {
        if (_localApiProcess is { HasExited: false })
        {
            _localApiProcess.Kill(true);
        }
        _localApiProcess?.Dispose();
    }
}
