using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace YouTubeTranscript.Core;

public static class HostedCatalog
{
    public static IReadOnlyList<string> Recommended {get;}=Array.AsReadOnly(new[]{"FreeTranscriptAPI","CleanTranscript","TubeTranscript.com","YouTubeTranscript.co","TranscriptNote","YouTuTranscript","TranscribeYouTube","YouTubeToTranscription","ScribeCue","YTTools.pro"});
    public static IReadOnlyList<string> Additional {get;}=Array.AsReadOnly(new[]{"TranscriptYouTube","TubeScribeAI","Chatzam","CopyYouTubeTranscript","DataToll","YouTube2Text"});
    public static IReadOnlyList<string> All {get;}=Array.AsReadOnly(Recommended.Concat(Additional).ToArray());
    public static IReadOnlyList<string> Keyed {get;}=Array.AsReadOnly(new[]{"Transcript AI","YTTranscript.ai"});
    public static IReadOnlyList<string> ChainSources {get;}=Array.AsReadOnly(All.Concat(Keyed).ToArray());
    public static bool RequiresKey(string? name)=>name!=null&&Keyed.Contains(name);
    public static bool IsHosted(string? name)=>name!=null&&All.Contains(name);
    public static bool IsChainSource(string? name)=>IsHosted(name)||RequiresKey(name);
    public static string DisplayName(string name)=>name switch {
        "Transcript AI"=>"YouTube Transcript AI (personal API key)",
        "YTTranscript.ai"=>"YTTranscript.ai (paid API key)",
        "DataToll" or "YouTube2Text"=>name+" (experimental)",
        _=>name
    };
    public static bool MatchesSource(string name,string source)=>source==name||name=="Transcript AI"&&source=="YouTube Transcript AI";
    public static bool IsProvider(string? name)=>IsHosted(name)||name is "Transcript AI" or "YTTranscript.ai" or "Local endpoint";
    public static bool ValidTimeout(int seconds)=>seconds is 10 or 15 or 30 or 45 or 60 or 90;
    public static bool ValidChain(IReadOnlyList<string>? chain)=>chain!=null&&chain.Count is >=1 and <=10&&chain.All(IsChainSource)&&chain.Distinct(StringComparer.Ordinal).Count()==chain.Count;
}

public sealed class ProviderChain(IReadOnlyList<string> names, int timeoutSeconds, Func<string,IVideoProvider> factory, Action<string>? progress=null,Func<string,string,CancellationToken,Transcript?>? cached=null):IVideoProvider
{
    public async Task<Transcript> GetAsync(string id,CancellationToken ct)
    {
        _=Video.Url(id);
        if(!HostedCatalog.ValidChain(names))throw new ProviderException("Invalid provider chain.");
        var ordered=names.ToArray();
        if(!HostedCatalog.ValidChain(ordered)||!HostedCatalog.ValidTimeout(timeoutSeconds))throw new ProviderException("Invalid provider chain.");
        var failures=new List<string>();
        for(int i=0;i<ordered.Length;i++)
        {
            ct.ThrowIfCancellationRequested();
            string name=ordered[i];
            progress?.Invoke($"Attempt {i+1}/{ordered.Length}: {name}");
            ct.ThrowIfCancellationRequested();
            using var attempt=CancellationTokenSource.CreateLinkedTokenSource(ct);
            attempt.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                var result=cached?.Invoke(name,id,attempt.Token);
                if(result==null)result=await factory(name).GetAsync(id,attempt.Token).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                attempt.Token.ThrowIfCancellationRequested();
                if(result?.Id!=id||!Cache.IsValidTranscript(result))throw new ProviderException("Invalid transcript.");
                return result!;
            }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested&&attempt.IsCancellationRequested){failures.Add(name+": timed out");}
            catch(ProviderException ex){ct.ThrowIfCancellationRequested();failures.Add(name+": "+ex.Message);}
            catch(HttpRequestException){ct.ThrowIfCancellationRequested();failures.Add(name+": network error");}
            catch(IOException){ct.ThrowIfCancellationRequested();failures.Add(name+": network error");}
        }
        ct.ThrowIfCancellationRequested();
        throw new ProviderException("All attempts failed. "+string.Join(" · ",failures));
    }
}

// Public, user-initiated caption endpoints ported from youtube-transcript-mobile.
// No authentication headers, cookies, automatic redirects or generated timestamps.
public sealed class HostedCaptionProvider(ProviderHttp http,string name):IVideoProvider
{
    private const int MaxCaptionChars=1_000_000;
    private static ProviderException Bad()=>new("Invalid or incomplete caption response.");
    private static ProviderException Missing()=>new("No captions available.");
    private static string Q(string value)=>Uri.EscapeDataString(value);
    public static HttpRequestMessage Request(string name,string id)
    {
        var url=Video.Url(id);
        (string target,string? payload,string accept)=name switch
        {
            "FreeTranscriptAPI"=>($"https://api.freetranscriptapi.com/v1/transcript?video_url={id}&format=json",null,"application/json"),
            "DataToll"=>($"https://datatoll.app/v1/extract/youtube-transcript-intel?video={id}&max_videos=1",null,"application/json"),
            "YouTubeToTranscription"=>($"https://youtubetotranscription.com/api/transcript?v={id}",null,"application/json"),
            "TranscribeYouTube"=>("https://transcribeyoutube.com/api/transcript",JsonSerializer.Serialize(new{url,lang="auto"}),"application/json"),
            "YouTube2Text"=>("https://youtube2text.diguardia.org/api/transcript",JsonSerializer.Serialize(new{url,lang="en"}),"application/json"),
            "CleanTranscript"=>($"https://cleantranscript.com/transcript/{id}.txt",null,"text/plain"),
            "TranscriptNote"=>($"https://transcriptnote.com/api/transcript?url={Q(url)}&lang=",null,"application/json"),
            "YouTubeTranscript.co"=>("https://yt-transcript-worker.info-3dproductlab.workers.dev/api/transcript",JsonSerializer.Serialize(new{url}),"application/json"),
            "YouTuTranscript"=>($"https://yoututranscript.com/transcript/{id}",null,"text/html"),
            "ScribeCue"=>($"https://scribecue.com/api/transcript/?v={id}",null,"application/json"),
            "Chatzam"=>("https://chatzam.com/api/transcript",JsonSerializer.Serialize(new{url,lang="en"}),"application/json"),
            "TubeScribeAI"=>($"https://tubescribeai.com/api/transcript?v={id}",null,"application/json"),
            "YTTools.pro"=>($"https://yttools.pro/api/youtube/transcript?v={id}",null,"application/json"),
            "TranscriptYouTube"=>($"https://transcriptyoutube.com/watch?v={id}",null,"text/html"),
            "CopyYouTubeTranscript"=>($"https://copyyoutubetranscript.com/transcript/{id}/download/srt/",null,"text/plain, application/x-subrip"),
            _=>throw new ProviderException("Unknown hosted provider.")
        };
        var req=new HttpRequestMessage(payload==null?HttpMethod.Get:HttpMethod.Post,target);
        req.Headers.Accept.ParseAdd(accept);
        if(payload!=null)req.Content=new StringContent(payload,Encoding.UTF8,"application/json");
        return req;
    }
    public async Task<Transcript> GetAsync(string id,CancellationToken ct)
    {
        using var req=Request(name,id);
        var response=await http.Send(req,ct,name).ConfigureAwait(false);
        if(response.Status!=HttpStatusCode.OK)throw Bad();
        try{return Parse(name,id,response.Body,ct);}
        catch(ProviderException ex) when(ex.Reason==ProviderFailure.RateLimited)
        {
            var delay=ex.RetryAfter??response.RetryHint??TimeSpan.FromMinutes(1);
            if(response.RetryHint is TimeSpan header&&header>delay)delay=header;
            http.RecordCooldown(name,delay);
            throw new ProviderException(ex.Message,ex.Reason,delay);
        }
    }
    private static JsonElement Field(JsonElement root,string key)=>root.ValueKind==JsonValueKind.Object&&root.TryGetProperty(key,out var v)?v:default;
    private static string? Str(JsonElement root,string key)=>Field(root,key).ValueKind==JsonValueKind.String?Field(root,key).GetString():null;
    private static string Required(JsonElement root,string key)=>Str(root,key)??throw Bad();
    private static JsonElement ArrayField(JsonElement root,string key)=>Field(root,key).ValueKind==JsonValueKind.Array?Field(root,key):throw Bad();
    private static bool True(JsonElement root,string key)=>Field(root,key).ValueKind==JsonValueKind.True;
    private static bool Flagged(JsonElement root,string key)=>Field(root,key).ValueKind is not (JsonValueKind.Undefined or JsonValueKind.False);
    private static void Root(JsonElement root,bool preview=false)
    {
        if(root.ValueKind!=JsonValueKind.Object||Flagged(root,"partial")||Flagged(root,"truncated")||(!preview&&Flagged(root,"preview")))throw Bad();
        foreach(var k in new[]{"success","ok"})if(Field(root,k).ValueKind!=JsonValueKind.Undefined&&!True(root,k))throw Bad();
        var error=Field(root,"error");
        if(error.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False)&&!(error.ValueKind==JsonValueKind.String&&error.GetString()==""))throw Bad();
    }
    private static void Identity(JsonElement root,string id,string key="videoId"){if(Str(root,key)!=id)throw Bad();}
    private static void OptionalIdentity(JsonElement root,string id){foreach(var k in new[]{"videoId","video_id"})if(Field(root,k).ValueKind!=JsonValueKind.Undefined)Identity(root,id,k);}
    private static void Count(JsonElement root,string key,JsonElement items){var n=Field(root,key);if(n.ValueKind!=JsonValueKind.Number||!n.TryGetInt32(out int count)||count!=items.GetArrayLength())throw Bad();}
    private static string? Lang(JsonElement root,string key)
    {
        var s=Str(root,key);
        return s!=null&&!s.Equals("auto",StringComparison.OrdinalIgnoreCase)&&s.Length<=35&&Regex.IsMatch(s,@"^[A-Za-z]{2,8}(?:-[A-Za-z0-9]{1,8})*$")?s:null;
    }
    private static double Time(JsonElement value,double divisor=1,bool strings=false)
    {
        double n;
        if(value.ValueKind==JsonValueKind.Number&&value.TryGetDouble(out n)){}
        else if(strings&&value.ValueKind==JsonValueKind.String&&Regex.IsMatch(value.GetString()!,@"^[0-9]+(?:\.[0-9]+)?$")&&double.TryParse(value.GetString(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)){}
        else throw Bad();
        return Time(n/divisor);
    }
    private static double Time(double n)=>double.IsFinite(n)&&n>=0&&n<=315360000?n:throw Bad();
    private static string Norm(string s)=>new(s.Where(c=>!char.IsWhiteSpace(c)).ToArray());
    private sealed class Output(string name,string id,string? title,string? lang)
    {
        private readonly StringBuilder plain=new(),timed=new();
        private double previous=-1;
        private bool hasTimes=true;
        public void Add(string value,double? start,double? end=null,bool strict=true)
        {
            if(start is double s&&(!double.IsFinite(s)||s<previous||s<0||s>315360000||end is double e&&(!double.IsFinite(e)||e<s||e>315360000)))
            {if(strict)throw Bad();start=null;}
            if(start.HasValue)previous=start.Value;
            else {if(strict)throw Bad();hasTimes=false;}
            value=value.Trim();
            if(value.Length==0)return;
            if(!Cache.ValidText(value))throw Bad();
            if((long)plain.Length+value.Length+(plain.Length>0?1:0)>MaxCaptionChars)throw Bad();
            TranscriptFormats.Append(plain,value,"\n");
            if(hasTimes&&start.HasValue)
            {
                var line=TranscriptFormats.Stamp(start.Value)+" "+value;
                if((long)timed.Length+line.Length+(timed.Length>0?1:0)>MaxCaptionChars){hasTimes=false;timed.Clear();}
                else TranscriptFormats.Append(timed,line,"\n");
            }
        }
        public Transcript Finish(string? aggregate=null)
        {
            if(plain.Length==0)throw Missing();
            var text=plain.ToString();
            if(aggregate!=null&&(aggregate.Length>MaxCaptionChars||Norm(aggregate)!=Norm(text)))throw Bad();
            var safeTitle=title==null?null:new string(title.Where(c=>!char.IsControl(c)&&char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(500).ToArray()).Trim();
            if(safeTitle?.Length>0&&char.IsHighSurrogate(safeTitle[^1]))safeTitle=safeTitle[..^1];
            return new(id,name,lang??"auto",text,DateTimeOffset.UtcNow,string.IsNullOrWhiteSpace(safeTitle)||safeTitle==id?null:safeTitle,hasTimes&&timed.Length>0?timed.ToString():null);
        }
    }
    private static void Segments(Output output,JsonElement arr,CancellationToken ct,string start,string text="text",string? duration=null,string? end=null,double scale=1,bool strings=false,bool strict=true)
    {
        if(arr.GetArrayLength()==0)throw Missing();
        foreach(var seg in arr.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            var value=Required(seg,text);
            double? begin=null,finish=null;
            try
            {
                begin=Time(Field(seg,start),scale,strings);
                if(end!=null)finish=Time(Field(seg,end),scale,strings);
                else if(duration!=null)finish=Time(begin.Value+Time(Field(seg,duration),scale,strings));
            }
            catch(ProviderException) when(!strict){begin=null;finish=null;}
            output.Add(value,begin,finish,strict);
        }
    }
    private static readonly TimeSpan RegexLimit=TimeSpan.FromSeconds(2);
    private static Regex Rx(string p,RegexOptions o=RegexOptions.None)=>new(p,o|RegexOptions.CultureInvariant,RegexLimit);
    private static double Clock(string value)
    {
        var parts=value.Split(':');
        if(parts.Length is <2 or >3||parts.Any(p=>p.Length==0||p.Length>9||p.Any(c=>c<'0'||c>'9')))throw Bad();
        var n=parts.Select(p=>long.Parse(p,CultureInfo.InvariantCulture)).ToArray();
        if(n[^1]>59||n.Length==3&&n[1]>59)throw Bad();
        return Time(n.Aggregate(0d,(a,b)=>a*60+b));
    }
    private static Transcript Clean(string id,string body,CancellationToken ct)
    {
        var lines=body.Replace("\r\n","\n").Split('\n');
        var pattern=Rx(@"^\[(\d{1,7}:\d{2}(?::\d{2})?)\]\s+(.+)$");
        int first=Array.FindIndex(lines,l=>pattern.IsMatch(l));
        if(first is <1 or >12||!lines.Take(first).Contains("# URL: "+Video.Url(id))||lines.Take(first).Any(l=>!string.IsNullOrWhiteSpace(l)&&!l.StartsWith('#'))||lines.Take(first).Skip(1).Any(l=>Rx(@"^#\s*(truncated|partial|preview only)(?:\s*[:=]|\s*$)",RegexOptions.IgnoreCase).IsMatch(l)))throw Bad();
        var output=new Output("CleanTranscript",id,lines[0].TrimStart('#').Trim(),null);
        foreach(var line in lines.Skip(first)){ct.ThrowIfCancellationRequested();if(string.IsNullOrWhiteSpace(line))continue;var m=pattern.Match(line);if(!m.Success)throw Bad();output.Add(m.Groups[2].Value,Clock(m.Groups[1].Value));}
        return output.Finish();
    }
    private static Transcript Srt(string id,string body,CancellationToken ct)
    {
        var lines=body.Replace("\r\n","\n").Trim().Split('\n');
        var pattern=Rx(@"^(\d{2,7}:\d{2}:\d{2})[,.](\d{3}) --> (\d{2,7}:\d{2}:\d{2})[,.](\d{3})$");
        var output=new Output("CopyYouTubeTranscript",id,null,null);
        int i=0,expected=1;
        while(i<lines.Length)
        {
            ct.ThrowIfCancellationRequested();
            if(string.IsNullOrWhiteSpace(lines[i])){i++;continue;}
            if(!int.TryParse(lines[i++].Trim(),out int number)||number!=expected++||i>=lines.Length)throw Bad();
            var m=pattern.Match(lines[i++].Trim());if(!m.Success)throw Bad();
            var text=new StringBuilder();while(i<lines.Length&&!string.IsNullOrWhiteSpace(lines[i])){ct.ThrowIfCancellationRequested();TranscriptFormats.Append(text,lines[i++],"\n");}
            if(text.Length==0)throw Bad();
            output.Add(text.ToString(),Clock(m.Groups[1].Value)+int.Parse(m.Groups[2].Value)/1000d,Clock(m.Groups[3].Value)+int.Parse(m.Groups[4].Value)/1000d);
        }
        return output.Finish();
    }
    private static readonly Regex Attribute=Rx(@"\G\s+([A-Za-z_:][A-Za-z0-9_:.-]*)(?:\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'=<>]+)))?",RegexOptions.IgnoreCase);
    private static Dictionary<string,string> Attributes(string source)
    {
        var attrs=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        int pos=0;
        while(pos<source.Length)
        {
            if(string.IsNullOrWhiteSpace(source[pos..]))break;
            var m=Attribute.Match(source,pos);
            if(!m.Success||m.Index!=pos)throw Bad();
            var value=m.Groups[2].Success?m.Groups[2].Value:m.Groups[3].Success?m.Groups[3].Value:m.Groups[4].Value;
            if(!attrs.TryAdd(m.Groups[1].Value,WebUtility.HtmlDecode(value)))throw Bad();
            pos+=m.Length;
        }
        return attrs;
    }
    private const RegexOptions HtmlOptions=RegexOptions.IgnoreCase|RegexOptions.Singleline;
    private static readonly Regex HtmlTitle=Rx(@"<title\b[^>]{0,256}>([^<]{1,1000})</title>",HtmlOptions);
    private static readonly Regex HiddenHtml=Rx(@"<(script|style|template)\b[^>]*>.*?</\1\s*>|<!--.*?-->",HtmlOptions);
    private static readonly Regex UnclosedHidden=Rx(@"<(?:script|style|template)\b|<!--",HtmlOptions);
    private static readonly Regex OrderedList=Rx(@"<ol\b([^>]{0,2048})>(.*?)</ol>",HtmlOptions);
    private static readonly Regex ListItem=Rx(@"<li\b[^>]{0,2048}>(.*?)</li>",HtmlOptions);
    private static readonly Regex CaptionRow=Rx(@"^\s*<a\b([^>]{1,2048})>([^<]{1,32})</a>\s*<(p|div)\b[^>]{0,2048}>(.*?)</\3>\s*$",HtmlOptions);
    private static readonly Regex InnerParagraph=Rx(@"^\s*<p\b[^>]{0,2048}>(.*?)</p>\s*$",HtmlOptions);
    private static readonly Regex BreakTag=Rx(@"<br\s*/?>",HtmlOptions);
    private static readonly Regex AnyTag=Rx(@"<[^>]*>");
    private static Transcript Html(string name,string id,string body,CancellationToken ct)
    {
        if(!body.Contains("<html",StringComparison.OrdinalIgnoreCase)||!body.Contains("</html>",StringComparison.OrdinalIgnoreCase))throw Bad();
        var title=HtmlTitle.Match(body);
        var visible=HiddenHtml.Replace(body,"");
        if(UnclosedHidden.IsMatch(visible))throw Bad();
        var results=new List<Transcript>();
        foreach(Match list in OrderedList.Matches(visible))
        {
            ct.ThrowIfCancellationRequested();
            if(name=="TranscriptYouTube")
            {
                var attrs=Attributes(list.Groups[1].Value);
                if(!attrs.TryGetValue("class",out var cls)||!cls.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Contains("transcript-list"))continue;
            }
            var output=new Output(name,id,title.Success?WebUtility.HtmlDecode(title.Groups[1].Value):null,null);
            var contents=list.Groups[2].Value;int cursor=0,count=0;bool invalid=false;
            foreach(Match row in ListItem.Matches(contents))
            {
                ct.ThrowIfCancellationRequested();
                if(!string.IsNullOrWhiteSpace(contents[cursor..row.Index])||row.Length>64000){invalid=true;break;}
                cursor=row.Index+row.Length;
                var m=CaptionRow.Match(row.Groups[1].Value);
                if(!m.Success){invalid=true;break;}
                var attrs=Attributes(m.Groups[1].Value);
                if(!attrs.TryGetValue("href",out var url)||Video.Parse(url)!=id||!Uri.TryCreate(url,UriKind.Absolute,out var uri)){invalid=true;break;}
                var start=Clock(WebUtility.HtmlDecode(m.Groups[2].Value).Trim());
                var targets=uri.Query.TrimStart('?').Split('&').Where(p=>p.StartsWith("t=",StringComparison.Ordinal)).ToArray();
                if(targets.Length!=1||!long.TryParse(targets[0][2..].TrimEnd('s'),NumberStyles.None,CultureInfo.InvariantCulture,out var t)||Math.Abs(start-t)>1){invalid=true;break;}
                var raw=m.Groups[4].Value;
                var inner=InnerParagraph.Match(raw);
                if(m.Groups[3].Value.Equals("div",StringComparison.OrdinalIgnoreCase)&&inner.Success)raw=inner.Groups[1].Value;
                raw=BreakTag.Replace(raw,"\n");
                if(AnyTag.IsMatch(raw)){invalid=true;break;}
                output.Add(WebUtility.HtmlDecode(raw),start);count++;
            }
            if(!invalid&&count>0&&string.IsNullOrWhiteSpace(contents[cursor..]))results.Add(output.Finish());
        }
        return results.Count==1?results[0]:throw Bad();
    }
    public static Transcript Parse(string name,string id,string body,CancellationToken ct=default)
    {
        _=Video.Url(id);ct.ThrowIfCancellationRequested();
        if(body.Length>8*1024*1024||body.Contains('\0'))throw Bad();
        body=body.TrimStart('\uFEFF');
        try
        {
            if(name=="CleanTranscript")return Clean(id,body,ct);
            if(name is "YouTuTranscript" or "TranscriptYouTube")return Html(name,id,body,ct);
            if(name=="CopyYouTubeTranscript")return Srt(id,body,ct);
            using var doc=ProviderJson.Parse(body,ct);
            var root=doc.RootElement;
            if(name=="TranscribeYouTube"&&!True(root,"ok"))throw new ProviderException(Str(root,"error") switch {"NO_CAPTIONS"=>"No captions available.","RATE_LIMITED"=>"Provider rate limit reached.",_=>"Provider unavailable."},Str(root,"error")=="RATE_LIMITED"?ProviderFailure.RateLimited:ProviderFailure.Unavailable,ProviderJson.RetryAfter(root));
            Root(root,name=="DataToll");OptionalIdentity(root,id);
            Output Out(JsonElement item,string? language)=>new(name,id,Str(item,"title"),language);
            Output output;JsonElement items;
            switch(name)
            {
                case "FreeTranscriptAPI":
                    output=Out(root,Lang(root,"language")??throw Bad());Segments(output,ArrayField(root,"transcript"),ct,"start",duration:"duration",strict:false);return output.Finish();
                case "YouTubeToTranscription":
                    Identity(root,id);items=ArrayField(root,"cues");Count(root,"cueCount",items);output=Out(root,Lang(root,"language")??throw Bad());Segments(output,items,ct,"startMs",duration:"durationMs",scale:1000,strict:false);return output.Finish(Required(root,"text"));
                case "TranscribeYouTube":
                    Identity(root,id);output=Out(root,Lang(root,"selectedLang")??throw Bad());Segments(output,ArrayField(root,"transcript"),ct,"start",duration:"dur",strict:false);return output.Finish();
                case "YouTube2Text":
                    Identity(root,id,"video_id");items=ArrayField(root,"segments");Count(root,"segment_count",items);output=Out(root,Lang(root,"language")??Lang(root,"lang"));Segments(output,items,ct,"start",duration:"duration",strict:false);return output.Finish(Required(root,"text"));
                case "DataToll":
                    if(Str(root,"extractor")!="youtube_transcript_intel"||Field(root,"charged").ValueKind!=JsonValueKind.False||!True(root,"preview"))throw Bad();
                    items=ArrayField(root,"items");Count(root,"count",items);if(items.GetArrayLength()!=1)throw Bad();
                    var item=items[0];Root(item);Identity(item,id,"video_id");if(Video.Parse(Required(item,"video_url"))!=id||Field(item,"is_live").ValueKind!=JsonValueKind.False)throw Bad();
                    items=ArrayField(item,"segments");Count(item,"segment_count",items);output=Out(item,Lang(item,"language_code"));Segments(output,items,ct,"start_ms",duration:"duration_ms",scale:1000,strict:false);return output.Finish(Required(item,"transcript_text"));
                case "TranscriptNote":
                    Identity(root,id);output=Out(root,Lang(root,"lang"));Segments(output,ArrayField(root,"segments"),ct,"start");return output.Finish();
                case "YouTubeTranscript.co":
                    var metadata=Field(root,"metadata");Root(metadata);Identity(metadata,id,"id");output=Out(metadata,Lang(metadata,"language"));Segments(output,ArrayField(root,"transcript"),ct,"startMs",end:"endMs",scale:1000,strings:true);return output.Finish();
                case "ScribeCue":
                    var meta=Field(root,"meta");Root(meta);Identity(meta,id,"id");output=Out(meta,Lang(root,"lang"));Segments(output,ArrayField(root,"segments"),ct,"s",text:"t",duration:"d");return output.Finish();
                case "Chatzam":
                    var thumbnail=Str(root,"thumbnail");
                    if(Uri.TryCreate(thumbnail,UriKind.Absolute,out var thumbnailUri)&&(thumbnailUri.Host is "i.ytimg.com" or "img.youtube.com"))
                    {var p=thumbnailUri.AbsolutePath.Trim('/').Split('/');if(p.Length>=2&&(p[0] is "vi" or "vi_webp")&&p[1]!=id)throw Bad();}
                    output=Out(root,Lang(root,"lang"));Segments(output,ArrayField(root,"segments"),ct,"start",duration:"dur");return output.Finish(Required(root,"text"));
                case "TubeScribeAI":
                    Identity(root,id);output=Out(root,Lang(root,"language"));Segments(output,ArrayField(root,"cues"),ct,"startMs",end:"endMs",scale:1000);return output.Finish();
                case "YTTools.pro":
                    if(!True(root,"success"))throw Bad();var data=Field(root,"data");Root(data);Identity(data,id);output=Out(data,Lang(data,"language"));Segments(output,ArrayField(data,"segments"),ct,"offset",duration:"duration");return output.Finish(Required(data,"fullText"));
                default:throw Bad();
            }
        }
        catch(JsonException){throw Bad();}
        catch(RegexMatchTimeoutException){throw Bad();}
        catch(FormatException){throw Bad();}
        catch(InvalidOperationException){throw Bad();}
        catch(OverflowException){throw Bad();}
    }
}
