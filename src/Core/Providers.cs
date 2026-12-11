using System.Collections.Concurrent;
using System.Net;
using System.Runtime.CompilerServices;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace YouTubeTranscript.Core;
public sealed record Transcript(string Id, string Source, string Language, string Text, DateTimeOffset Created, string? Title = null, string? TimestampedText = null)
{
    public string SelectText(bool timestamps)=>timestamps ? TimestampedText ?? throw new ProviderException("Timestamps are not available. Retranscribe the video if supported.") : Text;
}
public interface IVideoProvider
{
    Task<Transcript> GetAsync(string id, CancellationToken token);
}
public enum ProviderFailure { InvalidResponse, RateLimited, Unavailable }
public sealed class ProviderException(string message,ProviderFailure reason=ProviderFailure.InvalidResponse,TimeSpan? retryAfter=null) : Exception(message)
{
    public ProviderFailure Reason {get;}=reason;
    public TimeSpan? RetryAfter {get;}=retryAfter;
}

internal static class ProviderJson
{
    public static JsonDocument Parse(string body,CancellationToken ct=default)
    {
        JsonDocument? doc=null;
        try
        {
            doc=JsonDocument.Parse(body);
            Validate(doc.RootElement,ct);
            return doc;
        }
        catch(JsonException){doc?.Dispose();throw new ProviderException("Provider returned invalid JSON.");}
        catch(InvalidOperationException){doc?.Dispose();throw new ProviderException("Provider returned invalid JSON text.");}
        catch{doc?.Dispose();throw;}
    }
    private static void Validate(JsonElement value,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(value.ValueKind==JsonValueKind.Object)
        {
            var names=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in value.EnumerateObject())
            {
                if(!names.Add(p.Name))throw new ProviderException("Provider returned duplicate JSON fields.");
                Validate(p.Value,ct);
            }
        }
        else if(value.ValueKind==JsonValueKind.Array)foreach(var child in value.EnumerateArray())Validate(child,ct);
        else if(value.ValueKind==JsonValueKind.String)_=value.GetString();
    }
    public static TimeSpan? RetryAfter(JsonElement item)
    {
        if(item.ValueKind!=JsonValueKind.Object||!item.TryGetProperty("retryAfter",out var field))return null;
        double seconds;
        if(field.ValueKind==JsonValueKind.Number&&field.TryGetDouble(out seconds)||
           field.ValueKind==JsonValueKind.String&&double.TryParse(field.GetString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out seconds))
            return double.IsFinite(seconds)&&seconds>=0?TimeSpan.FromSeconds(Math.Clamp(seconds,1,7*24*3600)):null;
        return null;
    }
    public static bool Partial(JsonElement item)=>item.ValueKind==JsonValueKind.Object&&new[]{"partial","truncated","preview"}.Any(k=>item.TryGetProperty(k,out var v)&&v.ValueKind!=JsonValueKind.False);
    public static string Language(string? value)=>string.IsNullOrWhiteSpace(value)?"auto":value.Trim();
}

public readonly record struct ProviderHttpResponse(HttpStatusCode Status,string Body,TimeSpan? RetryHint)
{
    public void Deconstruct(out HttpStatusCode status,out string body){status=Status;body=Body;}
}

public sealed class ProviderHttp(HttpClient client)
{
    public const int MaxResponseBytes = 64 * 1024 * 1024;
    private static readonly ConditionalWeakTable<HttpClient,ConcurrentDictionary<string,long>> Cooldowns=new();
    private ConcurrentDictionary<string,long> Limits=>Cooldowns.GetValue(client,_=>new());
    public void RecordCooldown(string provider,TimeSpan duration)
    {
        var end=System.Diagnostics.Stopwatch.GetTimestamp()+(long)(Math.Clamp(duration.TotalSeconds,1,7*24*3600)*System.Diagnostics.Stopwatch.Frequency);
        Limits.AddOrUpdate(provider,end,(_,previous)=>previous>end?previous:end);
    }
    public async Task<ProviderHttpResponse> Send(HttpRequestMessage request, CancellationToken ct,string? hostedProvider=null)
    {
        ct.ThrowIfCancellationRequested();
        if(hostedProvider!=null&&Limits.TryGetValue(hostedProvider,out var until))
        {
            long remaining=until-System.Diagnostics.Stopwatch.GetTimestamp();
            if(remaining>0)throw new ProviderException("Provider cooldown active. Retry later.",ProviderFailure.RateLimited,TimeSpan.FromSeconds((double)remaining/System.Diagnostics.Stopwatch.Frequency));
            Limits.TryRemove(new KeyValuePair<string,long>(hostedProvider,until));
        }
        if(hostedProvider!=null)
        {
            request.Version=HttpVersion.Version11;
            request.VersionPolicy=HttpVersionPolicy.RequestVersionExact;
            request.Headers.ConnectionClose=true;
        }
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        var quota=response.StatusCode==HttpStatusCode.TooManyRequests;
        var unavailable=response.StatusCode==HttpStatusCode.ServiceUnavailable&&response.Headers.RetryAfter!=null;
        if(hostedProvider!=null&&(quota||unavailable))
        {
            var hint=RetryHint(response);
            var delay=hint??TimeSpan.FromMinutes(1);
            RecordCooldown(hostedProvider,delay);
            if(quota)
            {
                var bodyDelay=await ReadQuotaDelay(response,ct).ConfigureAwait(false);
                if(bodyDelay is TimeSpan extra&&extra>delay){delay=extra;RecordCooldown(hostedProvider,delay);}
            }
            ct.ThrowIfCancellationRequested();
            throw new ProviderException(quota?"Provider rate limit reached. Retry later.":"Provider temporarily unavailable. Retry later.",quota?ProviderFailure.RateLimited:ProviderFailure.Unavailable,delay);
        }
        if (!response.IsSuccessStatusCode)
            throw new ProviderException(response.StatusCode switch {
                HttpStatusCode.Unauthorized => "API key rejected.",
                HttpStatusCode.Forbidden => "Provider denied access.",
                HttpStatusCode.TooManyRequests => "Provider rate limit reached. Retry later.",
                HttpStatusCode.NotFound => "Video or transcript unavailable.",
                HttpStatusCode.PaymentRequired => "Provider quota or payment required.",
                _ => $"Provider returned HTTP {(int)response.StatusCode}."
            },response.StatusCode==HttpStatusCode.TooManyRequests?ProviderFailure.RateLimited:ProviderFailure.Unavailable);
        if (response.StatusCode == HttpStatusCode.PartialContent)
            throw new ProviderException("No available captions.");
        int maxBytes=hostedProvider==null||HostedCatalog.RequiresKey(hostedProvider)?MaxResponseBytes:8*1024*1024;
        if (response.Content.Headers.ContentLength > maxBytes)
            throw new ProviderException("Response exceeds the safety limit.");
        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = await stream.ReadAsync(chunk, ct)) != 0)
        {
            if (buffer.Length + n > maxBytes) throw new ProviderException("Response exceeds the safety limit.");
            buffer.Write(chunk, 0, n);
        }
        string body;
        try{body=new UTF8Encoding(false,true).GetString(buffer.GetBuffer(),0,checked((int)buffer.Length)).TrimStart('\uFEFF');}
        catch(DecoderFallbackException){throw new ProviderException("Provider returned invalid UTF-8.");}
        if (string.IsNullOrWhiteSpace(body)) throw new ProviderException("Provider returned no text.");
        return new(response.StatusCode,body,RetryHint(response));
    }
    private static TimeSpan? RetryHint(HttpResponseMessage response)
    {
        var retry=response.Headers.RetryAfter;
        double? seconds=retry?.Delta?.TotalSeconds??(retry?.Date is DateTimeOffset date?(date-DateTimeOffset.UtcNow).TotalSeconds:null);
        if(response.Headers.TryGetValues("X-RateLimit-Reset",out var resets)&&long.TryParse(resets.FirstOrDefault(),out var reset))
        {
            var resetSeconds=(double)reset-DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            seconds=seconds.HasValue?Math.Max(seconds.Value,resetSeconds):resetSeconds;
        }
        return seconds is double n?TimeSpan.FromSeconds(Math.Clamp(n,1,7*24*3600)):null;
    }
    private static async Task<TimeSpan?> ReadQuotaDelay(HttpResponseMessage response,CancellationToken ct)
    {
        const int limit=8192;
        if(response.Content.Headers.ContentLength>limit)return null;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            using var stream=await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var buffer=new MemoryStream();
            var chunk=new byte[1024];
            int n;
            while((n=await stream.ReadAsync(chunk,deadline.Token).ConfigureAwait(false))!=0)
            {
                if(buffer.Length+n>limit)return null;
                buffer.Write(chunk,0,n);
            }
            var body=new UTF8Encoding(false,true).GetString(buffer.GetBuffer(),0,(int)buffer.Length);
            using var doc=ProviderJson.Parse(body,deadline.Token);
            return ProviderJson.RetryAfter(doc.RootElement);
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return null;}
        catch(Exception ex) when(ex is IOException or HttpRequestException or ProviderException or DecoderFallbackException){ct.ThrowIfCancellationRequested();return null;}
    }
    public static HttpClient Create() => new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli }) { Timeout = Timeout.InfiniteTimeSpan };
    public static string RequireKey(string key) => !string.IsNullOrWhiteSpace(key) && key.Length <= 4096 && key.All(ch=>ch is >= '!' and <= '~') ? key : throw new ProviderException("Configure the provider API key.");
}

public sealed class TranscriptAi(ProviderHttp http, string key) : IVideoProvider
{
    public async Task<Transcript> GetAsync(string id, CancellationToken ct)
    {
        _ = Video.Url(id);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://youtube-transcript.ai/transcript/{id}.txt");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ProviderHttp.RequireKey(key));
        var (status, body) = await http.Send(req, ct,"Transcript AI");
        if (status != HttpStatusCode.OK) throw new ProviderException("Unexpected transcript response.");
        if (!body.StartsWith("# Transcript:", StringComparison.Ordinal)) throw new ProviderException("Unexpected transcript format.");
        var firstLine = body.Split('\n', 2)[0].TrimEnd('\r');
        var title = firstLine["# Transcript:".Length..].Trim();
        var lines = body.Split('\n');
        var expected = "Source video: " + Video.Url(id);
        if (!lines.Take(12).Where(line=>line.StartsWith("Source video:",StringComparison.Ordinal)).Select(line=>line.TrimEnd('\r')).SequenceEqual(new[]{expected}) ||
            !lines.Any(line => System.Text.RegularExpressions.Regex.IsMatch(line, @"^\[\d+:\d{2}(?::\d{2})?\]\s+\S")))
            throw new ProviderException("Response has no matching video or transcript paragraphs.");
        var languageLine=lines.Take(12).FirstOrDefault(line=>line.StartsWith("Language: ",StringComparison.Ordinal));
        var language=ProviderJson.Language(languageLine?.Split('·',2)[0]["Language: ".Length..]);
        var (plain,timed)=TranscriptFormats.ParseMarkdown(body,ct);
        return new(id, "YouTube Transcript AI", language, plain, DateTimeOffset.UtcNow, string.IsNullOrWhiteSpace(title)?null:title,timed);
    }
}

public sealed class YtTranscript(ProviderHttp http, string key) : IVideoProvider
{
    public async Task<Transcript> GetAsync(string id, CancellationToken ct)
    {
        _ = Video.Url(id);
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://yttranscript.ai/api/v1/transcripts");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ProviderHttp.RequireKey(key));
        req.Content = new StringContent(JsonSerializer.Serialize(new { ids = new[] { id } }), Encoding.UTF8, "application/json");
        var (status, body) = await http.Send(req, ct);
        if (status != HttpStatusCode.OK) throw new ProviderException("Unexpected transcript response.");
        using var doc = ProviderJson.Parse(body,ct);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || ProviderJson.Partial(root) || !root.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True ||
            !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new ProviderException("Provider did not return a transcript.");
        var entries = data.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object &&
            x.TryGetProperty("videoId", out var value) && value.ValueKind == JsonValueKind.String &&
            value.GetString() == id).ToArray();
        if (entries.Length != 1) throw new ProviderException("No matching transcript available.");
        var entry = entries[0];
        if (ProviderJson.Partial(entry) || !entry.TryGetProperty("transcript", out var segments) || segments.ValueKind != JsonValueKind.Array)
            throw new ProviderException("No transcript segments available.");
        var lines = new List<string>();
        var timed=new StringBuilder();bool hasTimes=true;double previous=-1;
        long length=0;
        foreach (var segment in segments.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            if (segment.ValueKind != JsonValueKind.Object || !segment.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String)
                throw new ProviderException("Invalid transcript segment.");
            var value=text.GetString()!;
            if(value.Contains('\0'))throw new ProviderException("Invalid caption text.");
            length+=value.Length+(lines.Count>0?1L:0L);
            if(length>Cache.MaxCharacters)throw new ProviderException("Transcript exceeds the storage limit.");
            lines.Add(value);
            if(string.IsNullOrWhiteSpace(value))continue;
            if(hasTimes&&segment.TryGetProperty("offset",out var offset)&&offset.ValueKind==JsonValueKind.Number&&offset.TryGetDouble(out var start)&&TranscriptFormats.ValidSeconds(start)&&start>=previous)
            {
                previous=start;
                var line=TranscriptFormats.Stamp(start)+" "+value;
                if((long)timed.Length+line.Length+(timed.Length>0?1:0)>Cache.MaxCharacters){hasTimes=false;timed.Clear();}
                else TranscriptFormats.Append(timed,line,"\n");
            }
            else hasTimes=false;
        }
        var complete = string.Join("\n", lines);
        if (string.IsNullOrWhiteSpace(complete)||complete.Length>Cache.MaxCharacters) throw new ProviderException("Empty or oversized transcript.");
        return new(id, "YTTranscript.ai", ProviderJson.Language(ReadString(entry,"lang")), complete, DateTimeOffset.UtcNow, ReadString(entry,"title"),hasTimes&&timed.Length>0?timed.ToString():null);
    }
    private static string? ReadString(JsonElement item,string name) =>
        item.TryGetProperty(name,out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

// This is the plugin's documented contract for a user-operated URL-to-text service,
// not an undocumented endpoint of any third-party site.
public sealed class LocalUrlProvider(ProviderHttp http, Uri endpoint, string? key, string? model) : IVideoProvider
{
    public static Uri ValidateEndpoint(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ProviderException("Use an HTTPS URL or an HTTP loopback endpoint, without credentials or query parameters.");
        return uri;
    }
    public async Task<Transcript> GetAsync(string id, CancellationToken ct)
    {
        var url = Video.Url(id);
        using var request = new HttpRequestMessage(HttpMethod.Post, ValidateEndpoint(endpoint.AbsoluteUri));
        if (!string.IsNullOrWhiteSpace(key))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ProviderHttp.RequireKey(key));
        var payload = new Dictionary<string,string> { ["url"] = url, ["videoId"] = id };
        if (!string.IsNullOrWhiteSpace(model)) payload["model"] = model;
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        var (status, body) = await http.Send(request, ct);
        if (status != HttpStatusCode.OK) throw new ProviderException("The local URL service must return a completed HTTP 200 response.");
        using var doc = ProviderJson.Parse(body,ct);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || ProviderJson.Partial(root) ||
            !root.TryGetProperty("videoId",out var returnedId) || returnedId.ValueKind != JsonValueKind.String || returnedId.GetString() != id ||
            !root.TryGetProperty("text",out var text) || text.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(text.GetString()))
            throw new ProviderException("Invalid or mismatched local transcript.");
        var timed=ReadString(root,"timestampedText");
        if(root.TryGetProperty("timestampedText",out var field)&&field.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
            throw new ProviderException("Invalid optional timestampedText field.");
        return new(id, "Local URL API", ProviderJson.Language(ReadString(root,"language")), text.GetString()!, DateTimeOffset.UtcNow, ReadString(root,"title"),string.IsNullOrWhiteSpace(timed)?null:timed);
    }
    private static string? ReadString(JsonElement item,string name) =>
        item.TryGetProperty(name,out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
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
        file.Headers.ContentType = new MediaTypeHeaderValue("audio/mpeg");
        form.Add(file, "file", Path.GetFileName(fileName));
        form.Add(new StringContent(model), "model");
        form.Add(new StringContent("json"), "response_format");
        request.Content = form;
        var (status, body) = await http.Send(request, ct);
        if(status!=HttpStatusCode.OK)throw new ProviderException("Speech API must return a completed HTTP 200 response.");
        using var doc = ProviderJson.Parse(body,ct);
        var root=doc.RootElement;
        var text=root.ValueKind==JsonValueKind.Object&&!ProviderJson.Partial(root)&&root.TryGetProperty("text",out var field)&&field.ValueKind==JsonValueKind.String?field.GetString():null;
        return text ?? throw new ProviderException("Speech API response has no text field.");
    }
}
