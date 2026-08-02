using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Shopick.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<FormOptions>(options =>
    options.MultipartBodyLengthLimit = 80 * 1024 * 1024);
builder.Services.AddSingleton<SkillLoader>();
builder.Services.AddSingleton<GenerationStore>();
builder.Services.AddSingleton<AgentMemoryStore>();
builder.Services.AddTransient<SkillWorkflow>();
builder.Services.AddTransient<SingleAgent>();
builder.Services.AddHttpClient<OpenAiImageClient>(client =>
{
    client.BaseAddress = new Uri("https://api.openai.com/");
    client.Timeout = TimeSpan.FromMinutes(10);
});
builder.Services.AddHttpClient<OpenAiResponsesClient>(client =>
{
    client.BaseAddress = new Uri("https://api.openai.com/");
    client.Timeout = TimeSpan.FromMinutes(10);
});
builder.Services.AddHttpClient<OpenAiVideoClient>(client =>
{
    client.BaseAddress = new Uri("https://api.openai.com/");
    client.Timeout = TimeSpan.FromMinutes(10);
});

var app = builder.Build();

app.Use(async (context, next) =>
{
    var expectedToken = Environment.GetEnvironmentVariable("SHOPICK_API_TOKEN");
    if ((context.Request.Path.StartsWithSegments("/v1") ||
         context.Request.Path.StartsWithSegments("/generated")) &&
        !string.IsNullOrWhiteSpace(expectedToken) &&
        !TokenMatches(context.Request.Headers.Authorization, expectedToken))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "访问令牌无效。" });
        return;
    }

    await next();
});

app.MapGet("/health", (SkillLoader loader) => Results.Ok(new
{
    status = "ok",
    skillReady = loader.IsReady,
    installedSkills = loader.InstalledSkillIds,
    fakeGeneration = OpenAiImageClient.IsFakeMode,
    agentArchitecture = "route-execute"
}));

app.MapGet("/generated/{fileName}", (string fileName, GenerationStore store) =>
{
    var asset = store.Resolve(fileName);
    return asset is null ? Results.NotFound() : Results.File(asset.Path, asset.ContentType);
});

app.MapPost("/v1/agent", HandleGeneration);
app.MapPost("/v1/generate", HandleGeneration);

app.Run();

static async Task<IResult> HandleGeneration(
    HttpRequest request,
    SingleAgent agent,
    GenerationStore store,
    CancellationToken cancellationToken)
{
    try
    {
        if (!request.HasFormContentType)
        {
            return Results.BadRequest(new { error = "请求必须使用 multipart/form-data。" });
        }

        var form = await request.ReadFormAsync(cancellationToken);
        var skillId = form["skillId"].ToString().Trim();
        var conversationId = FormValue(form["conversationId"].ToString(), Guid.NewGuid().ToString("N"));
        var creationMode = FormValue(
            form["creationMode"].ToString(),
            skillId.StartsWith("video-", StringComparison.Ordinal) ? "video" : "agent");
        var prompt = FormValue(
            form["prompt"].ToString(),
            string.IsNullOrWhiteSpace(skillId)
                ? "请根据本次对话提供电商视觉建议。"
                : $"请使用 {skillId} 完成本次创作。");
        var salesRegion = FormValue(form["salesRegion"].ToString(), "United States");
        var language = FormValue(form["language"].ToString(), "English");
        var platform = FormValue(form["platform"].ToString(), "Amazon");
        var supportsAPlus = skillId is "suite" or "aplus" or "listing";
        var aPlusType = supportsAPlus
            ? FormValue(form["aPlusType"].ToString(), "高级 A+（1460 × 600）")
            : string.Empty;
        aPlusType = aPlusType switch
        {
            "高级 A+（1464 × 600）" => "高级 A+（1460 × 600）",
            "普通 A+（960 × 600）" => "普通 A+（970 × 600）",
            _ => aPlusType
        };
        var mobileValue = form["generateMobileAPlus"].ToString();
        var hasMobileValue = bool.TryParse(mobileValue, out var generateMobileAPlus);
        var generationCountValue = form["generationCount"].ToString();
        var generationCount = 4;
        var skillIds = new HashSet<string>
        {
            "suite",
            "listing",
            "selling-points",
            "aplus",
            "amazon-scene",
            "china-main-image",
            "china-seeding",
            "white-background",
            "video-replica",
            "video-talking"
        };
        var creationModes = new HashSet<string> { "agent", "image", "video" };
        var aPlusTypes = new HashSet<string>
        {
            "高级 A+（1460 × 600）",
            "普通 A+（970 × 600）"
        };
        var allowedImageTypes = new HashSet<string>
        {
            "image/png",
            "image/jpeg",
            "image/webp"
        };

        if (!string.IsNullOrWhiteSpace(skillId) && !skillIds.Contains(skillId))
        {
            return Results.BadRequest(new { error = "skillId 不受支持。" });
        }

        if (!creationModes.Contains(creationMode))
        {
            return Results.BadRequest(new { error = "creationMode 不受支持。" });
        }

        if (prompt.Length > 4000)
        {
            return Results.BadRequest(new { error = "prompt 不能超过 4000 个字符。" });
        }

        if (conversationId.Length > 128 || creationMode.Length > 32)
        {
            return Results.BadRequest(new { error = "conversationId 或 creationMode 过长。" });
        }

        if (salesRegion.Length > 120 || language.Length > 80 || platform.Length > 80)
        {
            return Results.BadRequest(new { error = "销售地区、语言或发布平台过长。" });
        }

        if (supportsAPlus && !aPlusTypes.Contains(aPlusType))
        {
            return Results.BadRequest(new { error = "A+ 图比例不受支持。" });
        }

        if (!string.IsNullOrWhiteSpace(mobileValue) && !hasMobileValue)
        {
            return Results.BadRequest(new { error = "generateMobileAPlus 必须是 true 或 false。" });
        }

        if (!string.IsNullOrWhiteSpace(generationCountValue) &&
            (!int.TryParse(generationCountValue, out generationCount) || generationCount is < 1 or > 8))
        {
            return Results.BadRequest(new { error = "generationCount 必须是 1 到 8 的整数。" });
        }

        generateMobileAPlus = supportsAPlus && generateMobileAPlus;
        if (generateMobileAPlus && !aPlusType.StartsWith("高级 A+", StringComparison.Ordinal))
        {
            return Results.BadRequest(new { error = "只有高级 A+ 支持生成对应手机 A+。" });
        }

        if (form.Files.Count > 6)
        {
            return Results.BadRequest(new { error = "一次最多上传 6 张商品图。" });
        }

        if (form.Files.Sum(file => file.Length) > 50 * 1024 * 1024)
        {
            return Results.BadRequest(new { error = "上传图片总大小不能超过 50 MB。" });
        }

        var images = new List<InputImage>();
        foreach (var file in form.Files)
        {
            if (file.Length is <= 0 or > 20 * 1024 * 1024 || !allowedImageTypes.Contains(file.ContentType))
            {
                return Results.BadRequest(new { error = $"图片 {file.FileName} 的类型或大小不受支持。" });
            }

            await using var source = file.OpenReadStream();
            using var memory = new MemoryStream();
            await source.CopyToAsync(memory, cancellationToken);
            images.Add(new InputImage(Path.GetFileName(file.FileName), file.ContentType, memory.ToArray()));
        }

        var generated = await agent.RunAsync(
            new AgentRequest(
                conversationId,
                skillId,
                creationMode,
                prompt,
                salesRegion,
                language,
                platform,
                aPlusType,
                generateMobileAPlus,
                generationCount,
                images),
            cancellationToken);
        var imageUrls = new List<string>(generated.Images.Count);
        foreach (var bytes in generated.Images)
        {
            imageUrls.Add($"/generated/{await store.SaveAsync(bytes, ".png", cancellationToken)}");
        }

        var videoUrls = new List<string>(generated.Videos.Count);
        foreach (var bytes in generated.Videos)
        {
            videoUrls.Add($"/generated/{await store.SaveAsync(bytes, ".mp4", cancellationToken)}");
        }

        return Results.Ok(new
        {
            conversationId,
            generated.Message,
            generated.PlanSummary,
            generated.Plan,
            listing = generated.Listing,
            images = imageUrls,
            videos = videoUrls
        });
    }
    catch (SkillUnavailableException exception)
    {
        return Results.Json(new { error = exception.Message }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (GenerationException exception)
    {
        return Results.Json(new { error = exception.Message }, statusCode: StatusCodes.Status502BadGateway);
    }
}

static bool TokenMatches(string? authorization, string expectedToken)
{
    const string prefix = "Bearer ";
    if (authorization is null || !authorization.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    var actual = Encoding.UTF8.GetBytes(authorization[prefix.Length..]);
    var expected = Encoding.UTF8.GetBytes(expectedToken);
    return actual.Length == expected.Length && CryptographicOperations.FixedTimeEquals(actual, expected);
}

static string FormValue(string value, string fallback) =>
    string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
