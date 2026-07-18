namespace Shopick.Api;

public sealed class GenerationStore
{
    private readonly string root = ResolveRoot();

    public async Task<string> SaveAsync(
        byte[] bytes,
        string extension,
        CancellationToken cancellationToken)
    {
        if (extension is not (".png" or ".mp4"))
        {
            throw new ArgumentOutOfRangeException(nameof(extension));
        }

        Directory.CreateDirectory(root);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(root, fileName), bytes, cancellationToken);
        return fileName;
    }

    public GeneratedAsset? Resolve(string fileName)
    {
        if (!string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
        {
            return null;
        }

        var path = Path.Combine(root, fileName);
        if (!File.Exists(path))
        {
            return null;
        }

        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png" => new GeneratedAsset(path, "image/png"),
            ".mp4" => new GeneratedAsset(path, "video/mp4"),
            _ => null
        };
    }

    private static string ResolveRoot()
    {
        var configured = Environment.GetEnvironmentVariable("SHOPICK_OUTPUT_PATH");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Shopick.Api",
            "Generated");
    }
}

public sealed record GeneratedAsset(string Path, string ContentType);
