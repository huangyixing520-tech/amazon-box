using System.Text.Json;
using Microsoft.Win32;

namespace Shopick.Services;

public sealed class AppStateStore
{
    private readonly SemaphoreSlim _saveLock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public string AppDataRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Shopick");

    public string UploadRoot => Path.Combine(AppDataRoot, "Uploads");
    public string GenerationRoot => Path.Combine(AppDataRoot, "Generations");
    private string StatePath => Path.Combine(AppDataRoot, "state.json");

    public async Task<PersistedState> LoadAsync()
    {
        Directory.CreateDirectory(AppDataRoot);
        Directory.CreateDirectory(UploadRoot);
        Directory.CreateDirectory(GenerationRoot);

        if (!File.Exists(StatePath))
        {
            return new PersistedState();
        }

        try
        {
            await using var stream = File.OpenRead(StatePath);
            var state = await JsonSerializer.DeserializeAsync<PersistedState>(stream, JsonOptions)
                        ?? new PersistedState();
            foreach (var message in state.Sessions.SelectMany(session => session.Messages))
            {
                if (message.Text.Contains("Incorrect API key", StringComparison.OrdinalIgnoreCase))
                {
                    message.Text = "生成失败：API Key 无效，请前往设置重新配置。";
                }
            }
            return state;
        }
        catch (JsonException)
        {
            File.Move(StatePath, StatePath + ".broken", true);
            return new PersistedState();
        }
    }

    public async Task SaveAsync(PersistedState state)
    {
        await _saveLock.WaitAsync();
        try
        {
            Directory.CreateDirectory(AppDataRoot);
            var temporaryPath = StatePath + ".tmp";
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, state, JsonOptions);
            }

            File.Move(temporaryPath, StatePath, true);
        }
        finally
        {
            _saveLock.Release();
        }
    }

    public async Task<ImageAsset> ImportImageAsync(string sourcePath)
    {
        Directory.CreateDirectory(UploadRoot);
        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        var destination = Path.Combine(UploadRoot, $"{Guid.NewGuid():N}{extension}");

        await using var source = File.OpenRead(sourcePath);
        await using var target = File.Create(destination);
        await source.CopyToAsync(target);

        return new ImageAsset
        {
            Path = destination,
            Name = Path.GetFileName(sourcePath)
        };
    }

    public void ApplyLaunchAtStartup(bool enabled)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enabled && Environment.ProcessPath is { } executable)
        {
            key.SetValue("Shopick", $"\"{executable}\"");
        }
        else
        {
            key.DeleteValue("Shopick", false);
        }
    }
}
