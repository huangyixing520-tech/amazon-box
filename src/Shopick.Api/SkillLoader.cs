namespace Shopick.Api;

public sealed class SkillLoader(IHostEnvironment environment)
{
    private const int MaximumBundleLength = 800_000;
    private static readonly IReadOnlyDictionary<string, string> SkillFolders =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["suite"] = "amazon-image-set",
            ["selling-points"] = "amazon-image-set",
            ["aplus"] = "amazon-image-set",
            ["listing"] = "amazon-listing",
            ["amazon-scene"] = "amazon-scene-image",
            ["china-main-image"] = "china-ecommerce-main-image",
            ["china-seeding"] = "china-seeding-image",
            ["white-background"] = "white-background-image"
        };

    public bool IsReady => SkillFolders.Values
        .Distinct(StringComparer.Ordinal)
        .All(folder => TryResolvePath(folder, out var path) && RequiredFiles(path).All(File.Exists));

    public IReadOnlyList<string> InstalledSkillIds => SkillFolders.Keys.ToArray();

    public async Task<SkillBundle> LoadAsync(string skillId, CancellationToken cancellationToken)
    {
        if (!SkillFolders.TryGetValue(skillId, out var folder))
        {
            throw new SkillUnavailableException($"Skill {skillId} 未安装。");
        }

        if (!TryResolvePath(folder, out var path))
        {
            throw new SkillUnavailableException($"未找到 {skillId} 的 SKILL.md（skills/{folder}/SKILL.md）。");
        }

        var root = Path.GetDirectoryName(path)!;
        var files = RequiredFiles(path);
        var missing = files.FirstOrDefault(file => !File.Exists(file));
        if (missing is not null)
        {
            throw new SkillUnavailableException($"Skill 缺少必需文件：{Path.GetRelativePath(root, missing)}。");
        }

        var contents = await Task.WhenAll(files.Select(file => File.ReadAllTextAsync(file, cancellationToken)));
        if (contents.Any(string.IsNullOrWhiteSpace) || contents.Sum(content => content.Length) > MaximumBundleLength)
        {
            throw new SkillUnavailableException("Skill 文件为空或总长度超过 800000 个字符。");
        }

        return new SkillBundle(contents[0], contents.Skip(1).ToArray());
    }

    private bool TryResolvePath(string folder, out string path)
    {
        var configured = Environment.GetEnvironmentVariable("SHOPICK_SKILL_PATH");
        var candidates = !string.IsNullOrWhiteSpace(configured) && folder == "amazon-image-set"
            ? new[]
            {
                Path.IsPathRooted(configured)
                    ? configured
                    : Path.GetFullPath(configured, environment.ContentRootPath)
            }
            : new[]
            {
                Path.Combine(environment.ContentRootPath, "skills", folder, "SKILL.md"),
                Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", "skills", folder, "SKILL.md")),
                Path.Combine(AppContext.BaseDirectory, "skills", folder, "SKILL.md")
            };
        if (string.IsNullOrWhiteSpace(configured) && folder == "amazon-image-set")
        {
            candidates =
            [
                .. candidates,
                Path.Combine(environment.ContentRootPath, "skills", "ecommerce-image-set", "SKILL.md"),
                Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", "skills", "ecommerce-image-set", "SKILL.md")),
                Path.Combine(AppContext.BaseDirectory, "skills", "ecommerce-image-set", "SKILL.md")
            ];
        }

        path = candidates.FirstOrDefault(File.Exists) ?? string.Empty;
        return path.Length > 0;
    }

    private static string[] RequiredFiles(string skillPath)
    {
        var root = Path.GetDirectoryName(skillPath)!;
        var referencesPath = Path.Combine(root, "references");
        var references = Directory.Exists(referencesPath)
            ? Directory.GetFiles(referencesPath, "*.md")
                .OrderBy(file => Path.GetFileName(file) switch
                {
                    "product-analysis-prompt.md" => 0,
                    "layout-library.md" => 1,
                    "visual-director-prompt.md" => 2,
                    _ => 3
                })
                .ThenBy(file => file, StringComparer.Ordinal)
                .ToArray()
            : [];
        return [skillPath, .. references];
    }
}

public sealed record SkillBundle(
    string Instructions,
    IReadOnlyList<string> References);

public sealed class SkillUnavailableException(string message) : Exception(message);
