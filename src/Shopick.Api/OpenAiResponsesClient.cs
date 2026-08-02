using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Shopick.Api;

public sealed class OpenAiResponsesClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<T> CreateStructuredAsync<T>(
        string instructions,
        string userInput,
        IReadOnlyList<InputImage> images,
        string schemaName,
        object schema,
        CancellationToken cancellationToken)
    {
        if (OpenAiImageClient.IsFakeMode)
        {
            return FakeStructuredResult<T>(schemaName, userInput);
        }

        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new GenerationException("服务端未配置 OPENAI_API_KEY。");
        }

        var content = new List<object> { new { type = "input_text", text = userInput } };
        content.AddRange(images.Select(image => (object)new
        {
            type = "input_image",
            image_url = $"data:{image.MediaType};base64,{Convert.ToBase64String(image.Bytes)}"
        }));

        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/responses")
        {
            Content = JsonContent.Create(new
            {
                model = GetModel(),
                instructions,
                input = new[] { new { role = "user", content } },
                text = new
                {
                    format = new
                    {
                        type = "json_schema",
                        name = schemaName,
                        strict = true,
                        schema
                    }
                }
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new GenerationException($"OpenAI Skill 结构化生成失败 ({(int)response.StatusCode}): {OpenAiError.Read(body)}");
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var outputText = ReadOutputText(document.RootElement);
            return JsonSerializer.Deserialize<T>(outputText, JsonOptions)
                   ?? throw new GenerationException("OpenAI 返回了空的结构化结果。");
        }
        catch (GenerationException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new GenerationException("无法解析 OpenAI 结构化响应。", exception);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new GenerationException("无法连接 OpenAI 分析服务。", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GenerationException("OpenAI 商品分析超时。", exception);
        }
    }

    private static string ReadOutputText(JsonElement root)
    {
        foreach (var output in root.GetProperty("output").EnumerateArray())
        {
            if (!output.TryGetProperty("content", out var content))
            {
                continue;
            }

            foreach (var item in content.EnumerateArray())
            {
                var type = item.GetProperty("type").GetString();
                if (type == "refusal")
                {
                    throw new GenerationException(item.TryGetProperty("refusal", out var refusal)
                        ? $"OpenAI 拒绝了该请求：{refusal.GetString()}"
                        : "OpenAI 拒绝了该请求。");
                }

                if (type == "output_text" && item.TryGetProperty("text", out var text))
                {
                    return text.GetString() ?? throw new GenerationException("OpenAI 返回了空文本。");
                }
            }
        }

        throw new GenerationException("OpenAI 响应中没有结构化文本。");
    }

    private static string GetModel() =>
        Environment.GetEnvironmentVariable("OPENAI_TEXT_MODEL")?.Trim() is { Length: > 0 } model
            ? model
            : "gpt-5.6";

    private static T FakeStructuredResult<T>(string schemaName, string userInput)
    {
        var json = schemaName switch
        {
            "product_analysis" => """
              {
                "product_name": "测试商品",
                "target_audience": "美国电商消费者的日常使用场景",
                "selling_points_description": "根据商品图展示外观、功能与使用利益",
                "craftsmanship_details": "保留输入图中可见的颜色、材质和结构细节",
                "usage_method": "按商品图中可见结构进行操作",
                "category_path": "Home & Kitchen > Test Products"
              }
              """,
            "agent_route" => FakeAgentRoute(userInput),
            "agent_memory" => """
              {
                "summary": "用户正在使用 Shopick 生成跨境电商视觉素材，继续沿用最近一次确认的市场、语言和平台设置。"
              }
              """,
            "listing_copy" => """
              {
                "title": "Insulated Travel Mug with Lid, Stainless Steel, 20 oz",
                "bulletPoints": [
                  "**Keeps Drinks Ready** Double-wall insulation helps maintain temperature during commutes. The 20 oz body fits everyday routines.",
                  "**Built for Daily Use** Stainless steel construction offers a durable feel. A fitted lid helps reduce everyday splashes.",
                  "**Made for Busy Days** The streamlined shape suits work, travel, and home use. Its portable profile fits common routines.",
                  "**Simple to Handle** A wide opening supports easy filling and cleaning. The lid attaches without complicated steps.",
                  "**Useful 20 oz Size** The practical capacity balances portability and refreshment. Includes one travel mug and fitted lid."
                ],
                "keywords": {
                  "core": ["travel mug", "insulated mug"],
                  "highWeight": ["stainless steel mug", "coffee travel cup", "mug with lid"],
                  "title": ["20 oz tumbler", "double wall cup", "portable coffee mug"],
                  "bullet": ["commuter mug", "hot drink cup", "cold drink tumbler", "reusable coffee cup", "work desk mug", "wide mouth mug"],
                  "description": ["everyday travel drinkware", "home and office mug", "durable beverage cup"],
                  "backend": ["lidded coffee tumbler", "vacuum style cup", "on the go mug"]
                }
              }
              """,
            _ => FakePromptSet(userInput)
        };
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
               ?? throw new GenerationException("无法生成本地测试结构化响应。");
    }

    private static string FakeAgentRoute(string userInput)
    {
        var assetUnderstanding = userInput.Contains("商品参考图数量：0", StringComparison.Ordinal)
            ? "未提供素材；只能依据用户文字创作，真实商品细节无法验证。"
            : "已提供商品参考图；应保留图片中可见的颜色、材质、结构、比例与标识。";
        string WithAsset(string json) =>
            json.Replace("__ASSET_UNDERSTANDING__", assetUnderstanding, StringComparison.Ordinal);

        if (userInput.Contains("写一段 Python", StringComparison.Ordinal) ||
            userInput.Contains("今天天气", StringComparison.Ordinal))
        {
            return WithAsset("""
                {
                  "intent": "用户请求编程或生活信息，超出电商视觉设计范围。",
                  "asset_understanding": "__ASSET_UNDERSTANDING__",
                  "selected_skill": "",
                  "action": "respond",
                  "instruction": "我只处理电商视觉设计相关需求。你可以告诉我商品、目标市场、发布平台，以及需要生成的图片或视频。"
                }
                """);
        }

        if (userInput.Contains("创作模式：video", StringComparison.Ordinal) ||
            userInput.Contains("已选 Skill：video-", StringComparison.Ordinal))
        {
            return WithAsset("""
                {
                  "intent": "用户需要生成一条电商商品短视频。",
                  "asset_understanding": "__ASSET_UNDERSTANDING__",
                  "selected_skill": "",
                  "action": "video",
                  "instruction": "按目标市场、语言、平台和用户要求生成一条商品短视频。"
                }
                """);
        }

        if (userInput.Contains("创作模式：image", StringComparison.Ordinal))
        {
            return WithAsset("""
                {
                  "intent": "用户需要直接生成电商图片，不调用结构化 Skill。",
                  "asset_understanding": "__ASSET_UNDERSTANDING__",
                  "selected_skill": "",
                  "action": "image",
                  "instruction": "按目标市场、语言、平台和用户要求直接生成电商图片。"
                }
                """);
        }

        var selectedSkill = FakeSelectedSkill(userInput);
        if (selectedSkill.Length == 0)
        {
            return WithAsset("""
                {
                  "intent": "用户需要电商视觉设计建议，不需要生成媒体。",
                  "asset_understanding": "__ASSET_UNDERSTANDING__",
                  "selected_skill": "",
                  "action": "respond",
                  "instruction": "可以。请告诉我商品类型、目标市场和发布平台，我会直接给你构图、场景与本地化建议。"
                }
                """);
        }

        return WithAsset($$"""
            {
              "intent": "用户需要调用 {{selectedSkill}} Skill 生成电商图片。",
              "asset_understanding": "__ASSET_UNDERSTANDING__",
              "selected_skill": "{{selectedSkill}}",
              "action": "skill",
              "instruction": "把用户需求和输入素材直接交给 {{selectedSkill}} Skill。"
            }
            """);
    }

    private static string FakeSelectedSkill(string userInput)
    {
        const string requestMarker = "当前请求：";
        var requestStart = userInput.IndexOf(requestMarker, StringComparison.Ordinal);
        var request = requestStart < 0
            ? string.Empty
            : userInput[(requestStart + requestMarker.Length)..].Split('\n', 2)[0].Trim();
        var inferred = request switch
        {
            var value when ContainsAny(value, "Listing 生成", "Listing 文案", "亚马逊标题和五点", "标题五点关键词") => "listing",
            var value when ContainsAny(value, "卖点图", "商品信息图", "selling point") => "selling-points",
            var value when value.Contains("A+", StringComparison.OrdinalIgnoreCase) => "aplus",
            var value when ContainsAny(value, "亚马逊场景图", "商品场景图", "生活方式图", "场景类商品图") => "amazon-scene",
            var value when ContainsAny(value, "种草", "好物分享", "好物安利") => "china-seeding",
            var value when ContainsAny(value, "淘宝主图", "天猫主图", "京东主图", "拼多多主图", "抖音电商主图", "小红书电商主图", "直通车主图", "促销主图", "商品主图") => "china-main-image",
            var value when value.Contains("套图", StringComparison.Ordinal) => "suite",
            var value when ContainsAny(value, "白底图", "纯白背景", "去背景", "抠图换白底", "亚马逊白底", "平台白底") => "white-background",
            _ => string.Empty
        };
        if (inferred.Length > 0)
        {
            return inferred;
        }

        const string skillMarker = "已选 Skill：";
        var skillStart = userInput.IndexOf(skillMarker, StringComparison.Ordinal);
        var selected = skillStart < 0
            ? string.Empty
            : userInput[(skillStart + skillMarker.Length)..].Split('\n', 2)[0].Trim();
        return selected is "suite" or "selling-points" or "aplus" or "listing" or "amazon-scene" or
            "china-main-image" or "china-seeding" or "white-background"
            ? selected
            : string.Empty;
    }

    private static bool ContainsAny(string value, params string[] terms) =>
        terms.Any(term => value.Contains(term, StringComparison.OrdinalIgnoreCase));

    private static string FakePromptSet(string userInput)
    {
        const string marker = "【promptCount】：";
        var start = userInput.IndexOf(marker, StringComparison.Ordinal);
        var count = start < 0
            ? 4
            : int.TryParse(
                userInput[(start + marker.Length)..].Split('\n', 2)[0].Trim(),
                out var parsed)
                ? Math.Clamp(parsed, 1, 8)
                : 4;
        var prompts = new[]
        {
            new { prompt = "Create a faithful ecommerce composition following every rule in the selected Skill; variation 1.", selling_point = "结果一" },
            new { prompt = "Create a faithful ecommerce composition following every rule in the selected Skill; variation 2.", selling_point = "结果二" },
            new { prompt = "Create a faithful ecommerce composition following every rule in the selected Skill; variation 3.", selling_point = "结果三" },
            new { prompt = "Create a faithful ecommerce composition following every rule in the selected Skill; variation 4.", selling_point = "结果四" },
            new { prompt = "Create a faithful ecommerce composition following every rule in the selected Skill; variation 5.", selling_point = "结果五" },
            new { prompt = "Create a faithful ecommerce composition following every rule in the selected Skill; variation 6.", selling_point = "结果六" },
            new { prompt = "Create a faithful ecommerce composition following every rule in the selected Skill; variation 7.", selling_point = "结果七" },
            new { prompt = "Create a faithful ecommerce composition following every rule in the selected Skill; variation 8.", selling_point = "结果八" }
        };
        return JsonSerializer.Serialize(new { prompts = prompts.Take(count) });
    }
}
