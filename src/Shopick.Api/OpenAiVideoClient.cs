using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Shopick.Api;

public sealed class OpenAiVideoClient(HttpClient httpClient)
{
    private static readonly byte[] FakeMp4 =
    [
        0, 0, 0, 24, 102, 116, 121, 112, 109, 112, 52, 50,
        0, 0, 0, 0, 109, 112, 52, 50, 105, 115, 111, 109
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<byte[]> GenerateAsync(
        string prompt,
        InputImage? inputReference,
        CancellationToken cancellationToken)
    {
        if (OpenAiImageClient.IsFakeMode)
        {
            return FakeMp4;
        }

        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new GenerationException("服务端未配置 OPENAI_API_KEY。");
        }

        using var form = new MultipartFormDataContent
        {
            { new StringContent(GetModel()), "model" },
            { new StringContent(prompt), "prompt" },
            { new StringContent("720x1280"), "size" },
            { new StringContent("8"), "seconds" }
        };
        if (inputReference is not null)
        {
            var reference = new ByteArrayContent(inputReference.Bytes);
            reference.Headers.ContentType = new MediaTypeHeaderValue(inputReference.MediaType);
            form.Add(reference, "input_reference", inputReference.FileName);
        }

        using var createRequest = Authorized(HttpMethod.Post, "v1/videos", apiKey, form);
        var job = await SendJobAsync(createRequest, cancellationToken);
        var elapsed = Stopwatch.StartNew();

        while (job.Status is "queued" or "in_progress")
        {
            if (elapsed.Elapsed > TimeSpan.FromMinutes(9))
            {
                throw new GenerationException("视频生成超过 9 分钟仍未完成。");
            }

            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            using var statusRequest = Authorized(HttpMethod.Get, $"v1/videos/{job.Id}", apiKey);
            job = await SendJobAsync(statusRequest, cancellationToken);
        }

        if (job.Status != "completed")
        {
            throw new GenerationException(
                string.IsNullOrWhiteSpace(job.Error?.Message)
                    ? "视频生成失败。"
                    : $"视频生成失败：{job.Error.Message}");
        }

        using var downloadRequest = Authorized(HttpMethod.Get, $"v1/videos/{job.Id}/content", apiKey);
        using var response = await SendAsync(downloadRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new GenerationException($"OpenAI 视频下载失败 ({(int)response.StatusCode}): {OpenAiError.Read(body)}");
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    private async Task<VideoJob> SendJobAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new GenerationException($"OpenAI 视频生成失败 ({(int)response.StatusCode}): {OpenAiError.Read(body)}");
        }

        try
        {
            return JsonSerializer.Deserialize<VideoJob>(body, JsonOptions)
                   ?? throw new GenerationException("OpenAI 返回了空的视频任务。");
        }
        catch (JsonException exception)
        {
            throw new GenerationException("无法解析 OpenAI 视频响应。", exception);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new GenerationException("无法连接 OpenAI 视频服务。", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GenerationException("OpenAI 视频服务请求超时。", exception);
        }
    }

    private static HttpRequestMessage Authorized(
        HttpMethod method,
        string path,
        string apiKey,
        HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return request;
    }

    private static string GetModel() =>
        Environment.GetEnvironmentVariable("OPENAI_VIDEO_MODEL")?.Trim() is { Length: > 0 } model
            ? model
            : "sora-2";

    private sealed class VideoJob
    {
        public string Id { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public VideoError? Error { get; set; }
    }

    private sealed class VideoError
    {
        public string Message { get; set; } = string.Empty;
    }
}
