using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using YouTubeTranscript.Core;

namespace Flow.Launcher.Plugin.YouTubeTranscript;
public sealed class Main : IAsyncPlugin,IResultUpdated,ISettingProvider,IDisposable
{
    private const string Icon="Images/icon.png";
    private PluginInitContext context=null!;
    private Cache? cache;
    private SettingsStore? store;
    private Settings settings=new();
    private readonly ConcurrentDictionary<string,Summary> history=new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string,Job> jobs=new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string,string> errors=new(StringComparer.Ordinal);
    private readonly SemaphoreSlim queue=new(1,1);
    private readonly CancellationTokenSource lifetime=new();
    private readonly object gate=new();
    private readonly HashSet<string> pendingDeletes=new(StringComparer.Ordinal);
    private readonly HttpClient client=ProviderHttp.Create();
    private int disposed;
    private string? startupError;
    private View? current;
    private sealed record Summary(string Source,int Characters,DateTimeOffset Created,string? Title);
    private sealed record View(Query Query,CancellationToken Token,string? Id);
    private sealed class Job(CancellationTokenSource cancellation)
    {
        public CancellationTokenSource Cancellation {get;}=cancellation;
        public volatile string State="Queued";
    }
    public event ResultUpdatedEventHandler? ResultsUpdated;
    public async Task InitAsync(PluginInitContext ctx)
    {
        context=ctx;
        try
        {
            await Task.Run(()=>{
                var root=ctx.CurrentPluginMetadata.PluginSettingsDirectoryPath;
                if(string.IsNullOrWhiteSpace(root))throw new InvalidOperationException();
                store=new SettingsStore(Path.Combine(root,"Settings.json"));
                try{settings=store.Load();}catch(Exception ex){Log(ex);startupError="Settings could not be loaded. Open settings and save them again.";}
                cache=new Cache(Path.Combine(root,"Transcripts"));
                foreach(var id in cache.Ids()){try{if(cache.Read(id) is {} item)history[id]=Describe(item);}catch(Exception ex){Log(ex);errors[id]="Invalid saved entry. Delete and retry.";}}
            },lifetime.Token);
        }
        catch(Exception ex){startupError="Could not initialize transcript storage.";Log(ex);}
    }
    public Control CreateSettingPanel()=>new SettingsPanel(Volatile.Read(ref settings),async value=>{
        var target=store??throw new InvalidOperationException();
        await Task.Run(()=>target.Save(value),lifetime.Token);Volatile.Write(ref settings,value);startupError=null;Publish();
    });
    private static Summary Describe(Transcript t)=>new(t.Source,t.Text.Length,t.Created,t.Title);
    public Task<List<Result>> QueryAsync(Query query,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(Volatile.Read(ref disposed)!=0||string.IsNullOrWhiteSpace(query.ActionKeyword)||query.ActionKeyword=="*"){Volatile.Write(ref current,null);return Task.FromResult(new List<Result>());}
        var v=new View(query,token,Video.Parse(query.Search??""));Volatile.Write(ref current,v);return Task.FromResult(Build(v));
    }
    private static Result Row(string title,string sub,int score,Func<bool>? action=null)=>new(){Title=title,SubTitle=sub,IcoPath=Icon,Score=score,Action=action==null?null:_=>action()};
    private List<Result> Build(View v)
    {
        if(startupError!=null)return [Row("Plugin unavailable",startupError,100)];
        if(v.Id is {} id)return VideoRows(id);
        if(!string.IsNullOrWhiteSpace(v.Query.Search))return [Row("Enter a YouTube video URL","Watch, Shorts, youtu.be or an 11-character video ID",100)];
        var rows=new List<Result>{Row("Paste video link from clipboard","Use a copied YouTube URL",120,()=>Paste(v.Query.ActionKeyword))};
        foreach(var pair in jobs.Take(20))rows.Add(Navigate(v,pair.Key,"Working: "+pair.Key,pair.Value.State,110));
        foreach(var item in history.OrderByDescending(x=>x.Value.Created).Take(100))rows.Add(Navigate(v,item.Key,item.Value.Title??item.Key,$"{item.Value.Characters:N0} characters · {item.Value.Source}",90));
        foreach(var pair in errors.Where(p=>!history.ContainsKey(p.Key)).Take(20))rows.Add(Navigate(v,pair.Key,"Failed: "+pair.Key,pair.Value,80));
        return rows;
    }
    private Result Navigate(View view,string id,string title,string sub,int score)=>Row(title,sub,score,()=>{context.API.ChangeQuery(view.Query.ActionKeyword+" "+Video.Url(id),true);return false;});
    private bool Paste(string keyword)
    {
        try{var text=Application.Current.Dispatcher.Invoke(()=>Clipboard.ContainsText()?Clipboard.GetText():"");if(Video.Parse(text) is {} id)context.API.ChangeQuery(keyword+" "+Video.Url(id),true);else Notice("Invalid clipboard","Copy a YouTube link first.");}
        catch(Exception ex){Log(ex);Notice("Clipboard unavailable","Try again.");}return false;
    }
    private List<Result> VideoRows(string id)
    {
        var rows=new List<Result>();var found=history.TryGetValue(id,out var item);
        if(found)rows.Add(Row("Copy full transcript",$"{item!.Title??id} · {item.Characters:N0} characters · {item.Source} · Cached",150,()=>Copy(id)));
        if(jobs.TryGetValue(id,out var job))
        {
            rows.Add(Row("Transcription in progress",job.State,140));
            rows.Add(Row("Cancel transcription","Keep the previous saved result",100,()=>{lock(gate){if(jobs.TryGetValue(id,out var active)&&ReferenceEquals(active,job))active.Cancellation.Cancel();}return false;}));return rows;
        }
        if(errors.TryGetValue(id,out var error))rows.Add(Row("Last attempt failed",error,125));
        var cfg=Volatile.Read(ref settings);
        rows.Add(Row(found?"Retranscribe video":"Get transcript",cfg.Provider+" · Explicit request",110,()=>Start(id,cfg)));
        if(found)rows.Add(Row("Open transcript file","Open a local UTF-8 text file",80,()=>Open(id)));
        if(found||error!=null)rows.Add(Row("Delete cached transcript","Remove the local result",50,()=>Delete(id)));
        return rows;
    }
    private IVideoProvider Provider(Settings cfg,Action<string> progress)
    {
        var http=new ProviderHttp(client);
        string Key(string value)=>SettingsStore.Unprotect(value);
        return cfg.Provider switch{
            "Transcript AI"=>new TranscriptAi(http,Key(cfg.TranscriptAiKey)),
            "TranscriptAPI"=>new TranscriptApi(http,Key(cfg.TranscriptApiKey)),
            "Supadata captions"=>new Supadata(http,Key(cfg.SupadataKey)),
            "Supadata speech"=>new Supadata(http,Key(cfg.SupadataKey),true),
            "Groq"=>new AudioVideoProvider(new SpeechEndpoint(http,new Uri("https://api.groq.com/openai/v1/audio/transcriptions"),"whisper-large-v3-turbo",ProviderHttp.RequireKey(Key(cfg.GroqKey))),cfg.Extractor,cfg.Ffmpeg,"Groq Whisper",progress),
            "Local endpoint"=>new AudioVideoProvider(new SpeechEndpoint(http,SpeechEndpoint.ValidateEndpoint(cfg.LocalEndpoint),cfg.LocalModel,Key(cfg.LocalKey)),cfg.Extractor,cfg.Ffmpeg,"Local speech endpoint",progress),
            _=>throw new ProviderException("Select a supported provider in settings.")
        };
    }
    private bool Start(string id,Settings cfg)
    {
        lock(gate)
        {
            if(disposed!=0||cache==null||jobs.ContainsKey(id)||pendingDeletes.Contains(id))return false;
            if(jobs.Count>=20){Notice("Queue full","Cancel or finish a job first.");return false;}
            var job=new Job(CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token));jobs[id]=job;errors.TryRemove(id,out _);_ = Task.Run(()=>Work(id,cfg,job));
        }
        Publish();return false;
    }
    private async Task Work(string id,Settings cfg,Job job)
    {
        var token=job.Cancellation.Token;bool entered=false;bool ready=false;
        try
        {
            await queue.WaitAsync(token);entered=true;job.Cancellation.CancelAfter(TimeSpan.FromHours(2));
            job.State="Requesting "+cfg.Provider;Publish();
            var transcript=await Provider(cfg,s=>{job.State=s;Publish();}).GetAsync(id,token);
            token.ThrowIfCancellationRequested();
            cache!.Save(transcript,token);history[id]=Describe(transcript);ready=true;
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){errors[id]="Cancelled or timed out. You can retry.";}
        catch(Exception ex){errors[id]=ex is ProviderException?ex.Message:"Could not complete transcription. Check settings, connectivity and storage.";Log(ex);}
        finally
        {
            lock(gate){jobs.TryRemove(id,out _);job.Cancellation.Dispose();}
            if(entered)queue.Release();Publish();if(ready)Notice("Transcript ready","Open yt to copy the saved result.");
        }
    }
    private bool Copy(string id)
    {
        _=Task.Run(async()=>{
            try
            {
                var text=cache!.Read(id)?.Text??throw new InvalidOperationException();
                for(int attempt=0;;attempt++)
                {
                    lifetime.Token.ThrowIfCancellationRequested();
                    try{await Application.Current.Dispatcher.InvokeAsync(()=>Clipboard.SetText(text,TextDataFormat.UnicodeText));break;}
                    catch(System.Runtime.InteropServices.ExternalException) when(attempt<5){await Task.Delay(100*(attempt+1),lifetime.Token);}
                }
                Notice("Transcript copied",$"{text.Length:N0} characters copied in full.");
            }
            catch(OperationCanceledException){}catch(Exception ex){Log(ex);Notice("Copy failed","The saved transcript remains available.");}
        });return false;
    }
    private bool Open(string id)
    {
        _=Task.Run(()=>{
            try{var path=cache!.Export(id);using var process=Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
            catch(Exception ex){Log(ex);Notice("Open failed","The saved transcript remains available.");}
        });return false;
    }
    private bool Delete(string id)
    {
        lock(gate){if(jobs.ContainsKey(id)||disposed!=0||!pendingDeletes.Add(id))return false;}
        _=Task.Run(()=>{
            try{cache!.Delete(id);history.TryRemove(id,out _);errors.TryRemove(id,out _);}
            catch(Exception ex){Log(ex);Notice("Delete failed","Check local storage permissions.");}
            finally{lock(gate)pendingDeletes.Remove(id);Publish();}
        });return false;
    }
    private void Publish()
    {
        var v=Volatile.Read(ref current);if(v==null||v.Token.IsCancellationRequested||Volatile.Read(ref disposed)!=0)return;
        try{var rows=Build(v);if(ReferenceEquals(v,Volatile.Read(ref current))&&!v.Token.IsCancellationRequested)ResultsUpdated?.Invoke(this,new ResultUpdatedEventArgs{Query=v.Query,Token=v.Token,Results=rows});}catch(Exception ex){Log(ex);}
    }
    private void Notice(string title,string detail){if(Volatile.Read(ref disposed)!=0)return;try{context.API.ShowMsg(title,detail);}catch(Exception ex){Log(ex);}}
    private void Log(Exception ex){try{context.API.LogWarn(nameof(Main),ex.GetType().Name);}catch(Exception){Trace.TraceWarning(ex.GetType().Name);}}
    public void Dispose(){lock(gate){if(Interlocked.Exchange(ref disposed,1)!=0)return;Volatile.Write(ref current,null);lifetime.Cancel();client.Dispose();}}
}