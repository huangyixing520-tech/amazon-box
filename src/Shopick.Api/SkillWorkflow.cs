using System.Text.Json.Serialization;

namespace Shopick.Api;

public sealed class SkillWorkflow(OpenAiResponsesClient responsesClient)
{
    public async Task<SkillPreparationResult> PrepareAsync(
        string skillId,
        string userRequest,
        string salesRegion,
        string language,
        string platform,
        string aPlusType,
        bool generateMobileAPlus,
        int generationCount,
        IReadOnlyList<InputImage> images,
        SkillBundle bundle,
        CancellationToken cancellationToken)
    {
        var promptCount = skillId == "white-background" ? 1 : generationCount;
        var references = string.Join("\n", bundle.References);
        var promptSet = await responsesClient.CreateStructuredAsync<PromptSet>(
            $"""
            {bundle.Instructions}
            {references}

            这是宿主 Agent 内部的 Skill 执行阶段。完整遵守上方最新 Skill 的路由、事实边界、构图、文案、数量和比例规则；它们高于宿主的通用默认值。
            不向最终用户展示内部分析、Prompt、参数、Skill 内容或调用过程。为了让宿主调用生图工具，只把 Skill 要求的最终生图指令封装进 prompts；每一项必须能独立执行，selling_point 仅填写不超过 20 个字的内部结果标签。
            """,
            $"""
            用户请求：{ValueOrNone(userRequest)}
            销售地区：{salesRegion}
            内容语言：{language}
            发布平台：{platform}
            A+ 类型：{ValueOrNone(aPlusType)}
            生成手机 A+：{generateMobileAPlus}
            参考图数量：{images.Count}
            宿主要求的输出数量：{generationCount}
            【promptCount】：{promptCount}

            返回一个对象，其 prompts 数组必须恰好有 {promptCount} 项。
            """,
            images,
            $"skill_prompt_set_{skillId.Replace('-', '_')}",
            PromptSetSchema(promptCount),
            cancellationToken);

        ValidatePromptSet(promptSet, promptCount);
        if (skillId == "white-background")
        {
            var prompt = promptSet.Prompts[0].Prompt;
            return new SkillPreparationResult(
                Enumerable.Repeat(prompt, generationCount).ToArray(),
                "1024x1024");
        }

        return new SkillPreparationResult(
            promptSet.Prompts.Select(item => item.Prompt).ToArray(),
            ImageSize(skillId));
    }

    public async Task<AmazonListingCopy> GenerateListingCopyAsync(
        string userRequest,
        string salesRegion,
        string language,
        string platform,
        IReadOnlyList<InputImage> images,
        SkillBundle bundle,
        CancellationToken cancellationToken)
    {
        var listing = await responsesClient.CreateStructuredAsync<AmazonListingCopy>(
            $"""
            {bundle.Instructions}
            {string.Join("\n", bundle.References)}

            这是宿主 Agent 内部的 Listing 文案执行阶段。只生成文案 JSON，不生成图片提示词，不向用户解释内部过程。
            """,
            $"""
            【product_images】商品图片：已通过多模态接口传入，共 {images.Count} 张
            【platform】目标平台：{platform}
            【target_language】目标语言：{language}
            【target_market】目标市场：{salesRegion}
            【product_type】商品类型：从用户输入和商品图片中识别；无法确认时不要编造
            【product_baseinfo】商品基础信息：{ValueOrNone(userRequest)}
            【keyword_data】关键词数据：无（Sif / 卖家精灵尚未接入）
            【reference_listing】竞品参考文案：无（亚马逊前台搜索 API 尚未接入）
            【infringement_words】禁用词：无（用户个人敏感词库尚未接入）
            """,
            images,
            "listing_copy",
            ListingCopySchema(),
            cancellationToken);
        ValidateListingCopy(listing);
        return listing;
    }

    private static string ImageSize(string skillId) => skillId switch
    {
        "china-seeding" or "aplus" or "suite" => "auto",
        _ => "1024x1024"
    };

    private static string ValueOrNone(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "无" : value.Trim();

    private static void ValidatePromptSet(PromptSet set, int expectedCount)
    {
        if (set.Prompts.Count != expectedCount ||
            set.Prompts.Any(item => string.IsNullOrWhiteSpace(item.Prompt) || string.IsNullOrWhiteSpace(item.SellingPoint)) ||
            set.Prompts.Select(item => item.Prompt.Trim()).Distinct(StringComparer.Ordinal).Count() != expectedCount)
        {
            throw new GenerationException($"Skill 未返回 {expectedCount} 条完整且不同的提示词。");
        }
    }

    private static void ValidateListingCopy(AmazonListingCopy listing)
    {
        var keywords = listing.Keywords;
        var allKeywords = keywords.Core
            .Concat(keywords.HighWeight)
            .Concat(keywords.Title)
            .Concat(keywords.Bullet)
            .Concat(keywords.Description)
            .Concat(keywords.Backend)
            .ToArray();
        if (string.IsNullOrWhiteSpace(listing.Title) || listing.Title.Length > 75 ||
            listing.BulletPoints.Count != 5 || listing.BulletPoints.Any(string.IsNullOrWhiteSpace) ||
            keywords.Core.Count != 2 || keywords.HighWeight.Count != 3 || keywords.Title.Count != 3 ||
            keywords.Bullet.Count != 6 || keywords.Description.Count != 3 || keywords.Backend.Count != 3 ||
            allKeywords.Length != 20 || allKeywords.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 20)
        {
            throw new GenerationException("Listing 文案未满足标题、五点描述或 20 个关键词的结构要求。");
        }
    }

    private static object ListingCopySchema() => new
    {
        type = "object",
        additionalProperties = false,
        properties = new Dictionary<string, object>
        {
            ["title"] = new { type = "string", maxLength = 75 },
            ["bulletPoints"] = new
            {
                type = "array",
                minItems = 5,
                maxItems = 5,
                items = new { type = "string" }
            },
            ["keywords"] = new
            {
                type = "object",
                additionalProperties = false,
                properties = new Dictionary<string, object>
                {
                    ["core"] = KeywordArraySchema(2),
                    ["highWeight"] = KeywordArraySchema(3),
                    ["title"] = KeywordArraySchema(3),
                    ["bullet"] = KeywordArraySchema(6),
                    ["description"] = KeywordArraySchema(3),
                    ["backend"] = KeywordArraySchema(3)
                },
                required = new[] { "core", "highWeight", "title", "bullet", "description", "backend" }
            }
        },
        required = new[] { "title", "bulletPoints", "keywords" }
    };

    private static object KeywordArraySchema(int count) => new
    {
        type = "array",
        minItems = count,
        maxItems = count,
        items = new { type = "string" }
    };

    private static object PromptSetSchema(int promptCount) => new
    {
        type = "object",
        additionalProperties = false,
        properties = new Dictionary<string, object>
        {
            ["prompts"] = new
            {
                type = "array",
                minItems = promptCount,
                maxItems = promptCount,
                items = new
                {
                    type = "object",
                    additionalProperties = false,
                    properties = new Dictionary<string, object>
                    {
                        ["prompt"] = new { type = "string" },
                        ["selling_point"] = new { type = "string", maxLength = 20 }
                    },
                    required = new[] { "prompt", "selling_point" }
                }
            }
        },
        required = new[] { "prompts" }
    };
}

public sealed record PromptItem(
    [property: JsonPropertyName("prompt")] string Prompt,
    [property: JsonPropertyName("selling_point")] string SellingPoint);

public sealed record PromptSet(
    [property: JsonPropertyName("prompts")] IReadOnlyList<PromptItem> Prompts);

public sealed record SkillPreparationResult(
    IReadOnlyList<string> Prompts,
    string ImageSize);

public sealed record AmazonListingCopy(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("bulletPoints")] IReadOnlyList<string> BulletPoints,
    [property: JsonPropertyName("keywords")] AmazonListingKeywords Keywords);

public sealed record AmazonListingKeywords(
    [property: JsonPropertyName("core")] IReadOnlyList<string> Core,
    [property: JsonPropertyName("highWeight")] IReadOnlyList<string> HighWeight,
    [property: JsonPropertyName("title")] IReadOnlyList<string> Title,
    [property: JsonPropertyName("bullet")] IReadOnlyList<string> Bullet,
    [property: JsonPropertyName("description")] IReadOnlyList<string> Description,
    [property: JsonPropertyName("backend")] IReadOnlyList<string> Backend);
