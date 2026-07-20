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
            "agent_plan" => FakeAgentPlan(userInput),
            "agent_memory" => """
              {
                "summary": "用户正在使用 Shopick 生成跨境电商视觉素材，继续沿用最近一次确认的市场、语言和平台设置。"
              }
              """,
            _ => FakePromptSet(userInput)
        };
        return JsonSerializer.Deserialize<T>(json, JsonOptions)
               ?? throw new GenerationException("无法生成本地测试结构化响应。");
    }

    private static string FakeAgentPlan(string userInput)
    {
        if (userInput.Contains("写一段 Python", StringComparison.Ordinal) ||
            userInput.Contains("今天天气", StringComparison.Ordinal))
        {
            return """
                {
                  "goal": "拒绝范围外请求",
                  "steps": [
                    {
                      "order": 1,
                      "tool": "respond",
                      "instruction": "我只处理跨境电商视觉设计相关需求。你可以告诉我商品、目标市场、发布平台，以及需要生成的图片或视频。",
                      "expected_output": "范围说明"
                    }
                  ]
                }
                """;
        }

        if (userInput.Contains("创作模式：video", StringComparison.Ordinal) ||
            userInput.Contains("已选 Skill：video-", StringComparison.Ordinal))
        {
            return """
                {
                  "goal": "生成跨境电商商品视频",
                  "steps": [
                    {
                      "order": 1,
                      "tool": "video",
                      "instruction": "按目标市场、语言、平台和用户要求生成一条商品短视频。",
                      "expected_output": "1 条 MP4 视频"
                    }
                  ]
                }
                """;
        }

        if (userInput.Contains("创作模式：image", StringComparison.Ordinal))
        {
            return """
                {
                  "goal": "生成单张跨境电商图片",
                  "steps": [
                    {
                      "order": 1,
                      "tool": "image",
                      "instruction": "按目标市场、语言、平台和用户要求生成一张电商图片。",
                      "expected_output": "1 张 PNG 图片"
                    }
                  ]
                }
                """;
        }

        if (userInput.Contains("已选 Skill：无", StringComparison.Ordinal))
        {
            return """
                {
                  "goal": "回答跨境电商视觉问题",
                  "steps": [
                    {
                      "order": 1,
                      "tool": "respond",
                      "instruction": "可以。请告诉我商品类型、目标市场和发布平台，我会直接给你构图、场景与本地化建议。",
                      "expected_output": "一段跨境电商视觉建议"
                    }
                  ]
                }
                """;
        }

        return """
            {
              "goal": "按所选能力完成本次电商素材创作",
              "steps": [
                {
                  "order": 1,
                  "tool": "skill",
                  "instruction": "读取所选 Skill 并生成受约束的视觉提示词。",
                  "expected_output": "4 条生图提示词"
                },
                {
                  "order": 2,
                  "tool": "image",
                  "instruction": "根据 Skill 提示词生成 4 张图片。",
                  "expected_output": "4 张 PNG 图片"
                }
              ]
            }
            """;
    }

    private static string FakePromptSet(string userInput)
    {
        const string marker = "【layoutAmount】：";
        var start = userInput.IndexOf(marker, StringComparison.Ordinal);
        var count = start < 0
            ? 4
            : int.TryParse(
                userInput[(start + marker.Length)..].Split('\n', 2)[0].Trim(),
                out var parsed)
                ? Math.Clamp(parsed, 1, 6)
                : 4;
        var prompts = new[]
        {
            new { prompt = "Centered ecommerce hero composition with a premium textured blue background and faithful product details.", selling_point = "封面展示" },
            new { prompt = "Feature-led card composition explaining one visible customer benefit with concise English image text.", selling_point = "核心卖点" },
            new { prompt = "Macro craftsmanship composition highlighting visible material and construction details.", selling_point = "工艺细节" },
            new { prompt = "Lifestyle composition showing a credible United States usage scenario while preserving the product.", selling_point = "使用场景" },
            new { prompt = "Comparison-ready composition showing scale and included components without unsupported claims.", selling_point = "规格展示" },
            new { prompt = "Alternative campaign composition with a distinct camera angle and faithful product details.", selling_point = "场景延展" }
        };
        return JsonSerializer.Serialize(new { prompts = prompts.Take(count) });
    }
}
