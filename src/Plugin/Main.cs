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
    private readonly Func<string,IVideoProvider>? providerFactory;
    private readonly Func<string,Func<bool>,CancellationToken,bool> writeClipboard=NativeTextClipboard.SetText;
    public Main():this(ProviderHttp.Create()){}
    internal Main(HttpClient client){this.client=client;}
    internal Main(Func<IVideoProvider> provider,Func<string,Func<bool>,CancellationToken,bool>? clipboard=null):this(_=>provider(),clipboard){}
    internal Main(Func<string,IVideoProvider> provider,Func<string,Func<bool>,CancellationToken,bool>? clipboard=null):this(ProviderHttp.Create())
    {
        providerFactory=provider;
        if(clipboard!=null)writeClipboard=clipboard;
    }
    private SettingsStore? store;
    private Settings settings=new();
    private readonly ConcurrentDictionary<string,TranscriptSummary> history=new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string,Job> jobs=new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string,Failure> errors=new(StringComparer.Ordinal);
    private readonly SemaphoreSlim queue=new(1,1);
    private readonly CancellationTokenSource lifetime=new();
    private readonly object gate=new();
    private readonly object settingsGate=new();
    private readonly HashSet<string> pendingDeletes=new(StringComparer.Ordinal);
    private readonly HttpClient client;
    private int disposed;
    private volatile string? startupError;
    private volatile string? settingsError;
    private View? current;
    private sealed record View(Query Query,CancellationToken Token,string? Id);
    private sealed record Failure(string Message);
    private sealed class Job(CancellationTokenSource cancellation)
    {
        public CancellationTokenSource Cancellation {get;}=cancellation;
        public volatile string State="Queued";
        public long StartedAt;
        public string Description
        {
            get
            {
                long started=Volatile.Read(ref StartedAt);
                return started==0?State:State+" · "+Stopwatch.GetElapsedTime(started).ToString(@"hh\:mm\:ss");
            }
        }
        public Task CancellationWork {get;private set;}=Task.CompletedTask;
        private volatile bool cancellationRequested;
        public bool CancellationRequested=>cancellationRequested;
        public bool Finishing {get;set;}
        public void RequestCancellation()
        {
            if(CancellationRequested||Finishing)return;
            cancellationRequested=true;
            State="Cancelling";
            CancellationWork=Cancellation.CancelAsync();
        }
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
                try{settings=store.Load();}catch(Exception ex){Log(ex);settingsError="Settings could not be loaded. Open settings and save them again.";}
                cache=new Cache(Path.Combine(root,"Transcripts"),LogMaintenance);
                foreach(var id in cache.Ids()){lifetime.Token.ThrowIfCancellationRequested();try{if(cache.ReadSummary(id) is {} item)history[id]=item;}catch(Exception ex){Log(ex);errors[id]=new("Invalid saved entry. Delete and retry.");}}
            },lifetime.Token);
        }
        catch(Exception ex){startupError="Could not initialize transcript storage.";Log(ex);}
    }
    public Control CreateSettingPanel()
    {
        var revision=Volatile.Read(ref settings);
        return new SettingsPanel(revision,async value=>{
            var target=store??throw new InvalidOperationException();
            if(cache==null||startupError!=null)throw new InvalidOperationException("Storage is not initialized.");
            await Task.Run(()=>{
                lock(settingsGate)
                {
                    lifetime.Token.ThrowIfCancellationRequested();
                    if(!ReferenceEquals(revision,Volatile.Read(ref settings)))
                        throw new ProviderException("Settings changed in another panel. Reopen settings before saving.");
                    target.Save(value);
                    Volatile.Write(ref settings,value);
                    revision=value;
                    settingsError=null;
                }
            },lifetime.Token);
            Publish();
        });
    }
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
        if(cache==null)return [Row("Plugin unavailable","Local storage is not initialized. Restart Flow Launcher.",100)];
        if(v.Id is {} id)return VideoRows(id);
        var filter=(v.Query.Search??"").Trim();
        var rows=new List<Result>();
        if(settingsError is {} warning)rows.Add(Row("Provider settings unavailable",warning,100));
        if(filter.Length==0)rows.Add(Row("Paste video link from clipboard","Use a copied YouTube URL",120,()=>Paste(v)));
        bool Matches(string id,string? title=null)=>filter.Length==0||id.Contains(filter,StringComparison.OrdinalIgnoreCase)||(title?.Contains(filter,StringComparison.OrdinalIgnoreCase)??false);
        foreach(var pair in jobs.Where(p=>Matches(p.Key)).Take(20))rows.Add(Navigate(v,pair.Key,"Working: "+pair.Key,pair.Value.Description,110));
        foreach(var item in history.Where(x=>Matches(x.Key,x.Value.Title)).OrderByDescending(x=>x.Value.Created).Take(100))rows.Add(Navigate(v,item.Key,item.Value.Title??item.Key,$"{item.Value.Characters:N0} characters · {item.Value.Source} · {item.Value.Language}",90));
        foreach(var pair in errors.Where(p=>!history.ContainsKey(p.Key)&&Matches(p.Key)).Take(20))rows.Add(Navigate(v,pair.Key,"Failed: "+pair.Key,pair.Value.Message,80));
        if(rows.Count==0)rows.Add(Row("No matching transcripts","Paste a YouTube video URL or search saved titles",100));
        return rows;
    }
    private Result Navigate(View view,string id,string title,string sub,int score)=>Row(title,sub,score,()=>{context.API.ChangeQuery(view.Query.ActionKeyword+" "+Video.Url(id),true);return false;});
    private bool Paste(View view)
    {
        if(Volatile.Read(ref disposed)!=0)return false;
        _=Task.Run(async()=>{
            bool IsCurrent()=>ReferenceEquals(view,Volatile.Read(ref current))&&!view.Token.IsCancellationRequested&&Volatile.Read(ref disposed)==0;
            try
            {
                var text=await NativeTextClipboard.RunStaAsync(()=>Clipboard.GetText(TextDataFormat.UnicodeText));
                var parsed=Video.Parse(text);
                if(!IsCurrent())return;
                var dispatcher=Application.Current?.Dispatcher;
                if(dispatcher==null||dispatcher.HasShutdownStarted)return;
                await dispatcher.InvokeAsync(()=>{
                    if(!IsCurrent())return;
                    if(parsed is {} id)context.API.ChangeQuery(view.Query.ActionKeyword+" "+Video.Url(id),true);
                    else Notice("Invalid clipboard","Copy a YouTube link first.",IsCurrent);
                });
            }
            catch(Exception ex){Log(ex);Notice("Clipboard unavailable","Try again.",IsCurrent);}
        });
        return false;
    }
    private List<Result> VideoRows(string id)
    {
        var rows=new List<Result>();var found=history.TryGetValue(id,out var item);
        if(found)
        {
            var detail=$"{item!.Title??id} · {item.Characters:N0} characters · {item.Source} · {item.Language}";
            rows.Add(Row(item.HasTimestamps?"Copy transcript without timestamps":"Copy full transcript",detail,150,()=>Copy(id,false)));
            if(item.HasTimestamps)rows.Add(Row("Copy transcript with timestamps",detail,149,()=>Copy(id,true)));
            rows.Add(Row(item.HasTimestamps?"Open transcript without timestamps":"Open transcript file","Open in the configured viewer",145,()=>Open(id,false)));
            if(item.HasTimestamps)rows.Add(Row("Open transcript with timestamps","Open in the configured viewer",144,()=>Open(id,true)));
        }
        if(jobs.TryGetValue(id,out var job))
        {
            rows.Add(Row("Transcription in progress",job.Description,140));
            rows.Add(Row("Cancel transcription","Keep the previous saved result",100,()=>CancelJob(id,job)));return rows;
        }
        if(errors.TryGetValue(id,out var error))rows.Add(Row("Last attempt failed",error.Message,125));
        var cfg=Volatile.Read(ref settings);
        if(settingsError is {} warning)rows.Add(Row("Provider settings unavailable",warning,110));
        else rows.Add(Row(found?"Retranscribe video":"Get transcript",(cfg.ChainEnabled?$"Provider chain ({cfg.Chain.Length} attempts)":cfg.Provider)+" · Explicit request",110,()=>Start(id,cfg,item,error)));
        if(found&&cfg.ChainEnabled&&settingsError==null)rows.Add(Row("Use configured chain","Reuse matching saved transcript only at its provider turn",105,()=>Start(id,cfg,item,error,false)));
        if(error!=null&&cfg.ChainEnabled&&settingsError==null)rows.Add(Row("Edit provider chain","Open Flow Launcher settings → Plugins → YouTube Transcript",105,()=>{context.API.OpenSettingDialog();return false;}));
        if(found||error!=null)rows.Add(Row(found?"Delete cached transcript":"Clear failed attempt",found?"Remove the local result":"Remove the failed entry and any invalid local record",50,()=>Delete(id,item,error)));
        return rows;
    }
    private bool CancelJob(string id,Job expected)
    {
        lock(gate)
        {
            if(jobs.TryGetValue(id,out var active)&&ReferenceEquals(active,expected))active.RequestCancellation();
        }
        Publish();
        return false;
    }
    private IVideoProvider Provider(Settings cfg,Action<string> progress)
    {
        if(providerFactory!=null)return providerFactory(cfg.Provider);
        var http=new ProviderHttp(client);
        string Key(string value)
        {
            try{return SettingsStore.Unprotect(value);}
            catch(Exception ex) when(ex is System.Security.Cryptography.CryptographicException or FormatException)
            {throw new ProviderException("Stored API key could not be decrypted. Replace it in provider settings.");}
        }
        return cfg.Provider switch{
            "Transcript AI"=>new TranscriptAi(http,Key(cfg.TranscriptAiKey)),
            "YTTranscript.ai"=>new YtTranscript(http,Key(cfg.YtTranscriptKey)),
            "TubeTranscript.com"=>new TubeTranscript(http),
            "Local endpoint" when cfg.LocalMode=="URL-to-text"=>new LocalUrlProvider(http,LocalUrlProvider.ValidateEndpoint(cfg.LocalEndpoint),Key(cfg.LocalKey),cfg.LocalModel),
            "Local endpoint" when cfg.LocalMode=="OpenAI audio"=>new AudioVideoProvider(new SpeechEndpoint(http,SpeechEndpoint.ValidateEndpoint(cfg.LocalEndpoint),cfg.LocalModel,Key(cfg.LocalKey)),cfg.Extractor,cfg.Ffmpeg,"Local speech endpoint",progress,LogMaintenance),
            _ when HostedCatalog.IsHosted(cfg.Provider)=>new HostedCaptionProvider(http,cfg.Provider),
            _=>throw new ProviderException("Select a supported provider in settings.")
        };
    }
    private bool Start(string id,Settings cfg,TranscriptSummary? expected,Failure? expectedError,bool refresh=true)
    {
        lock(gate)
        {
            if(disposed!=0||cache==null||startupError!=null||settingsError!=null||jobs.ContainsKey(id)||pendingDeletes.Contains(id)||!ReferenceEquals(cfg,Volatile.Read(ref settings)))return false;
            if(!ReferenceEquals(history.TryGetValue(id,out var actual)?actual:null,expected)||
               !ReferenceEquals(errors.TryGetValue(id,out var failure)?failure:null,expectedError))return false;
            if(jobs.Count>=20){Notice("Queue full","Cancel or finish a job first.");return false;}
            var job=new Job(new CancellationTokenSource());jobs[id]=job;errors.TryRemove(id,out _);_ = Task.Run(()=>Work(id,cfg,job,refresh));
        }
        Publish();return false;
    }
    private async Task Work(string id,Settings cfg,Job job,bool refresh)
    {
        var token=job.Cancellation.Token;bool entered=false;bool ready=false;
        using var progressLifetime=CancellationTokenSource.CreateLinkedTokenSource(token);
        Task ticker=Task.CompletedTask;
        try
        {
            await queue.WaitAsync(token);entered=true;token.ThrowIfCancellationRequested();
            Volatile.Write(ref job.StartedAt,Stopwatch.GetTimestamp());
            ticker=RefreshElapsedAsync(id,progressLifetime.Token);
            void Progress(string state){lock(gate){if(job.CancellationRequested||job.Finishing)return;job.State=state;}Publish();}
            var useChain=cfg.ChainEnabled;
            if(!useChain)job.Cancellation.CancelAfter(cfg.Provider=="Local endpoint"?TimeSpan.FromHours(2):HostedCatalog.IsHosted(cfg.Provider)?TimeSpan.FromSeconds(cfg.EffectiveSingleTimeout):TimeSpan.FromMinutes(2));
            Progress(useChain?"Starting provider chain":"Requesting "+cfg.Provider);
            Transcript? reused=null;
            Transcript? Cached(string name,string video,CancellationToken attempt)
            {
                if(refresh||!history.TryGetValue(video,out var summary)||!HostedCatalog.MatchesSource(name,summary.Source))return null;
                attempt.ThrowIfCancellationRequested();
                try
                {
                    var existing=cache!.Read(video);
                    if(existing!=null&&HostedCatalog.MatchesSource(name,existing.Source)){Progress("Using cached "+name);return reused=existing;}
                }
                catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException){LogMaintenance("Read matching cached transcript",ex);}
                return null;
            }
            var provider=useChain?new ProviderChain(cfg.Chain,cfg.AttemptTimeoutSeconds,name=>Provider(cfg with {Provider=name},Progress),Progress,Cached):Provider(cfg,Progress);
            var transcript=await provider.GetAsync(id,token);
            token.ThrowIfCancellationRequested();
            if(transcript?.Id!=id)throw new ProviderException("Provider returned a different video.");
            if(!Cache.IsValidTranscript(transcript))throw new ProviderException("Provider returned invalid or incomplete transcript data.");
            if(!ReferenceEquals(reused,transcript))cache!.Save(transcript!,token);
            lock(gate){history[id]=Cache.Describe(transcript!);errors.TryRemove(id,out _);}
            ready=true;
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){errors[id]=new(job.CancellationRequested?"Cancelled. You can retry.":"Timed out. You can retry.");}
        catch(Exception ex){errors[id]=new(ex is ProviderException?ex.Message:"Could not complete transcription. Check settings, connectivity and storage.");Log(ex);}
        finally
        {
            progressLifetime.Cancel();
            await ticker;
            Task cancellationWork;
            lock(gate){job.Finishing=true;cancellationWork=job.CancellationWork;}
            try{await cancellationWork;}
            catch(Exception ex){Log(ex);}
            finally
            {
                lock(gate){jobs.TryRemove(id,out _);}
                job.Cancellation.Dispose();
                if(entered)queue.Release();
                Publish();
                if(ready)Notice("Transcript ready","Open yt to copy the saved result.");
            }
        }
    }
    private async Task RefreshElapsedAsync(string id,CancellationToken token)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while(await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                var view=Volatile.Read(ref current);
                if(view!=null&&(view.Id==null||view.Id==id))Publish();
            }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){}
    }
    private long copySerial;
    private readonly SemaphoreSlim copyGate=new(1,1);
    private bool Copy(string id,bool timestamps)
    {
        if(Volatile.Read(ref disposed)!=0)return false;
        var serial=Interlocked.Increment(ref copySerial);
        bool IsCurrent()=>serial==Volatile.Read(ref copySerial)&&Volatile.Read(ref disposed)==0;
        _=Task.Run(async()=>{
            bool entered=false;
            try
            {
                await copyGate.WaitAsync(lifetime.Token);
                entered=true;
                if(!IsCurrent())return;
                var text=ReadSaved(id).SelectText(timestamps);
                if(!IsCurrent())return;
                var copied=await NativeTextClipboard.RunStaAsync(()=>writeClipboard(text,IsCurrent,lifetime.Token));
                if(copied&&IsCurrent())Notice("Transcript copied",$"{text.Length:N0} characters copied in full.",IsCurrent);
            }
            catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
            catch(System.Runtime.InteropServices.COMException ex) when(ex.HResult==NativeTextClipboard.CantOpen)
            {
                if(IsCurrent())Notice("Clipboard busy","Another application is using the clipboard. Try again.",IsCurrent);
            }
            catch(Exception ex)
            {
                Log(ex);
                if(IsCurrent())Notice("Copy failed","Check the saved entry or try copying again.",IsCurrent);
            }
            finally{if(entered)copyGate.Release();}
        });return false;
    }
    private async Task<bool> CopyFromViewer(string text,CancellationToken token)
    {
        var serial=Interlocked.Increment(ref copySerial);
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token);
        bool IsCurrent()=>serial==Volatile.Read(ref copySerial)&&Volatile.Read(ref disposed)==0&&!linked.IsCancellationRequested;
        await copyGate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            if(!IsCurrent())return false;
            return await NativeTextClipboard.RunStaAsync(()=>writeClipboard(text,IsCurrent,linked.Token)).ConfigureAwait(false);
        }
        finally{copyGate.Release();}
    }
    private Transcript ReadSaved(string id)
    {
        history.TryGetValue(id,out var expected);
        try{return cache!.Read(id)??throw new FileNotFoundException("Saved transcript missing.");}
        catch(Exception ex) when(ex is FileNotFoundException or InvalidDataException or System.Text.Json.JsonException)
        {
            MarkInvalid(id,expected);
            throw;
        }
    }
    private void MarkInvalid(string id,TranscriptSummary? expected)
    {
        lock(gate)
        {
            if(expected!=null&&history.TryGetValue(id,out var actual)&&ReferenceEquals(actual,expected))
            {
                history.TryRemove(id,out _);
                errors[id]=new("Saved entry missing or invalid. Get the transcript again.");
            }
        }
        Publish();
    }
    private async Task<Transcript> ReadSavedForOpenAsync(string id,CancellationToken token)
    {
        // Atomic cache publication already guarantees complete records; retry only actual
        // Windows file-sharing/lock contention, never invalid or missing transcripts.
        for(int attempt=0;;attempt++)
        {
            token.ThrowIfCancellationRequested();
            try{return ReadSaved(id);}
            catch(IOException ex) when(attempt<5&&(ex.HResult&0xFFFF) is 32 or 33)
            {await Task.Delay(100,token).ConfigureAwait(false);}
        }
    }
    private bool Open(string id,bool timestamps)
    {
        if(Volatile.Read(ref disposed)!=0)return false;
        _=Task.Run(async()=>{
            try
            {
                var cfg=Volatile.Read(ref settings);
                var token=lifetime.Token;
                var item=await ReadSavedForOpenAsync(id,token);
                var text=item.SelectText(timestamps);
                await EditorLaunch.OpenAsync(cfg,async()=>{
                    var app=Application.Current;
                    var dispatcher=app?.Dispatcher;
                    bool dark=false;
                    if(app!=null&&dispatcher!=null&&!dispatcher.HasShutdownStarted)
                        dark=await dispatcher.InvokeAsync(()=>ThemeSupport.IsDark(app.TryFindResource("Color02B") as System.Windows.Media.Brush,
                            app.TryFindResource("Color05B") as System.Windows.Media.Brush));
                    token.ThrowIfCancellationRequested();
                    await TranscriptWindow.ShowIndependentAsync(item.Title??id,text,timestamps,dark,CopyFromViewer,token);
                },()=>{
                    var path=cache!.Export(id,timestamps);
                    token.ThrowIfCancellationRequested();
                    using var process=Process.Start(EditorLaunch.Create(cfg,path));
                },ex=>{
                    Log(ex);Notice("Using built-in viewer","The selected external editor could not open the transcript.");
                },token);
            }
            catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
            catch(Exception ex){Log(ex);Notice("Open failed",ex is ProviderException?ex.Message:$"Could not open transcript ({ex.GetType().Name}, 0x{ex.HResult:X8}). See Flow Launcher log.");}
        });return false;
    }
    private bool Delete(string id,TranscriptSummary? expected,Failure? expectedError)
    {
        lock(gate)
        {
            if(jobs.ContainsKey(id)||disposed!=0||!ReferenceEquals(history.TryGetValue(id,out var actual)?actual:null,expected)||
               !ReferenceEquals(errors.TryGetValue(id,out var failure)?failure:null,expectedError)||!pendingDeletes.Add(id))return false;
        }
        Interlocked.Increment(ref copySerial);
        _=Task.Run(()=>{
            try{cache!.Delete(id);history.TryRemove(id,out _);errors.TryRemove(id,out _);}
            catch(Exception ex){Log(ex);Notice("Delete failed","Check local storage permissions.");}
            finally{lock(gate)pendingDeletes.Remove(id);Publish();}
        });return false;
    }
    private void Publish()
    {
        var v=Volatile.Read(ref current);if(v==null||v.Token.IsCancellationRequested||Volatile.Read(ref disposed)!=0)return;
        try
        {
            var dispatcher=Application.Current?.Dispatcher;
            if(dispatcher==null||dispatcher.HasShutdownStarted)return;
            _=dispatcher.InvokeAsync(()=>{
                try{if(ReferenceEquals(v,Volatile.Read(ref current))&&!v.Token.IsCancellationRequested&&Volatile.Read(ref disposed)==0)
                    ResultsUpdated?.Invoke(this,new ResultUpdatedEventArgs{Query=v.Query,Token=v.Token,Results=Build(v)});}
                catch(Exception ex){Log(ex);}
            });
        }
        catch(Exception ex){Log(ex);}
    }
    private void Notice(string title,string detail,Func<bool>? isCurrent=null)
    {
        if(Volatile.Read(ref disposed)!=0)return;
        try{var dispatcher=Application.Current?.Dispatcher;if(dispatcher!=null&&!dispatcher.HasShutdownStarted)
            _=dispatcher.InvokeAsync(()=>{try{if(Volatile.Read(ref disposed)==0&&(isCurrent?.Invoke()??true))context.API.ShowMsg(title,detail);}catch(Exception ex){Log(ex);}});}
        catch(Exception ex){Log(ex);}
    }
    private void LogMaintenance(string operation,Exception ex){var detail=$"{operation}: {ex.GetType().Name} (0x{ex.HResult:X8})";try{context.API.LogWarn(nameof(Main),detail);}catch(Exception){Trace.TraceWarning(detail);}}
    private void Log(Exception ex){var detail=$"{ex.GetType().Name} (0x{ex.HResult:X8})";try{context.API.LogWarn(nameof(Main),detail);}catch(Exception){Trace.TraceWarning(detail);}}
    public void Dispose()
    {
        lock(gate)
        {
            if(Interlocked.Exchange(ref disposed,1)!=0)return;
            Volatile.Write(ref current,null);
            foreach(var job in jobs.Values)job.RequestCancellation();
        }
        lifetime.Cancel();
        client.Dispose();
    }
}