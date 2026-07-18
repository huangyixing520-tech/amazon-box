using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Shopick.Api;

public sealed class AgentMemoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    // ponytail: process-local lock map; add eviction if one process handles millions of conversation IDs.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();
    private readonly string root = ResolveRoot();

    public async Task<T> ExecuteAsync<T>(
        string conversationId,
        Func<AgentMemory, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var gate = locks.GetOrAdd(conversationId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var memory = await LoadAsync(conversationId, cancellationToken);
            var result = await action(memory);
            await SaveAsync(conversationId, memory, cancellationToken);
            return result;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<AgentMemory> LoadAsync(string conversationId, CancellationToken cancellationToken)
    {
        var path = PathFor(conversationId);
        if (!File.Exists(path))
        {
            return new AgentMemory();
        }

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<AgentMemory>(stream, JsonOptions, cancellationToken)
                   ?? new AgentMemory();
        }
        catch (JsonException exception)
        {
            throw new GenerationException("会话记忆文件损坏，无法继续该对话。", exception);
        }
    }

    private async Task SaveAsync(
        string conversationId,
        AgentMemory memory,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(root);
        var path = PathFor(conversationId);
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer.SerializeAsync(stream, memory, JsonOptions, cancellationToken);
        }

        File.Move(temporaryPath, path, true);
    }

    private string PathFor(string conversationId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(conversationId));
        return Path.Combine(root, $"{Convert.ToHexString(hash).ToLowerInvariant()}.json");
    }

    private static string ResolveRoot()
    {
        var configured = Environment.GetEnvironmentVariable("SHOPICK_MEMORY_PATH");
        return string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Shopick.Api",
                "Memory")
            : Path.GetFullPath(configured);
    }
}

public sealed class AgentMemory
{
    public string Summary { get; set; } = string.Empty;
    public List<AgentMemoryTurn> RecentTurns { get; set; } = [];
}

public sealed record AgentMemoryTurn(
    DateTimeOffset CreatedAt,
    string UserRequest,
    string Result);
