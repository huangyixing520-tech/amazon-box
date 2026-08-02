using System.Diagnostics;

namespace Shopick;

public static class PlatformServices
{
    private const string KeychainService = "ai.shopick.desktop";
    private const string KeychainAccount = "openai-api-key";

    public static string? GetStoredApiKey()
    {
        if (OperatingSystem.IsWindows())
        {
            return Environment.GetEnvironmentVariable("OPENAI_API_KEY", EnvironmentVariableTarget.User);
        }

        if (!OperatingSystem.IsMacOS())
        {
            return Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo("/usr/bin/security")
            {
                ArgumentList =
                {
                    "find-generic-password", "-s", KeychainService,
                    "-a", KeychainAccount, "-w"
                },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            var value = process?.StandardOutput.ReadToEnd().Trim();
            process?.WaitForExit();
            return process?.ExitCode == 0 ? value : null;
        }
        catch
        {
            return null;
        }
    }

    public static void StoreApiKey(string apiKey)
    {
        if (OperatingSystem.IsWindows())
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", apiKey, EnvironmentVariableTarget.User);
        }
        else if (OperatingSystem.IsMacOS())
        {
            using var process = Process.Start(new ProcessStartInfo("/usr/bin/security")
            {
                ArgumentList =
                {
                    "add-generic-password", "-U", "-s", KeychainService,
                    "-a", KeychainAccount, "-w", apiKey
                },
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            process?.WaitForExit();
            if (process is null || process.ExitCode != 0)
            {
                throw new InvalidOperationException("无法写入 macOS 钥匙串。");
            }
        }
        else
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", apiKey);
        }

        Environment.SetEnvironmentVariable("OPENAI_API_KEY", apiKey, EnvironmentVariableTarget.Process);
    }
}
