using System.Diagnostics;
using System.Windows;

namespace Shopick;

public partial class App : Application
{
    private Process? _localApiProcess;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        EnsureLocalApiStarted();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_localApiProcess is { HasExited: false })
        {
            _localApiProcess.Kill(true);
        }

        _localApiProcess?.Dispose();
        base.OnExit(e);
    }

    public static bool EnsureLocalApiStarted()
    {
        if (Current is not App app || !OperatingSystem.IsWindows())
        {
            return false;
        }

        if (app._localApiProcess is { HasExited: false })
        {
            return true;
        }

        var executable = Path.Combine(AppContext.BaseDirectory, "Shopick.Api.exe");
        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY", EnvironmentVariableTarget.User);
        if (!File.Exists(executable) || string.IsNullOrWhiteSpace(apiKey))
        {
            return false;
        }

        var startInfo = new ProcessStartInfo(executable)
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        startInfo.Environment["OPENAI_API_KEY"] = apiKey;
        startInfo.Environment["ASPNETCORE_URLS"] = AppSettings.LocalApiBaseUrl;
        app._localApiProcess = Process.Start(startInfo);
        return app._localApiProcess is not null;
    }
}
