using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace YouTubeTranscript.Core;
public sealed record Transcript(string Id, string Source, string Language, string Text, DateTimeOffset Created, string? Title = null);
public interface IVideoProvider
{
    Task<Transcript> GetAsync(string id, CancellationToken token);
}
public sealed class ProviderException(string message) : Exception(message);

public sealed class ProviderHttp(HttpClient client)
{
    public const int MaxResponseBytes = 64 * 1024 * 1024;
    public async Task<(HttpStatusCode Status, string Body)> Send(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new ProviderException(response.StatusCode switch {
                HttpStatusCode.Unauthorized => "API key rejected.",
                HttpStatusCode.Forbidden => "Provider denied access.",
                HttpStatusCode.TooManyRequests => "Provider rate limit reached. Retry later.",
                HttpStatusCode.NotFound => "Video or transcript unavailable.",
                HttpStatusCode.PaymentRequired => "Provider quota or payment required.",
                _ => $"Provider returned HTTP {(int)response.StatusCode}."
            });
        if (response.StatusCode == HttpStatusCode.PartialContent)
            throw new ProviderException("No available captions.");
        if (response.Content.Headers.ContentLength > MaxResponseBytes)
            throw new ProviderException("Response exceeds the 64 MiB safety limit.");
        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = await stream.ReadAsync(chunk, ct)) != 0)
        {
            if (buffer.Length + n > MaxResponseBytes) throw new ProviderException("Response exceeds the 64 MiB safety limit.");
            buffer.Write(chunk, 0, n);
        }
        var body = new UTF8Encoding(false, true).GetString(buffer.ToArray()).TrimStart('\uFEFF');
        if (string.IsNullOrWhiteSpace(body)) throw new ProviderException("Provider returned no text.");
        return (response.StatusCode, body);
    }
    public static HttpClient Create() => new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
    public static string RequireKey(string key) => !string.IsNullOrWhiteSpace(key) && !key.Any(char.IsControl) ? key : throw new ProviderException("Configure the provider API key.");
}

public sealed class TranscriptAi(ProviderHttp http, string key) : IVideoProvider
{
    public async Task<Transcript> GetAsync(string id, CancellationToken ct)
    {
        _ = Video.Url(id);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://youtube-transcript.ai/transcript/{id}.txt");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ProviderHttp.RequireKey(key));
        var (_, body) = await http.Send(req, ct);
        if (!body.StartsWith("# Transcript:", StringComparison.Ordinal)) throw new ProviderException("Unexpected transcript format.");
        var firstLine = body.Split('\n', 2)[0].TrimEnd('\r');
        var title = firstLine["# Transcript:".Length..].Trim();
        return new(id, "YouTube Transcript AI", "auto", body, DateTimeOffset.UtcNow, title);
    }
}

public sealed class TranscriptApi(ProviderHttp http, string key) : IVideoProvider
{
    public async Task<Transcript> GetAsync(string id, CancellationToken ct)
    {
        _ = Video.Url(id);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://transcriptapi.com/api/v2/youtube/transcript?video_url={id}&format=text&include_timestamp=false");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ProviderHttp.RequireKey(key));
        var (_, body) = await http.Send(req, ct);
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var text = root.GetProperty("transcript").GetString();
        if (string.IsNullOrWhiteSpace(text)) throw new ProviderException("No transcript available.");
        var language = root.TryGetProperty("language", out var lang) && lang.ValueKind == JsonValueKind.String ? lang.GetString() ?? "auto" : "auto";
        return new(id, "TranscriptAPI", language, text, DateTimeOffset.UtcNow);
    }
}

public sealed class Supadata(ProviderHttp http, string key, bool generate = false) : IVideoProvider
{
    public async Task<Transcript> GetAsync(string id, CancellationToken ct)
    {
        var mode = generate ? "generate" : "native";
        var url = "https://api.supadata.ai/v1/transcript?text=true&mode=" + mode + "&url=" + Uri.EscapeDataString(Video.Url(id));
        async Task<(HttpStatusCode Status, string Body)> Get(string endpoint)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, endpoint);
            req.Headers.Add("x-api-key", ProviderHttp.RequireKey(key));
            return await http.Send(req, ct);
        }
        var (status, body) = await Get(url);
        if (status == HttpStatusCode.Accepted)
        {
            using var started = JsonDocument.Parse(body);
            var job = started.RootElement.GetProperty("jobId").GetString();
            if (!Guid.TryParse(job, out _)) throw new ProviderException("Invalid remote job ID.");
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
                (_, body) = await Get("https://api.supadata.ai/v1/transcript/" + Uri.EscapeDataString(job));
                using var polled = JsonDocument.Parse(body);
                var state = polled.RootElement.GetProperty("status").GetString();
                if (state == "completed") break;
                if (state != "queued" && state != "active") throw new ProviderException("Remote transcription failed or returned an unknown state.");
            }
        }
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var text = root.GetProperty("content");
        if (text.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(text.GetString())) throw new ProviderException("No transcript available.");
        return new(id, generate ? "Supadata speech recognition" : "Supadata captions", root.GetProperty("lang").GetString() ?? "auto", text.GetString()!, DateTimeOffset.UtcNow);
    }
}

public sealed class SpeechEndpoint(ProviderHttp http, Uri endpoint, string model, string? key)
{
    public static Uri ValidateEndpoint(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            !uri.AbsolutePath.EndsWith("/audio/transcriptions", StringComparison.Ordinal))
            throw new ProviderException("Use an HTTPS transcription endpoint or HTTP loopback endpoint ending in /audio/transcriptions.");
        return uri;
    }
    public async Task<string> TranscribeAsync(Stream audio, string fileName, CancellationToken ct)
    {
        var target = ValidateEndpoint(endpoint.AbsoluteUri);
        if (string.IsNullOrWhiteSpace(model)) throw new ProviderException("Set the speech model ID.");
        using var request = new HttpRequestMessage(HttpMethod.Post, target);
        if (!string.IsNullOrWhiteSpace(key)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ProviderHttp.RequireKey(key));
        using var form = new MultipartFormDataContent();
        var file = new StreamContent(audio);
        form.Add(file, "file", Path.GetFileName(fileName));
        form.Add(new StringContent(model), "model");
        form.Add(new StringContent("json"), "response_format");
        request.Content = form;
        var (_, body) = await http.Send(request, ct);
        using var doc = JsonDocument.Parse(body);
        var text = doc.RootElement.GetProperty("text").GetString();
        return !string.IsNullOrWhiteSpace(text) ? text : throw new ProviderException("No speech detected.");
    }
}
