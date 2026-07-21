using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Shopick.Api;

public sealed class OpenAiImageClient(HttpClient httpClient)
{
    private const string FakePng =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";

    public static bool IsFakeMode =>
        string.Equals(Environment.GetEnvironmentVariable("SHOPICK_FAKE_GENERATION"), "1", StringComparison.Ordinal);

    public async Task<byte[]> GenerateOneAsync(
        string prompt,
        IReadOnlyList<InputImage> images,
        string size,
        CancellationToken cancellationToken)
    {
        if (IsFakeMode)
        {
            return Convert.FromBase64String(FakePng);
        }

        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new GenerationException("服务端未配置 OPENAI_API_KEY。");
        }

        size = NormalizeSize(size);
        using var request = images.Count == 0
            ? CreateGenerationRequest(prompt, size, apiKey)
            : CreateEditRequest(prompt, images, size, apiKey);
        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new GenerationException("无法连接 OpenAI 图像服务。", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GenerationException("OpenAI 图像生成超时。", exception);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new GenerationException($"OpenAI 图像生成失败 ({(int)response.StatusCode}): {OpenAiError.Read(body)}");
            }

            try
            {
                using var document = JsonDocument.Parse(body);
                var results = document.RootElement.GetProperty("data")
                    .EnumerateArray()
                    .Select(item => Convert.FromBase64String(item.GetProperty("b64_json").GetString()!))
                    .ToArray();
                return results.Length == 1
                    ? results[0]
                    : throw new GenerationException($"OpenAI 返回了 {results.Length} 张图片，预期为 1 张。");
            }
            catch (Exception exception) when (exception is JsonException or FormatException or KeyNotFoundException or InvalidOperationException or ArgumentNullException)
            {
                throw new GenerationException("无法解析 OpenAI 图像响应。", exception);
            }
        }
    }

    private static HttpRequestMessage CreateGenerationRequest(string prompt, string size, string apiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/images/generations")
        {
            Content = JsonContent.Create(new
            {
                model = GetModel(),
                prompt,
                n = 1,
                size,
                quality = "medium",
                output_format = "png"
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return request;
    }

    private static HttpRequestMessage CreateEditRequest(
        string prompt,
        IReadOnlyList<InputImage> images,
        string size,
        string apiKey)
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(GetModel()), "model");
        form.Add(new StringContent(prompt), "prompt");
        form.Add(new StringContent("1"), "n");
        form.Add(new StringContent(size), "size");
        form.Add(new StringContent("medium"), "quality");

        foreach (var image in images)
        {
            var content = new ByteArrayContent(image.Bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue(image.MediaType);
            form.Add(content, "image[]", image.FileName);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, "v1/images/edits") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return request;
    }

    private static string GetModel() =>
        Environment.GetEnvironmentVariable("OPENAI_IMAGE_MODEL")?.Trim() is { Length: > 0 } model
            ? model
            : "gpt-image-2";

    private static string NormalizeSize(string size) => size is "auto" or "1024x1024" or "1024x1536" or "1536x1024"
        ? size
        : "1024x1024";

}

internal static class OpenAiError
{
    public static string Read(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.GetProperty("error").GetProperty("message").GetString() ?? body;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return body.Length <= 1000 ? body : body[..1000];
        }
    }
}

public sealed record InputImage(string FileName, string MediaType, byte[] Bytes);

public sealed class GenerationException : Exception
{
    public GenerationException(string message) : base(message)
    {
    }

    public GenerationException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
