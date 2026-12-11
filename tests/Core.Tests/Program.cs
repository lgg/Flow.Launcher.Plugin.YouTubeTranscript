using System.Net;
using System.Text;
using YouTubeTranscript.Core;
const string id="dQw4w9WgXcQ";
void Check(bool value,string label){if(!value)throw new Exception(label);}
Check(Video.Parse(null)==null && Video.Parse("  ")==null,"empty video input");
Check(Video.Parse("https://youtu.be/"+id+"?t=10")==id,"short");
Check(Video.Parse("https://www.youtube.com/shorts/"+id)==id,"shorts");
Check(Video.Parse("https://youtube.com.evil.example/watch?v="+id)==null,"spoofed host");
Check(Video.Parse("https://youtube.com/watch?v="+id+"&v="+id)==null,"duplicate v");
Check(Video.Parse("https://youtube.com:444/watch?v="+id)==null,"port");
var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
try{
    var maintenance=new List<string>();
    var cache=new Cache(dir,(operation,_)=>maintenance.Add(operation));
    cache.Delete(id);
    Check(!Directory.Exists(dir)&&cache.Read(id)==null,"deleting a failed first request does not create a cache directory");
    var longText=string.Concat(Enumerable.Repeat("Привет 🌍 中文\n",300000));
    cache.Save(new(id,"test","ru",longText,DateTimeOffset.UtcNow));
    Check(cache.Read(id)?.Text==longText,"full Unicode roundtrip");
    Check(cache.ReadSummary(id)?.Characters==longText.Length,"metadata index");
    File.WriteAllText(Path.Combine(dir,Cache.FileKey(id)+".meta.json"),"broken");
    Check(cache.ReadSummary(id)?.Characters==longText.Length,"corrupt index rebuilt");
    Check(maintenance.Contains("Read derived index"),"corrupt derived index is diagnosed");
    Check(File.ReadAllText(cache.Export(id))==longText,"full Unicode export");
    try{cache.Save(new(id,"test","ru","",DateTimeOffset.UtcNow));throw new Exception("accepted empty");}catch(InvalidDataException){}
    Check(cache.Read(id)?.Text==longText,"previous result preserved");
    foreach(var invalidText in new[]{"before\0after","invalid\uD800"})
    {
        try{cache.Save(new(id,"test","ru",invalidText,DateTimeOffset.UtcNow));throw new Exception("accepted invalid clipboard text");}
        catch(InvalidDataException){}
        Check(cache.Read(id)?.Text==longText,"invalid text preserves previous record");
    }
    using(var cancelled=new CancellationTokenSource()){
        cancelled.Cancel();
        try{cache.Save(new(id,"test","ru","replacement",DateTimeOffset.UtcNow),cancelled.Token);throw new Exception("cancelled save accepted");}catch(OperationCanceledException){}
    }
    Check(cache.Read(id)?.Text==longText,"cancel preserves result");
    Check(File.Exists(Path.Combine(dir,Cache.FileKey(id)+".txt")),"cancel preserves exported text");
    if(OperatingSystem.IsWindows())
    {
        using(var locked=new FileStream(cache.Export(id),FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            cache.Save(new(id,"test","ru","updated with locked export",DateTimeOffset.UtcNow));
            Check(cache.Read(id)?.Text=="updated with locked export","locked TXT does not block authoritative refresh");
            Check(maintenance.Contains("Delete derived export"),"locked export cleanup logged without failing successful save");
        }
        Check(File.ReadAllText(cache.Export(id))=="updated with locked export","export regenerated after unlock");
    }
    if(OperatingSystem.IsWindows())
    {
        var previous=cache.Read(id)!;
        var index=Path.Combine(dir,Cache.FileKey(id)+".meta.json");
        using(var locked=new FileStream(index,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            try{cache.Save(previous with {Text="new record"});throw new Exception("refresh committed while index could not be invalidated");}catch(IOException){}
            Check(cache.Read(id)?.Text==previous.Text,"locked index preserves authoritative record");
        }
    }
    cache.Save(new(id,"test","ru","new text",DateTimeOffset.UtcNow));
    Check(cache.ReadSummary(id)?.Characters==8 && !File.Exists(Path.Combine(dir,Cache.FileKey(id)+".txt")),"refresh invalidates metadata and export");
    cache.Delete(id);Check(cache.Read(id)==null && !File.Exists(Path.Combine(dir,Cache.FileKey(id)+".txt")) && !File.Exists(Path.Combine(dir,Cache.FileKey(id)+".meta.json")),"delete");
    var caseId="DQw4w9WgXcQ";
    File.WriteAllText(Path.Combine(dir,id+".json"),System.Text.Json.JsonSerializer.Serialize(new Transcript(id,"test","en","legacy",DateTimeOffset.UtcNow)));
    Check(cache.Ids().Contains(id)&&cache.Read(id)?.Text=="legacy","legacy migrated");
    Check(File.Exists(Path.Combine(dir,Cache.FileKey(id)+".json"))&&!File.Exists(Path.Combine(dir,id+".json")),"migration moved original");
    cache.Save(new(caseId,"test","en","different video",DateTimeOffset.UtcNow));
    Check(cache.Read(id)?.Text=="legacy"&&cache.Read(caseId)?.Text=="different video","case-sensitive cache identities");
    Check(cache.Ids().Order().SequenceEqual(new[]{id,caseId}.Order()),"both IDs enumerated");
    cache.Delete(caseId);Check(cache.Read(id)?.Text=="legacy","case-sensitive deletion");
    cache.Delete(id);Check(!cache.Ids().Any(),"all migrated entries removed");
    File.WriteAllText(Path.Combine(dir,id+".json"),"{}");
    Check(cache.Ids().Contains(id),"corrupt legacy file does not prevent startup");
    cache.Delete(id);Check(!cache.Ids().Any(),"corrupt legacy record can be removed");
    var legacyPath=Path.Combine(dir,id+".json");
    var modernPath=Path.Combine(dir,Cache.FileKey(id)+".json");
    void WriteLegacy(string text)=>File.WriteAllText(legacyPath,System.Text.Json.JsonSerializer.Serialize(new Transcript(id,"test","en",text,DateTimeOffset.UtcNow)));
    WriteLegacy("valid old record");
    File.WriteAllText(modernPath,"{broken");
    Check(cache.Ids().Contains(id)&&cache.Read(id)?.Text=="valid old record","startup migration recovers corrupt destination");
    Check(!File.Exists(legacyPath),"recovered record migrated");
    cache.Save(new(id,"test","en","newer record",DateTimeOffset.UtcNow));
    WriteLegacy("obsolete record");
    Check(cache.Ids().Contains(id)&&cache.Read(id)?.Text=="newer record"&&!File.Exists(legacyPath),"valid destination takes precedence over obsolete legacy");
    WriteLegacy("direct recovery");
    File.WriteAllText(modernPath,"{}");
    Check(cache.Read(id)?.Text=="direct recovery","direct read recovers valid legacy");
    cache.Delete(id);Check(!cache.Ids().Any(),"recovered cache deleted");
    if(OperatingSystem.IsWindows())
    {
        WriteLegacy("fallback with locked destination");
        File.WriteAllText(modernPath,"{broken");
        using(var locked=new FileStream(modernPath,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Check(cache.ReadSummary(id)?.Characters=="fallback with locked destination".Length,"locked migration reads legacy record");
            Check(File.Exists(legacyPath)&&!File.Exists(Path.Combine(dir,Cache.FileKey(id)+".meta.json")),"failed migration does not index damaged destination");
        }
        Check(cache.ReadSummary(id)?.Characters=="fallback with locked destination".Length&&!File.Exists(legacyPath),"migration succeeds after unlock");
        cache.Delete(id);
    }
}finally{Directory.Delete(dir,true);}
using var client=new HttpClient(new Fixture((r)=>{
    Check(r.Headers.Authorization?.Parameter=="test","header auth");
    Check(r.RequestUri?.AbsoluteUri=="https://yttranscript.ai/api/v1/transcripts","fixed endpoint");
    Check(r.Method==HttpMethod.Post,"POST method");
    using var payload=System.Text.Json.JsonDocument.Parse(r.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
    Check(payload.RootElement.GetProperty("ids")[0].GetString()==id,"exact video ID");
    return new(HttpStatusCode.OK){Content=new StringContent("{\"success\":true,\"data\":[{\"videoId\":\""+id+"\",\"lang\":\"ru\",\"title\":\"Example\",\"transcript\":[{\"text\":\"Привет 🌍\"},{\"text\":\"中文\"}]}]}",Encoding.UTF8,"application/json")};
}));
var result=await new YtTranscript(new ProviderHttp(client),"test").GetAsync(id,CancellationToken.None);
Check(result.Text=="Привет 🌍\n中文" && result.Language=="ru" && result.Title=="Example"&&result.TimestampedText==null,"API Unicode and metadata without offsets");
using var ai=new HttpClient(new Fixture(r=>{
    Check(r.RequestUri?.AbsoluteUri=="https://youtube-transcript.ai/transcript/"+id+".txt","AI API URL");
    return new(HttpStatusCode.OK){Content=new StringContent("# Transcript: Example\n\nSource video: https://www.youtube.com/watch?v="+id+"\nLanguage: ru · Duration: 0:10 · Words: 2\n\n[0:00] Привет 🌍",Encoding.UTF8,"text/markdown")};
}));
var aiResult=await new TranscriptAi(new ProviderHttp(ai),"test").GetAsync(id,CancellationToken.None);
Check(aiResult.Text=="Привет 🌍"&&aiResult.TimestampedText=="[0:00] Привет 🌍","Markdown API separates variants");
Check(SpeechEndpoint.ValidateEndpoint("http://127.0.0.1:8000/v1/audio/transcriptions").IsLoopback,"loopback");
try{SpeechEndpoint.ValidateEndpoint("http://example.com/v1/audio/transcriptions");throw new Exception("insecure endpoint accepted");}catch(ProviderException){}
var localUri=LocalUrlProvider.ValidateEndpoint("http://127.0.0.1:8000/transcribe");
using var local=new HttpClient(new Fixture(r=>{
    Check(r.RequestUri==localUri && r.Method==HttpMethod.Post && r.Headers.Authorization==null,"local endpoint");
    using var payload=System.Text.Json.JsonDocument.Parse(r.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
    Check(payload.RootElement.GetProperty("url").GetString()==Video.Url(id),"local canonical URL");
    return new(HttpStatusCode.OK){Content=new StringContent("{\"videoId\":\""+id+"\",\"text\":\"Привет 🌍\",\"language\":\"ru\"}",Encoding.UTF8,"application/json")};
}));
Check((await new LocalUrlProvider(new ProviderHttp(local),localUri,null,null).GetAsync(id,CancellationToken.None)).Text=="Привет 🌍","local URL API");
using var mismatch=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("{\"videoId\":\"jNQXAC9IVRw\",\"text\":\"wrong\"}")}));
try{await new LocalUrlProvider(new ProviderHttp(mismatch),localUri,null,null).GetAsync(id,CancellationToken.None);throw new Exception("wrong video accepted");}catch(ProviderException){}
try{LocalUrlProvider.ValidateEndpoint("http://example.com/transcribe");throw new Exception("insecure local URL accepted");}catch(ProviderException){}
using var limited=new HttpClient(new Fixture(_=>new(HttpStatusCode.TooManyRequests)));
try{await new YtTranscript(new ProviderHttp(limited),"test").GetAsync(id,CancellationToken.None);throw new Exception("quota accepted");}catch(ProviderException){}
async Task Reject(Func<Task> action,Type type)
{
    try{await action();}catch(Exception ex) when(type.IsInstanceOfType(ex)){return;}
    throw new Exception("Expected "+type.Name);
}
using var wrongAi=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("# Transcript: Wrong\nSource video: https://www.youtube.com/watch?v=jNQXAC9IVRw\n[0:00] Wrong")}));
await Reject(()=>new TranscriptAi(new ProviderHttp(wrongAi),"test").GetAsync(id,default),typeof(ProviderException));
using var html=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("<html>login required</html>")}));
await Reject(()=>new TranscriptAi(new ProviderHttp(html),"test").GetAsync(id,default),typeof(ProviderException));
using var redirect=new HttpClient(new Fixture(_=>new(HttpStatusCode.Redirect)));
await Reject(()=>new TranscriptAi(new ProviderHttp(redirect),"test").GetAsync(id,default),typeof(ProviderException));
using var cancelledHttp=new CancellationTokenSource();
cancelledHttp.Cancel();
await Reject(()=>new TranscriptAi(new ProviderHttp(ai),"test").GetAsync(id,cancelledHttp.Token),typeof(OperationCanceledException));
using var speech=new HttpClient(new Fixture(r=>{
    Check(r.Method==HttpMethod.Post&&r.Content is MultipartFormDataContent,"speech multipart");
    var parts=(MultipartFormDataContent)r.Content!;
    Check(parts.Any(x=>x.Headers.ContentDisposition?.Name?.Trim('"')=="file"&&x.Headers.ContentType?.MediaType=="audio/mpeg"),"speech audio MIME");
    return new(HttpStatusCode.OK){Content=new StringContent("{\"text\":\"complete 🌍\"}")};
}));
using var sample=new MemoryStream([1,2,3]);
Check(await new SpeechEndpoint(new ProviderHttp(speech),SpeechEndpoint.ValidateEndpoint("http://127.0.0.1:8000/v1/audio/transcriptions"),"test-model",null).TranscribeAsync(sample,"audio.mp3",default)=="complete 🌍","local speech result");
using var invalidUtf8=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new ByteArrayContent([0xff,0xfe,0xff])}));
await Reject(()=>new TranscriptAi(new ProviderHttp(invalidUtf8),"test").GetAsync(id,default),typeof(ProviderException));
using var tooBig=new HttpClient(new Fixture(_=>{
    var response=new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent([0])};
    response.Content.Headers.ContentLength=ProviderHttp.MaxResponseBytes+1L;return response;
}));
await Reject(()=>new TranscriptAi(new ProviderHttp(tooBig),"test").GetAsync(id,default),typeof(ProviderException));
const string tubeFixture="""{"title":"","videoID":"","userID":0,"durationSeconds":0,"status":"READY","data":{"transcripts":[{"t":"Привет 🌍","s":"0.00","e":"4.80"},{"t":"你好","s":"2.40","e":"7.50"},{"t":"Привет 🌍","s":"4.80","e":"9.50"}]},"progressPercent":0,"preparePercent":0}""";
using var tube=new HttpClient(new Fixture(r=>{
    Check(r.RequestUri?.AbsoluteUri=="https://yt-to-text.com/api/v1/Subtitles"&&r.Method==HttpMethod.Post,"Tube request");
    Check(r.Headers.Authorization==null&&!r.Headers.Contains("Cookie")&&!r.Headers.Contains("Origin"),"Tube no copied credentials or origin");
    Check(r.Headers.UserAgent.ToString()=="FlowLauncher-YouTubeTranscript/"+typeof(TubeTranscript).Assembly.GetName().Version!.ToString(3),"Tube client version follows assembly");
    Check(r.Headers.GetValues("x-app-version").Single()=="1"&&r.Headers.GetValues("x-source").Single()=="tubetranscript","Tube routing headers");
    using var payload=System.Text.Json.JsonDocument.Parse(r.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
    Check(payload.RootElement.EnumerateObject().Count()==1&&payload.RootElement.GetProperty("video_id").GetString()==id,"Tube request body");
    return new(HttpStatusCode.OK){Content=new StringContent(tubeFixture,Encoding.UTF8,"application/json")};
}));
var tubeResult=await new TubeTranscript(new ProviderHttp(tube)).GetAsync(id,default);
Check(tubeResult.Id==id&&tubeResult.Title==null&&tubeResult.Text=="Привет 🌍 你好 Привет 🌍","Tube observed blank metadata, overlap, full Unicode and repetitions");
Check(tubeResult.TimestampedText=="[00:00:00.000] Привет 🌍\n[00:00:02.400] 你好\n[00:00:04.800] Привет 🌍","Tube exact timestamps retained");
foreach(var bad in new[]{
    tubeFixture.Replace("\"videoID\":\"\"","\"videoID\":\"jNQXAC9IVRw\""),
    tubeFixture.Replace("\"READY\"","\"PROCESSING\""),
    tubeFixture.Replace("\"s\":\"2.40\"","\"s\":\"-1\""),
    tubeFixture.Replace("\"e\":\"7.50\"","\"e\":\"0\""),
    tubeFixture.Replace("\"s\":\"4.80\"","\"s\":\"1.0\""),
    tubeFixture.Replace("\"t\":\"你好\"","\"t\":null"),
    "{\"status\":\"READY\",\"data\":{\"transcripts\":[]}}",
    "{\"status\":\"READY\",\"data\":null}",
    "<html>Denied</html>"
})await Reject(()=>Task.Run(()=>TubeTranscript.Parse(id,bad)),typeof(ProviderException));
await Reject(()=>Task.Run(()=>TubeTranscript.Parse(id,tubeFixture,cancelledHttp.Token)),typeof(OperationCanceledException));
using var brokenJson=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("{invalid")}));
await Reject(()=>new YtTranscript(new ProviderHttp(brokenJson),"test").GetAsync(id,default),typeof(ProviderException));
await Reject(()=>new LocalUrlProvider(new ProviderHttp(brokenJson),localUri,null,null).GetAsync(id,default),typeof(ProviderException));
using var blankLanguage=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("{\"videoId\":\""+id+"\",\"text\":\"valid\",\"language\":\" \"}")}));
Check((await new LocalUrlProvider(new ProviderHttp(blankLanguage),localUri,null,null).GetAsync(id,default)).Language=="auto","blank language normalized");
using var silence=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("{\"text\":\"\"}")}));
using var silentAudio=new MemoryStream([1]);
Check(await new SpeechEndpoint(new ProviderHttp(silence),SpeechEndpoint.ValidateEndpoint("http://127.0.0.1:8000/v1/audio/transcriptions"),"test-model",null).TranscribeAsync(silentAudio,"silence.mp3",default)=="","silent audio segment accepted");
using var timedYt=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("{\"success\":true,\"data\":[{\"videoId\":\""+id+"\",\"transcript\":[{\"text\":\"one\",\"offset\":18.0,\"duration\":3.44},{\"text\":\"two\",\"offset\":22.32,\"duration\":3.38}]}]}")}));
var timedYtResult=await new YtTranscript(new ProviderHttp(timedYt),"test").GetAsync(id,default);
Check(timedYtResult.Text=="one\ntwo"&&timedYtResult.TimestampedText=="[00:00:18.000] one\n[00:00:22.320] two","YTTranscript offset seconds");
using var timedLocal=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("{\"videoId\":\""+id+"\",\"text\":\"plain\",\"timestampedText\":\"[0:00] plain\"}")}));
Check((await new LocalUrlProvider(new ProviderHttp(timedLocal),localUri,null,null).GetAsync(id,default)).TimestampedText=="[0:00] plain","optional local timed response");
using var partialTimes=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("{\"success\":true,\"data\":[{\"videoId\":\""+id+"\",\"transcript\":[{\"text\":\"one\",\"offset\":0},{\"text\":\"two\"}]}]}")}));
var partialResult=await new YtTranscript(new ProviderHttp(partialTimes),"test").GetAsync(id,default);
Check(partialResult.Text=="one\ntwo"&&partialResult.TimestampedText==null,"missing timing does not expose incomplete timed transcript");
var variantsDir=Path.Combine(Path.GetTempPath(),"yt-variants-"+Guid.NewGuid().ToString("N"));
try
{
    var variants=new Cache(variantsDir);
    variants.Save(tubeResult);
    Check(variants.ReadSummary(id)?.HasTimestamps==true,"timed capability cached");
    Check(File.ReadAllText(variants.Export(id))==tubeResult.Text&&File.ReadAllText(variants.Export(id,true))==tubeResult.TimestampedText,"distinct exports");
    variants.Save(tubeResult with {TimestampedText=null});
    Check(variants.ReadSummary(id)?.HasTimestamps==false&&!File.Exists(Path.Combine(variantsDir,Cache.FileKey(id)+".timed.txt")),"refresh removes stale timed export");
    await Reject(()=>Task.Run(()=>variants.Export(id,true)),typeof(ProviderException));
    var oldAi=new Transcript(id,"YouTube Transcript AI","ru","# Transcript: Example\nSource video: "+Video.Url(id)+"\n\n[0:00] First\ncontinued\n\n[1:02] Second",DateTimeOffset.UtcNow);
    File.WriteAllText(Path.Combine(variantsDir,Cache.FileKey(id)+".json"),System.Text.Json.JsonSerializer.Serialize(oldAi));
    File.Delete(Path.Combine(variantsDir,Cache.FileKey(id)+".meta.json"));
    Check(variants.Read(id)?.Text=="First\ncontinued\n\nSecond"&&variants.ReadSummary(id)?.HasTimestamps==true,"legacy Markdown recovered without request");
    variants.Export(id,true);variants.Delete(id);
    Check(!File.Exists(Path.Combine(variantsDir,Cache.FileKey(id)+".timed.txt")),"delete removes timed export");
}
finally{if(Directory.Exists(variantsDir))Directory.Delete(variantsDir,true);}

Check(HostedCatalog.All.Count==16&&HostedCatalog.Recommended.Count==10&&HostedCatalog.Recommended[0]=="FreeTranscriptAPI"&&HostedCatalog.All.Distinct().Count()==16,"mobile catalog priority");
Check(!HostedCatalog.ValidChain(new[]{"FreeTranscriptAPI","FreeTranscriptAPI"})&&HostedCatalog.ValidChain(new[]{"YTTranscript.ai"})&&!HostedCatalog.ValidChain(new[]{"Local endpoint"})&&!HostedCatalog.ValidChain(Array.Empty<string>()),"duplicates, empty and local chains rejected; explicit keyed chain allowed");
string url=Video.Url(id);
var samples=new Dictionary<string,string>
{
    ["FreeTranscriptAPI"]="{\"videoId\":\""+id+"\",\"language\":\"ru\",\"transcript\":[{\"text\":\"Привет 🌍\",\"start\":1,\"duration\":2}]}",
    ["CleanTranscript"]="# Example\n# URL: "+url+"\n[0:01] Привет 🌍",
    ["YouTubeTranscript.co"]="{\"metadata\":{\"id\":\""+id+"\"},\"transcript\":[{\"text\":\"Привет 🌍\",\"startMs\":\"1000\",\"endMs\":\"3000\"}]}",
    ["TranscriptNote"]="{\"videoId\":\""+id+"\",\"segments\":[{\"text\":\"Привет 🌍\",\"start\":1}]}",
    ["YouTuTranscript"]="<html><ol><li><a href=\""+url+"&amp;t=1s\">0:01</a><p>Привет 🌍</p></li></ol></html>",
    ["TranscribeYouTube"]="{\"ok\":true,\"videoId\":\""+id+"\",\"selectedLang\":\"ru\",\"transcript\":[{\"text\":\"Привет 🌍\",\"start\":1,\"dur\":2}]}",
    ["YouTubeToTranscription"]="{\"videoId\":\""+id+"\",\"language\":\"ru\",\"cueCount\":1,\"text\":\"Привет 🌍\",\"cues\":[{\"text\":\"Привет 🌍\",\"startMs\":1000,\"durationMs\":2000}]}",
    ["ScribeCue"]="{\"meta\":{\"id\":\""+id+"\"},\"segments\":[{\"t\":\"Привет 🌍\",\"s\":1,\"d\":2}]}",
    ["YTTools.pro"]="{\"success\":true,\"data\":{\"videoId\":\""+id+"\",\"fullText\":\"Привет 🌍\",\"segments\":[{\"text\":\"Привет 🌍\",\"offset\":1,\"duration\":2}]}}",
    ["TranscriptYouTube"]="<html><ol class=\"transcript-list\"><li><a href=\""+url+"&amp;t=1s\">0:01</a><div class=\"line-text\"><p>Привет 🌍</p></div></li></ol></html>",
    ["TubeScribeAI"]="{\"videoId\":\""+id+"\",\"cues\":[{\"text\":\"Привет 🌍\",\"startMs\":1000,\"endMs\":3000}]}",
    ["Chatzam"]="{\"text\":\"Привет 🌍\",\"thumbnail\":\"https://i.ytimg.com/vi/"+id+"/hqdefault.jpg\",\"segments\":[{\"text\":\"Привет 🌍\",\"start\":1,\"dur\":2}]}",
    ["CopyYouTubeTranscript"]="1\n00:00:01,000 --> 00:00:03,000\nПривет 🌍\n",
    ["DataToll"]="{\"extractor\":\"youtube_transcript_intel\",\"charged\":false,\"preview\":true,\"count\":1,\"items\":[{\"video_id\":\""+id+"\",\"video_url\":\""+url+"\",\"is_live\":false,\"segment_count\":1,\"transcript_text\":\"Привет 🌍\",\"segments\":[{\"text\":\"Привет 🌍\",\"start_ms\":1000,\"duration_ms\":2000}]}]}",
    ["YouTube2Text"]="{\"video_id\":\""+id+"\",\"segment_count\":1,\"text\":\"Привет 🌍\",\"segments\":[{\"text\":\"Привет 🌍\",\"start\":1,\"duration\":2}]}"
};
Check(samples.Count==15,"every new adapter covered");
foreach(var (name,body) in samples)
{
    using var fixtureClient=new HttpClient(new Fixture(req=>{
        Check(req.RequestUri!.Scheme=="https"&&req.Headers.Authorization==null&&req.Headers.Accept.Count>0,"keyless request "+name);
        return new(HttpStatusCode.OK){Content=new StringContent(body)};
    }));
    var caption=await new HostedCaptionProvider(new ProviderHttp(fixtureClient),name).GetAsync(id,default);
    Check(caption.Id==id&&caption.Source==name&&caption.Text=="Привет 🌍"&&caption.TimestampedText=="[00:00:01.000] Привет 🌍","fixture "+name);
    await Reject(()=>Task.Run(()=>HostedCaptionProvider.Parse(name,id,"<html>not captions</html>")),typeof(ProviderException));
    if(body.Contains(id))await Reject(()=>Task.Run(()=>HostedCaptionProvider.Parse(name,id,body.Replace(id,"abcdefghijk"))),typeof(ProviderException));
}
await Reject(()=>Task.Run(()=>HostedCaptionProvider.Parse("FreeTranscriptAPI",id,samples["FreeTranscriptAPI"].Replace("\"language\"","\"partial\":true,\"language\""))),typeof(ProviderException));
await Reject(()=>Task.Run(()=>HostedCaptionProvider.Parse("YTTools.pro",id,samples["YTTools.pro"].Replace("\"fullText\":\"Привет 🌍\"","\"fullText\":\"incomplete\""))),typeof(ProviderException));
var noTiming=HostedCaptionProvider.Parse("FreeTranscriptAPI",id,samples["FreeTranscriptAPI"].Replace("\"duration\":2","\"duration\":-2"));
Check(noTiming.Text=="Привет 🌍"&&noTiming.TimestampedText==null,"invalid optional timing is not invented");
var called=new List<string>();
var chain=new ProviderChain(HostedCatalog.Recommended.Take(3).ToArray(),10,name=>new DelegateProvider((video,token)=>{
    called.Add(name);
    if(name=="FreeTranscriptAPI")throw new ProviderException("unavailable");
    return Task.FromResult(new Transcript(video,name,"ru","success",DateTimeOffset.UtcNow));
}));
var chained=await chain.GetAsync(id,default);
Check(chained.Source=="CleanTranscript"&&called.SequenceEqual(new[]{"FreeTranscriptAPI","CleanTranscript"}),"sequential first success");
called.Clear();
using(var cancelChain=new CancellationTokenSource())
{
    var cancellationChain=new ProviderChain(HostedCatalog.Recommended.Take(3).ToArray(),10,name=>new DelegateProvider((video,token)=>{
        called.Add(name);cancelChain.Cancel();token.ThrowIfCancellationRequested();throw new Exception("not reached");
    }));
    await Reject(()=>cancellationChain.GetAsync(id,cancelChain.Token),typeof(OperationCanceledException));
    Check(called.Count==1,"chain cancellation never starts next provider");
}
called.Clear();
var exhausted=new ProviderChain(HostedCatalog.Recommended.Take(2).ToArray(),10,name=>new DelegateProvider((video,token)=>{called.Add(name);throw new ProviderException("missing");}));
await Reject(()=>exhausted.GetAsync(id,default),typeof(ProviderException));
Check(called.Count==2,"each failed provider attempted once");
var requests=0;
using(var rateClient=new HttpClient(new Fixture(_=>{requests++;return new(HttpStatusCode.TooManyRequests){Content=new StringContent("rate limited")};})))
{
    for(int i=0;i<2;i++)await Reject(()=>new HostedCaptionProvider(new ProviderHttp(rateClient),"FreeTranscriptAPI").GetAsync(id,default),typeof(ProviderException));
    Check(requests==1,"cooldown prevents repeated quota requests across provider objects");
}


foreach(var bad in new[]{
    samples["FreeTranscriptAPI"].Replace("\"videoId\":\""+id+"\"","\"videoId\":\"abcdefghijk\",\"videoId\":\""+id+"\""),
    samples["FreeTranscriptAPI"].Replace("\"language\"","\"truncated\":\"true\",\"language\""),
    samples["FreeTranscriptAPI"].Replace("Привет 🌍","\\uD800")
})
    await Reject(()=>Task.Run(()=>HostedCaptionProvider.Parse("FreeTranscriptAPI",id,bad)),typeof(ProviderException));
foreach(var bad in new[]{
    samples["YouTuTranscript"].Replace("href=","data-href="),
    samples["YouTuTranscript"].Replace("<ol>","<script><ol>"),
    samples["YouTuTranscript"].Replace("t=1s","t=1s&amp;t=999s")
})
    await Reject(()=>Task.Run(()=>HostedCaptionProvider.Parse("YouTuTranscript",id,bad)),typeof(ProviderException));
await Reject(()=>Task.Run(()=>HostedCaptionProvider.Parse("TranscriptYouTube",id,samples["TranscriptYouTube"].Replace("transcript-list","not-transcript-list"))),typeof(ProviderException));
var maximal=HostedCaptionProvider.Parse("FreeTranscriptAPI",id,samples["FreeTranscriptAPI"].Replace("Привет 🌍",new string('x',1_000_000)));
Check(maximal.Text.Length==1_000_000&&maximal.TimestampedText==null,"exact maximum plain caption retained without incomplete timing");
var invalidCandidates=new List<string>();
var validatedChain=new ProviderChain(HostedCatalog.Recommended.Take(3).ToArray(),10,name=>new DelegateProvider((video,token)=>{
    invalidCandidates.Add(name);
    return Task.FromResult(new Transcript(video,name,"ru",name=="FreeTranscriptAPI"?"bad\uD800":"valid",DateTimeOffset.UtcNow,TimestampedText:name=="CleanTranscript"?"bad\0timing":null));
}));
Check((await validatedChain.GetAsync(id,default)).Source=="TubeTranscript.com"&&invalidCandidates.Count==3,"invalid plain or timed data falls through before storage");
using(var stopBeforeRequest=new CancellationTokenSource())
{
    var before=new ProviderChain(HostedCatalog.Recommended.Take(2).ToArray(),10,_=>throw new Exception("factory called after cancellation"),_=>stopBeforeRequest.Cancel());
    await Reject(()=>before.GetAsync(id,stopBeforeRequest.Token),typeof(OperationCanceledException));
}
var deadlineCalls=new List<string>();
var deadlineChain=new ProviderChain(HostedCatalog.Recommended.Take(2).ToArray(),10,name=>new DelegateProvider(async(video,token)=>{
    deadlineCalls.Add(name);
    if(name=="FreeTranscriptAPI")await Task.Delay(Timeout.Infinite,token);
    return new Transcript(video,name,"en","after timeout",DateTimeOffset.UtcNow);
}));
Check((await deadlineChain.GetAsync(id,default)).Source=="CleanTranscript"&&deadlineCalls.Count==2,"per-attempt timeout really advances chain");
using var badMarkdown=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("# Transcript: Example\nSource video: "+url+"\n[0:20] First\n[0:01] Second")}));
var markdownResult=await new TranscriptAi(new ProviderHttp(badMarkdown),"test").GetAsync(id,default);
Check(markdownResult.Text=="First\nSecond"&&markdownResult.TimestampedText==null,"out-of-order Markdown does not advertise timestamps");
await Reject(()=>Task.Run(()=>ProviderHttp.RequireKey("clé")),typeof(ProviderException));


Check(HostedCatalog.ChainSources.Count==18&&HostedCatalog.Keyed.All(x=>!HostedCatalog.Recommended.Contains(x)),"keyed sources never default");
var allTen=HostedCatalog.Recommended.ToArray();
var traversed=new List<string>();
int active=0,peak=0;
var tenth=new ProviderChain(allTen,10,name=>new DelegateProvider(async(video,token)=>{
    traversed.Add(name);active++;peak=Math.Max(peak,active);
    try
    {
        await Task.Yield();
        if(name!=allTen[^1])throw new ProviderException("Unavailable");
        return new Transcript(video,name,"ru","Tenth succeeded",DateTimeOffset.UtcNow);
    }
    finally{active--;}
}));
Check((await tenth.GetAsync(id,default)).Source==allTen[^1]&&traversed.SequenceEqual(allTen)&&peak==1,"tenth provider reached; no overlapping calls");
traversed.Clear();
var cachedResult=new Transcript(id,"YouTube Transcript AI","ru","cached text",DateTimeOffset.UtcNow);
var cacheTurns=new List<string>();
var withCache=new ProviderChain(new[]{"FreeTranscriptAPI","Transcript AI","CleanTranscript"},10,name=>new DelegateProvider((video,token)=>{
    traversed.Add(name);throw new ProviderException("Unavailable");
}),cached:(name,video,token)=>{
    cacheTurns.Add(name);
    return HostedCatalog.MatchesSource(name,cachedResult.Source)?cachedResult:null;
});
Check(ReferenceEquals(await withCache.GetAsync(id,default),cachedResult)&&cacheTurns.SequenceEqual(new[]{"FreeTranscriptAPI","Transcript AI"})&&traversed.SequenceEqual(new[]{"FreeTranscriptAPI"}),"cache only at matching provider turn; no call after cached success");
await Reject(()=>new ProviderChain(allTen,10,_=>throw new Exception("network on invalid input")).GetAsync("invalid",default),typeof(ArgumentException));
foreach(var status in new[]{HttpStatusCode.TooManyRequests,HttpStatusCode.OK})
{
    var hits=0;
    using var clientQuota=new HttpClient(new Fixture(req=>{
        hits++;
        Check(req.Version==HttpVersion.Version11&&req.VersionPolicy==HttpVersionPolicy.RequestVersionExact&&req.Headers.ConnectionClose==true,"one explicit hosted HTTP/1.1 request without pooled reuse");
        var response=new HttpResponseMessage(status){Content=new StringContent("{\"ok\":false,\"error\":\"RATE_LIMITED\",\"retryAfter\":\"180\"}")};
        response.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(90));
        return response;
    }));
    var adapter=new HostedCaptionProvider(new ProviderHttp(clientQuota),"TranscribeYouTube");
    try{await adapter.GetAsync(id,default);throw new Exception("quota accepted");}
    catch(ProviderException ex){Check(ex.Reason==ProviderFailure.RateLimited&&ex.RetryAfter?.TotalSeconds==180,"JSON retryAfter and header honored");}
    try{await adapter.GetAsync(id,default);throw new Exception("cooldown ignored");}
    catch(ProviderException ex){Check(ex.Reason==ProviderFailure.RateLimited&&ex.RetryAfter?.TotalSeconds>170,"remaining cooldown exposed");}
    Check(hits==1,"cooldown does not issue another request");
}
using(var resetClient=new HttpClient(new Fixture(_=>{
    var response=new HttpResponseMessage(HttpStatusCode.TooManyRequests){Content=new StringContent("{\"retryAfter\":120}")};
    response.Headers.TryAddWithoutValidation("X-RateLimit-Reset",(DateTimeOffset.UtcNow.ToUnixTimeSeconds()+300).ToString());
    return response;
})))
{
    try{await new HostedCaptionProvider(new ProviderHttp(resetClient),"FreeTranscriptAPI").GetAsync(id,default);throw new Exception("quota accepted");}
    catch(ProviderException ex){Check(ex.RetryAfter?.TotalSeconds>=298,"rate reset wins over shorter JSON hint");}
}
using(var partialSpeech=new HttpClient(new Fixture(_=>new(HttpStatusCode.OK){Content=new StringContent("{\"text\":\"partial\",\"partial\":true}")})))
using(var audio=new MemoryStream(new byte[]{1}))
    await Reject(()=>new SpeechEndpoint(new ProviderHttp(partialSpeech),SpeechEndpoint.ValidateEndpoint("http://127.0.0.1:8000/v1/audio/transcriptions"),"model",null).TranscribeAsync(audio,"audio.mp3",default),typeof(ProviderException));


var contracts=new Dictionary<string,(string Method,string Uri,string? Lang)>
{
    ["FreeTranscriptAPI"]=("GET","https://api.freetranscriptapi.com/v1/transcript?video_url="+id+"&format=json",null),
    ["DataToll"]=("GET","https://datatoll.app/v1/extract/youtube-transcript-intel?video="+id+"&max_videos=1",null),
    ["YouTubeToTranscription"]=("GET","https://youtubetotranscription.com/api/transcript?v="+id,null),
    ["TranscribeYouTube"]=("POST","https://transcribeyoutube.com/api/transcript","auto"),
    ["YouTube2Text"]=("POST","https://youtube2text.diguardia.org/api/transcript","en"),
    ["CleanTranscript"]=("GET","https://cleantranscript.com/transcript/"+id+".txt",null),
    ["TranscriptNote"]=("GET","https://transcriptnote.com/api/transcript?url="+Uri.EscapeDataString(url)+"&lang=",null),
    ["YouTubeTranscript.co"]=("POST","https://yt-transcript-worker.info-3dproductlab.workers.dev/api/transcript",null),
    ["YouTuTranscript"]=("GET","https://yoututranscript.com/transcript/"+id,null),
    ["ScribeCue"]=("GET","https://scribecue.com/api/transcript/?v="+id,null),
    ["Chatzam"]=("POST","https://chatzam.com/api/transcript","en"),
    ["TubeScribeAI"]=("GET","https://tubescribeai.com/api/transcript?v="+id,null),
    ["YTTools.pro"]=("GET","https://yttools.pro/api/youtube/transcript?v="+id,null),
    ["TranscriptYouTube"]=("GET","https://transcriptyoutube.com/watch?v="+id,null),
    ["CopyYouTubeTranscript"]=("GET","https://copyyoutubetranscript.com/transcript/"+id+"/download/srt/",null)
};
Check(contracts.Count==samples.Count,"all new request contracts specified");
foreach(var (name,contract) in contracts)
{
    using var req=HostedCaptionProvider.Request(name,id);
    Check(req.Method.Method==contract.Method&&req.RequestUri!.AbsoluteUri==contract.Uri&&!req.Headers.Contains("Cookie")&&req.Headers.Authorization==null,"exact URI, method and no credentials: "+name);
    if(contract.Method=="POST")
    {
        Check(req.Content?.Headers.ContentType?.MediaType=="application/json","JSON body media type: "+name);
        using var payload=System.Text.Json.JsonDocument.Parse(await req.Content!.ReadAsStringAsync());
        Check(payload.RootElement.GetProperty("url").GetString()==url&&payload.RootElement.EnumerateObject().Count()==(contract.Lang==null?1:2),"canonical body URL: "+name);
        if(contract.Lang!=null)Check(payload.RootElement.GetProperty("lang").GetString()==contract.Lang,"language contract: "+name);
    }
    else Check(req.Content==null,"GET has no body: "+name);
}
traversed.Clear();
var tenFailures=new ProviderChain(allTen,10,name=>new DelegateProvider((video,token)=>{
    traversed.Add(name);throw new ProviderException("Unavailable");
}));
try{await tenFailures.GetAsync(id,default);throw new Exception("ten failures accepted");}
catch(ProviderException ex){Check(traversed.SequenceEqual(allTen)&&allTen.All(name=>ex.Message.Contains(name+": Unavailable")),"ten failures attempted once and reported");}
using(var unavailableClient=new HttpClient(new Fixture(req=>{
    if(req.RequestUri!.Host=="api.freetranscriptapi.com")
    {
        var response=new HttpResponseMessage(HttpStatusCode.ServiceUnavailable){Content=new StringContent("unavailable")};
        response.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
        return response;
    }
    return new(HttpStatusCode.OK){Content=new StringContent(samples["CleanTranscript"])};
})))
{
    var providerHttp=new ProviderHttp(unavailableClient);
    var fallback=new ProviderChain(new[]{"FreeTranscriptAPI","CleanTranscript"},10,name=>new HostedCaptionProvider(providerHttp,name));
    Check((await fallback.GetAsync(id,default)).Source=="CleanTranscript","503 cooldown does not block next source");
}

var cleanupDir=Path.Combine(Path.GetTempPath(),"yt-cleanup-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(cleanupDir);
try
{
    var file=Path.Combine(cleanupDir,"fixture.mp3");
    File.WriteAllText(file,"fixture");
    var cleanupWarnings=new List<string>();
    if(OperatingSystem.IsWindows())
    {
        using var locked=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None);
        await Maintenance.DeleteDirectoryAsync(cleanupDir,(operation,_)=>cleanupWarnings.Add(operation));
        Check(Directory.Exists(cleanupDir)&&cleanupWarnings.SequenceEqual(new[]{"Delete temporary audio directory"}),"locked audio cleanup retries then reports once");
    }
    await Maintenance.DeleteDirectoryAsync(cleanupDir,(operation,_)=>cleanupWarnings.Add(operation));
    Check(!Directory.Exists(cleanupDir),"temporary audio cleanup after unlock");
    await Maintenance.DeleteDirectoryAsync(cleanupDir,(operation,_)=>cleanupWarnings.Add(operation));
}
finally{if(Directory.Exists(cleanupDir))Directory.Delete(cleanupDir,true);}

Console.WriteLine("Core checks passed.");
sealed class Fixture(Func<HttpRequestMessage,HttpResponseMessage> response):HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){token.ThrowIfCancellationRequested();return Task.FromResult(response(request));}
}
sealed class DelegateProvider(Func<string,CancellationToken,Task<Transcript>> fetch):IVideoProvider
{
    public Task<Transcript> GetAsync(string id,CancellationToken token)=>fetch(id,token);
}
