namespace Shopick.Api;

public sealed class SkillLoader(IHostEnvironment environment)
{
    private const int MaximumBundleLength = 800_000;

    public bool IsReady =>
        TryResolvePath(out var path) && RequiredFiles(path).All(File.Exists);

    public bool TryResolvePath(out string path)
    {
        var configured = Environment.GetEnvironmentVariable("SHOPICK_SKILL_PATH");
        var candidates = string.IsNullOrWhiteSpace(configured)
            ? new[]
            {
                Path.Combine(environment.ContentRootPath, "skills", "ecommerce-image-set", "SKILL.md"),
                Path.GetFullPath(Path.Combine(
                    environment.ContentRootPath,
                    "..",
                    "..",
                    "skills",
                    "ecommerce-image-set",
                    "SKILL.md")),
                Path.Combine(AppContext.BaseDirectory, "skills", "ecommerce-image-set", "SKILL.md")
            }
            : new[]
            {
                Path.IsPathRooted(configured)
                    ? configured
                    : Path.GetFullPath(configured, environment.ContentRootPath)
            };

        path = candidates.FirstOrDefault(File.Exists) ?? string.Empty;
        return path.Length > 0;
    }

    public async Task<SkillBundle> LoadAsync(CancellationToken cancellationToken)
    {
        if (!TryResolvePath(out var path))
        {
            throw new SkillUnavailableException(
                "未找到跨境电商套图 SKILL.md。请设置 SHOPICK_SKILL_PATH，或把文件放到 skills/ecommerce-image-set/SKILL.md。");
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

        return new SkillBundle(contents[0], contents[1], contents[2], contents[3]);
    }

    private static string[] RequiredFiles(string skillPath)
    {
        var root = Path.GetDirectoryName(skillPath)!;
        return
        [
            skillPath,
            Path.Combine(root, "references", "product-analysis-prompt.md"),
            Path.Combine(root, "references", "layout-library.md"),
            Path.Combine(root, "references", "visual-director-prompt.md")
        ];
    }
}

public sealed record SkillBundle(
    string Instructions,
    string ProductAnalysisPrompt,
    string LayoutLibrary,
    string VisualDirectorPrompt);

public sealed class SkillUnavailableException(string message) : Exception(message);
