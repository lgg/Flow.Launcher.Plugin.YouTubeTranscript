using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace YouTubeTranscript.Core;

public sealed class TubeTranscript(ProviderHttp http) : IVideoProvider
{
    public async Task<Transcript> GetAsync(string id,CancellationToken ct)
    {
        _=Video.Url(id);
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://yt-to-text.com/api/v1/Subtitles");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        // Public application routing fields observed in the ordinary browser request.
        // No browser identity, cookies, credentials, or anti-bot tokens are copied.
        request.Headers.Add("x-app-version","1");
        request.Headers.Add("x-source","tubetranscript");
        request.Headers.UserAgent.ParseAdd("FlowLauncher-YouTubeTranscript/"+(typeof(TubeTranscript).Assembly.GetName().Version?.ToString(3)??"0.0.0"));
        request.Content=new StringContent(JsonSerializer.Serialize(new{video_id=id}),Encoding.UTF8,"application/json");
        var (status,body)=await http.Send(request,ct,"TubeTranscript.com");
        if(status!=HttpStatusCode.OK)throw new ProviderException("TubeTranscript did not return a completed response.");
        return Parse(id,body,ct);
    }

    public static Transcript Parse(string id,string body,CancellationToken ct=default)
    {
        _=Video.Url(id);
        try
        {
            using var doc=ProviderJson.Parse(body,ct);
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||ReadString(root,"status")!="READY"||ProviderJson.Partial(root))
                throw new ProviderException("TubeTranscript did not return ready captions.");
            if(root.TryGetProperty("videoID",out var identity)&&identity.ValueKind!=JsonValueKind.String&&identity.ValueKind!=JsonValueKind.Null)
                throw new ProviderException("Invalid TubeTranscript video identity.");
            var returnedId=ReadString(root,"videoID");
            // The observed READY response leaves videoID blank; a nonempty ID must match.
            if(!string.IsNullOrEmpty(returnedId)&&returnedId!=id)
                throw new ProviderException("TubeTranscript returned a different video.");
            if(!root.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Object||ProviderJson.Partial(data)||
               !data.TryGetProperty("transcripts",out var segments)||segments.ValueKind!=JsonValueKind.Array)
                throw new ProviderException("TubeTranscript response has no caption segments.");
            var output=new StringBuilder();
            var timed=new StringBuilder();bool hasTimes=true;
            double previousStart=-1;
            foreach(var segment in segments.EnumerateArray())
            {
                ct.ThrowIfCancellationRequested();
                if(segment.ValueKind!=JsonValueKind.Object||
                   !segment.TryGetProperty("t",out var content)||content.ValueKind!=JsonValueKind.String||
                   !TrySeconds(segment,"s",out var start)||!TrySeconds(segment,"e",out var end)||
                   start<previousStart||end<start)
                    throw new ProviderException("Invalid TubeTranscript caption segment.");
                previousStart=start;
                var text=content.GetString()!.Trim();
                if(text.Contains('\0'))throw new ProviderException("Invalid caption text.");
                if(text.Length==0)continue;
                if((long)output.Length+text.Length+(output.Length>0?1:0)>1_000_000)throw new ProviderException("Transcript exceeds the hosted caption limit.");
                TranscriptFormats.Append(output,text," ");
                if(hasTimes)
                {
                    var line=TranscriptFormats.Stamp(start)+" "+text;
                    if((long)timed.Length+line.Length+(timed.Length>0?1:0)>1_000_000){hasTimes=false;timed.Clear();}
                    else TranscriptFormats.Append(timed,line,"\n");
                }
            }
            if(output.Length==0)throw new ProviderException("TubeTranscript returned no captions.");
            var title=ReadString(root,"title")??ReadString(data,"title");
            return new(id,"TubeTranscript.com","auto",output.ToString(),DateTimeOffset.UtcNow,string.IsNullOrWhiteSpace(title)?null:title,hasTimes?timed.ToString():null);
        }
        catch(JsonException){throw new ProviderException("Invalid TubeTranscript JSON response.");}
    }

    private static string? ReadString(JsonElement item,string name)=>
        item.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString():null;
    private static bool TrySeconds(JsonElement item,string name,out double value)
    {
        value=0;
        if(!item.TryGetProperty(name,out var field))return false;
        bool valid=field.ValueKind==JsonValueKind.String
            ?double.TryParse(field.GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out value)
            :field.ValueKind==JsonValueKind.Number&&field.TryGetDouble(out value);
        return valid&&TranscriptFormats.ValidSeconds(value);
    }
}
