using System.Net;
using System.Text;
using YouTubeTranscript.Core;
const string id="dQw4w9WgXcQ";
void Check(bool value,string label){if(!value)throw new Exception(label);}
Check(Video.Parse("https://youtu.be/"+id+"?t=10")==id,"short");
Check(Video.Parse("https://www.youtube.com/shorts/"+id)==id,"shorts");
Check(Video.Parse("https://youtube.com.evil.example/watch?v="+id)==null,"spoofed host");
Check(Video.Parse("https://youtube.com/watch?v="+id+"&v="+id)==null,"duplicate v");
Check(Video.Parse("https://youtube.com:444/watch?v="+id)==null,"port");
var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
try{
    var cache=new Cache(dir);var longText=string.Concat(Enumerable.Repeat("Привет 🌍 中文\n",300000));
    cache.Save(new(id,"test","ru",longText,DateTimeOffset.UtcNow));
    Check(cache.Read(id)?.Text==longText,"full Unicode roundtrip");
    Check(File.ReadAllText(cache.Export(id))==longText,"full Unicode export");
    try{cache.Save(new(id,"test","ru","",DateTimeOffset.UtcNow));throw new Exception("accepted empty");}catch(InvalidDataException){}
    Check(cache.Read(id)?.Text==longText,"previous result preserved");
    using(var cancelled=new CancellationTokenSource()){
        cancelled.Cancel();
        try{cache.Save(new(id,"test","ru","replacement",DateTimeOffset.UtcNow),cancelled.Token);throw new Exception("cancelled save accepted");}catch(OperationCanceledException){}
    }
    Check(cache.Read(id)?.Text==longText,"cancel preserves result");
    cache.Delete(id);Check(cache.Read(id)==null && !File.Exists(Path.Combine(dir,id+".txt")),"delete");
}finally{Directory.Delete(dir,true);}
using var client=new HttpClient(new Fixture((r)=>{
    Check(r.Headers.Authorization?.Parameter=="test","header auth");
    Check(r.RequestUri?.Host=="transcriptapi.com","fixed host");
    return new(HttpStatusCode.OK){Content=new StringContent("{\"transcript\":\"Привет 🌍\",\"language\":\"ru\"}",Encoding.UTF8,"application/json")};
}));
var result=await new TranscriptApi(new ProviderHttp(client),"test").GetAsync(id,CancellationToken.None);
Check(result.Text=="Привет 🌍","API Unicode");
Check(SpeechEndpoint.ValidateEndpoint("http://127.0.0.1:8000/v1/audio/transcriptions").IsLoopback,"loopback");
try{SpeechEndpoint.ValidateEndpoint("http://example.com/v1/audio/transcriptions");throw new Exception("insecure endpoint accepted");}catch(ProviderException){}
using var limited=new HttpClient(new Fixture(_=>new(HttpStatusCode.TooManyRequests)));
try{await new TranscriptApi(new ProviderHttp(limited),"test").GetAsync(id,CancellationToken.None);throw new Exception("quota accepted");}catch(ProviderException){}
Console.WriteLine("Core checks passed.");
sealed class Fixture(Func<HttpRequestMessage,HttpResponseMessage> response):HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){token.ThrowIfCancellationRequested();return Task.FromResult(response(request));}
}