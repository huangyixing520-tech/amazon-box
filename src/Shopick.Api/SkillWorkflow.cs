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
        var references = string.Join(
            "\n",
            new[] { bundle.ProductAnalysisPrompt, bundle.LayoutLibrary, bundle.VisualDirectorPrompt }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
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
