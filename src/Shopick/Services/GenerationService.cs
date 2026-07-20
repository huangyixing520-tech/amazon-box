using System.Net.Http.Headers;
using System.Net.Http;
using System.Text.Json;

namespace Shopick.Services;

public sealed class GenerationService(AppStateStore store)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(12) };
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<GenerationResult> GenerateAsync(
        SkillOption skill,
        string prompt,
        IReadOnlyList<ImageAsset> inputs,
        string salesRegion,
        string language,
        string platform,
        string aPlusType,
        bool generateMobileAPlus,
        int generationCount,
        string conversationId,
        string creationMode,
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.ApiBaseUrl))
        {
            return await GenerateDemoAsync(skill, prompt, inputs, generationCount, creationMode, cancellationToken);
        }

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(skill.Id), "skillId");
        form.Add(new StringContent(prompt), "prompt");
        form.Add(new StringContent(conversationId), "conversationId");
        form.Add(new StringContent(creationMode), "creationMode");
        form.Add(new StringContent(salesRegion), "salesRegion");
        form.Add(new StringContent(language), "language");
        form.Add(new StringContent(platform), "platform");
        form.Add(new StringContent(aPlusType), "aPlusType");
        form.Add(new StringContent(generateMobileAPlus.ToString()), "generateMobileAPlus");
        form.Add(new StringContent(generationCount.ToString()), "generationCount");

        var openedFiles = new List<FileStream>();
        try
        {
            foreach (var input in inputs.Where(input => File.Exists(input.Path)))
            {
                var stream = File.OpenRead(input.Path);
                openedFiles.Add(stream);
                var content = new StreamContent(stream);
                content.Headers.ContentType = new MediaTypeHeaderValue(GetMediaType(input.Path));
                form.Add(content, "images", Path.GetFileName(input.Path));
            }

            var endpoint = new Uri(new Uri(settings.ApiBaseUrl.TrimEnd('/') + "/"), "v1/agent");
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = form };
            var token = Environment.GetEnvironmentVariable("SHOPICK_API_TOKEN");
            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"生成服务返回 {(int)response.StatusCode}: {body}");
            }

            var result = JsonSerializer.Deserialize<SkillResponse>(body, JsonOptions)
                         ?? throw new InvalidOperationException("生成服务返回了空结果。");

            var images = new List<ImageAsset>();
            foreach (var imageUrl in result.Images ?? [])
            {
                images.Add(await DownloadImageAsync(endpoint, imageUrl, cancellationToken));
            }

            var videos = new List<VideoAsset>();
            foreach (var videoUrl in result.Videos ?? [])
            {
                videos.Add(await DownloadVideoAsync(endpoint, videoUrl, cancellationToken));
            }

            return new GenerationResult(
                string.IsNullOrWhiteSpace(result.Message) ? $"已完成 {skill.Name} 生成。" : result.Message,
                result.PlanSummary ?? string.Empty,
                images,
                videos);
        }
        finally
        {
            foreach (var stream in openedFiles)
            {
                await stream.DisposeAsync();
            }
        }
    }

    private static async Task<GenerationResult> GenerateDemoAsync(
        SkillOption skill,
        string prompt,
        IReadOnlyList<ImageAsset> inputs,
        int generationCount,
        string creationMode,
        CancellationToken cancellationToken)
    {
        await Task.Delay(1500, cancellationToken);
        if (string.IsNullOrWhiteSpace(skill.Id) && creationMode == "agent")
        {
            return new GenerationResult(
                string.IsNullOrWhiteSpace(prompt)
                    ? "请告诉我商品、目标市场、发布平台，以及你需要的图片或视频。"
                    : "当前是演示模式，我已经收到你的问题。连接 Agent 服务后，这里会返回完整的跨境电商视觉建议。",
                "计划：直接与 Agent 对话 · respond",
                [],
                []);
        }

        if (skill.IsVideo)
        {
            return new GenerationResult(
                "当前是演示模式。连接 Single Agent 服务后，这里会显示真实视频结果。",
                "计划：视频生成 · video",
                [],
                []);
        }

        if (inputs.Count == 0)
        {
            return new GenerationResult(
                $"当前是演示模式。上传一张商品图后，我会用它展示 {generationCount} 张生成结果的完整交互。",
                string.Empty,
                [],
                []);
        }

        var images = Enumerable.Range(0, generationCount)
            .Select(index => new ImageAsset
            {
                Path = inputs[index % inputs.Count].Path,
                Name = $"{skill.Name}-{index + 1}.png",
                IsGenerated = true
            })
            .ToList();

        return new GenerationResult(
            $"{skill.Name} 已生成 {generationCount} 张演示结果。接入套图 Skill 服务后，这里会显示真实输出。",
            "计划：执行电商图片 Skill · skill → image",
            images,
            []);
    }

    private async Task<ImageAsset> DownloadImageAsync(Uri endpoint, string imageUrl, CancellationToken cancellationToken)
    {
        return new ImageAsset
        {
            Path = await DownloadAssetAsync(endpoint, imageUrl, ".png", cancellationToken),
            Name = Path.GetFileName(imageUrl),
            IsGenerated = true
        };
    }

    private async Task<VideoAsset> DownloadVideoAsync(
        Uri endpoint,
        string videoUrl,
        CancellationToken cancellationToken)
    {
        var path = await DownloadAssetAsync(endpoint, videoUrl, ".mp4", cancellationToken);
        return new VideoAsset { Path = path, Name = Path.GetFileName(path) };
    }

    private async Task<string> DownloadAssetAsync(
        Uri endpoint,
        string assetUrl,
        string fallbackExtension,
        CancellationToken cancellationToken)
    {
        var uri = Uri.TryCreate(assetUrl, UriKind.Absolute, out var absolute)
            ? absolute
            : new Uri(endpoint, assetUrl);
        var extension = Path.GetExtension(uri.AbsolutePath);
        if (string.IsNullOrWhiteSpace(extension) || extension.Length > 5)
        {
            extension = fallbackExtension;
        }

        Directory.CreateDirectory(store.GenerationRoot);
        var destination = Path.Combine(store.GenerationRoot, $"{Guid.NewGuid():N}{extension}");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        var token = Environment.GetEnvironmentVariable("SHOPICK_API_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = File.Create(destination);
        await source.CopyToAsync(target, cancellationToken);
        return destination;
    }

    private static string GetMediaType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "image/png"
    };

    private sealed class SkillResponse
    {
        public string Message { get; set; } = string.Empty;
        public string? PlanSummary { get; set; }
        public List<string>? Images { get; set; }
        public List<string>? Videos { get; set; }
    }
}
