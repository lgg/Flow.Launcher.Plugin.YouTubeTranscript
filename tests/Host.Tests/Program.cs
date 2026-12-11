using System.Net;
using System.Net.Http;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.YouTubeTranscript;
using YouTubeTranscript.Core;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        int exit=0;
        app.Dispatcher.BeginInvoke(new Action(async()=>{
            try{await Run();Console.WriteLine("Host checks passed.");}
            catch(Exception ex){Console.Error.WriteLine(ex);exit=1;}
            finally{app.Shutdown();}
        }));
        app.Run();
        Environment.ExitCode=exit;
    }
    private static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    private static Query Q(string search)
    {
        var q=new Query{ActionKeyword="yt",SearchTerms=search.Split(' ')};
        typeof(Query).GetProperty(nameof(Query.Search))!.SetValue(q,search);
        typeof(Query).GetProperty(nameof(Query.OriginalQuery))!.SetValue(q,"yt "+search);
        return q;
    }
    private static async Task Until(Func<Task<bool>> condition)
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while(!await condition())await Task.Delay(20,deadline.Token);
    }
    private static async Task Run()
    {
        await ClipboardChecks.Run();
        await ThemeChecks.Run();
        var dir=Path.Combine(Path.GetTempPath(),"yt-host-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        const string id="dQw4w9WgXcQ";
        var api=DispatchProxy.Create<IPublicAPI,FakeFlow>();
        var metadata=new PluginMetadata{ID="89d04b9f-6a67-4b13-bbca-87671394ed58",Name="YouTube Transcript",Version=typeof(Main).Assembly.GetName().Version!.ToString(3)};
        typeof(PluginMetadata).GetProperty(nameof(PluginMetadata.PluginSettingsDirectoryPath))!.SetValue(metadata,dir);
        var ctx=new PluginInitContext(metadata,api);
        var provider=new FixtureProvider();
        try
        {
            var store=new SettingsStore(Path.Combine(dir,"Settings.json"));
            Check(store.Load().Provider=="FreeTranscriptAPI"&&!store.Load().ChainEnabled&&store.Load().Chain.SequenceEqual(HostedCatalog.Recommended)&&store.Load().ViewerMode=="Built-in","keyless and built-in fresh-install defaults");
            File.WriteAllText(Path.Combine(dir,"Settings.json"),"{\"Provider\":\"Transcript AI\",\"ViewerMode\":null,\"EditorPath\":null}");
            Check(store.Load().ViewerMode=="Built-in"&&store.Load().Provider=="Transcript AI"&&store.Load().EditorPath=="","missing viewer settings preserve provider");
            File.WriteAllText(Path.Combine(dir,"Settings.json"),"{\"ViewerMode\":\"obsolete\"}");
            Check(store.Load().ViewerMode=="Built-in","unknown old viewer falls back");
            store.Save(new Settings{Provider="Transcript AI"});
            Check(store.Load().Provider=="Transcript AI","existing provider preserved");
            var key=SettingsStore.Protect("private-test-key");
            store.Save(new Settings{TranscriptAiKey=key});
            Check(!File.ReadAllText(Path.Combine(dir,"Settings.json")).Contains("private-test-key"),"key encrypted");
            Check(SettingsStore.Unprotect(store.Load().TranscriptAiKey)=="private-test-key","key decrypted");
            try{store.Save(store.Load() with {LocalModel=new string('x',300000)});throw new Exception("oversize settings saved");}catch(InvalidDataException){}
            Check(SettingsStore.Unprotect(store.Load().TranscriptAiKey)=="private-test-key","oversize settings do not replace valid file");
            store.Save(store.Load() with {Provider="TubeTranscript.com"});
            Check(store.Load().Provider=="TubeTranscript.com","Tube provider persisted");
            var original=store.Load();
            var alternative=new ChainProfile("custom","Custom",["CleanTranscript","FreeTranscriptAPI"],15);
            store.Save(original with {ChainEnabled=true,ChainProfiles=[ChainProfile.Recommended(),alternative],ActiveChainId="custom"});
            var restored=store.Load();
            Check(restored.ChainEnabled&&restored.Chain.SequenceEqual(alternative.Providers)&&restored.AttemptTimeoutSeconds==15&&restored.ChainProfiles.Length==2,"chain profile roundtrip");
            try{store.Save(restored with {ActiveChainId="missing"});throw new Exception("invalid active profile saved");}catch(InvalidDataException){}
            Check(store.Load().ActiveChainId=="custom","invalid profile cannot overwrite settings");
            store.Save(original);

            var profileStore=new SettingsStore(Path.Combine(dir,"Settings.json"));
            var initialProfileSettings=profileStore.Load();
            var chainProfile=new ChainProfile("test-chain","Chain test",["FreeTranscriptAPI","CleanTranscript","TubeTranscript.com"],10){DisabledProviders=["CleanTranscript"]};
            profileStore.Save(initialProfileSettings with {ChainEnabled=true,ChainProfiles=[chainProfile],ActiveChainId=chainProfile.Id,SingleTimeoutSeconds=60});
            var attempts=new System.Collections.Concurrent.ConcurrentQueue<string>();
            var chainSuccess=new FixtureProvider();
            chainSuccess.Release.SetResult(true);
            using(var chainPlugin=new Main(name=>{
                attempts.Enqueue(name);
                return name=="FreeTranscriptAPI"?new RepeatedFailureProvider():chainSuccess;
            }))
            {
                await chainPlugin.InitAsync(ctx);
                var rows=await chainPlugin.QueryAsync(Q(Video.Url(id)),default);
                rows.Single(x=>x.Title=="Get transcript").Action(new ActionContext());
                await Until(async()=> {
                    var results=await chainPlugin.QueryAsync(Q(Video.Url(id)),default);
                    var failure=results.FirstOrDefault(x=>x.Title=="Last attempt failed");
                    if(failure!=null)throw new Exception("Host chain failed: "+failure.SubTitle);
                    return results.Any(x=>x.Title.StartsWith("Copy transcript")||x.Title=="Copy full transcript");
                });
                await Until(async()=> (await chainPlugin.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                Check(attempts.SequenceEqual(new[]{"FreeTranscriptAPI","TubeTranscript.com"}),"real host chain uses configured enabled providers and stops on success");
            }
            new Cache(Path.Combine(dir,"Transcripts")).Delete(id);
            if(Directory.Exists(Path.Combine(dir,"Transcripts")))Directory.Delete(Path.Combine(dir,"Transcripts"),true);
            profileStore.Save(initialProfileSettings);


            var cachedProfile=new ChainProfile("keyed","Explicit keyed chain",["YTTranscript.ai","FreeTranscriptAPI","Transcript AI"],10);
            profileStore.Save(initialProfileSettings with {ChainEnabled=true,ChainProfiles=[cachedProfile],ActiveChainId=cachedProfile.Id,YtTranscriptKey="",TranscriptAiKey=key});
            var cachedTranscript=new Transcript(id,"YouTube Transcript AI","ru","previous caption",DateTimeOffset.UtcNow);
            var realCache=new Cache(Path.Combine(dir,"Transcripts"));
            realCache.Save(cachedTranscript);
            var realRequests=new System.Collections.Concurrent.ConcurrentQueue<string>();
            using(var chainHttp=new HttpClient(new HostHttpFixture(request=>{
                var domain=request.RequestUri!.Host;
                realRequests.Enqueue(domain);
                if(domain=="api.freetranscriptapi.com")
                {
                    Check(request.Headers.Authorization==null,"no key leaks to keyless provider");
                    return new HttpResponseMessage(HttpStatusCode.NotFound){Content=new StringContent("missing")};
                }
                Check(domain=="youtube-transcript.ai"&&request.Headers.Authorization?.Parameter=="private-test-key","personal key goes only to explicit keyed provider");
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("# Transcript: Example\nSource video: "+Video.Url(id)+"\nLanguage: ru\n[0:00] fresh caption")};
            })))
            using(var actualChain=new Main(chainHttp))
            {
                await actualChain.InitAsync(ctx);
                var rows=await actualChain.QueryAsync(Q(Video.Url(id)),default);
                Check(rows.Any(x=>x.Title=="Copy full transcript"&&x.SubTitle.Contains(" · ru")),"language in saved result");
                rows.Single(x=>x.Title=="Use configured chain").Action(new ActionContext());
                await Until(async()=>realRequests.Count>=1&&(await actualChain.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                Check(realRequests.SequenceEqual(new[]{"api.freetranscriptapi.com"})&&realCache.Read(id)?.Text=="previous caption","missing keyed source skipped; cache used at matching turn without key request");
                rows=await actualChain.QueryAsync(Q(Video.Url(id)),default);
                rows.Single(x=>x.Title=="Retranscribe video").Action(new ActionContext());
                await Until(async()=>realRequests.Count>=3&&(await actualChain.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                Check(realRequests.SequenceEqual(new[]{"api.freetranscriptapi.com","api.freetranscriptapi.com","youtube-transcript.ai"})&&realCache.Read(id)?.Text=="fresh caption","explicit refresh bypasses cache; key stays scoped to selected provider");
            }
            realCache.Delete(id);
            if(Directory.Exists(Path.Combine(dir,"Transcripts")))Directory.Delete(Path.Combine(dir,"Transcripts"),true);
            profileStore.Save(initialProfileSettings with {ChainEnabled=true,ChainProfiles=[new ChainProfile("missing","Missing keys",["YTTranscript.ai","Transcript AI"],10)],ActiveChainId="missing",YtTranscriptKey="",TranscriptAiKey=""});
            using(var missingHttp=new HttpClient(new HostHttpFixture(_=>throw new Exception("missing key sent network request"))))
            using(var missingChain=new Main(missingHttp))
            {
                await missingChain.InitAsync(ctx);
                var rows=await missingChain.QueryAsync(Q(Video.Url(id)),default);
                rows.Single(x=>x.Title=="Get transcript").Action(new ActionContext());
                await Until(async()=> (await missingChain.QueryAsync(Q(Video.Url(id)),default)).Any(x=>x.Title=="Last attempt failed")&&(await missingChain.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                rows=await missingChain.QueryAsync(Q(Video.Url(id)),default);
                Check(rows.Single(x=>x.Title=="Last attempt failed").SubTitle.Contains("YTTranscript.ai")&&rows.Single(x=>x.Title=="Last attempt failed").SubTitle.Contains("Transcript AI"),"failure reasons for both missing keys");
                rows.Single(x=>x.Title=="Edit provider chain").Action(new ActionContext());
                Check(((FakeFlow)(object)api).SettingsOpened==1,"failure opens native settings");
            }
            profileStore.Save(initialProfileSettings);

            var initialFailure=new RepeatedFailureProvider();
            using(var fresh=new Main(()=>initialFailure))
            {
                await fresh.InitAsync(ctx);
                var rows=await fresh.QueryAsync(Q(Video.Url(id)),default);
                rows.Single(x=>x.Title=="Get transcript").Action(new ActionContext());
                await Until(async()=>initialFailure.Calls==1&&(await fresh.QueryAsync(Q(Video.Url(id)),default)).Any(x=>x.Title=="Last attempt failed")&&(await fresh.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                var failed=await fresh.QueryAsync(Q(Video.Url(id)),default);
                failed.Single(x=>x.Title=="Clear failed attempt").Action(new ActionContext());
                await Until(async()=>(await fresh.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Last attempt failed"));
                Check(!Directory.Exists(Path.Combine(dir,"Transcripts")),"first failure cleared without cache creation");
            }
            using(var plugin=new Main(()=>provider))
            {
                await plugin.InitAsync(ctx);
                var panel=(SettingsPanel)plugin.CreateSettingPanel();
                Check(panel.ProviderTabs.Items.Count==5,"general and four provider tabs");
                Check((string)panel.ViewerMode.SelectedItem=="Built-in"&&panel.EditorOptions.Visibility==Visibility.Collapsed,"built-in viewer default");
                panel.ViewerMode.SelectedItem="Custom executable";
                Check(panel.EditorOptions.Visibility==Visibility.Visible,"custom editor fields visible");
                panel.ViewerMode.SelectedItem="System default";
                panel.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(panel.SaveButton.IsEnabled));
                Check(store.Load().ViewerMode=="System default","viewer preference persisted");
                panel.ViewerMode.SelectedItem="Built-in";
                panel.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(panel.SaveButton.IsEnabled));
                Check(store.Load().ViewerMode=="Built-in","built-in preference restored");
                Check(panel.ProviderTabs.Items.Cast<TabItem>().Select(x=>x.Header.ToString()).SequenceEqual(new[]{"General","TubeTranscript.com","Transcript AI","YTTranscript.ai","Local"}),"provider navigation order");
                Check((string)panel.DefaultProvider.SelectedValue=="TubeTranscript.com","saved provider selected");
                Check(panel.DefaultProvider.Items.Count==19&&panel.ChainEditor.Visibility==Visibility.Collapsed,"all providers listed; chain opt-in");
                panel.ChainEnabled.IsChecked=true;
                Check(panel.ChainEditor.Visibility==Visibility.Visible&&!panel.DefaultProvider.IsEnabled,"chain mode exposes editor");
                Check(panel.ChainCandidate.Items.Count==18,"all hosted chain sources, including keyed options");
                panel.ChainEnabled.IsChecked=false;
                Check(panel.DefaultProvider.IsEnabled,"single mode restored");
                Settings? chainSaved=null;
                var profilePanel=new SettingsPanel(new Settings(),value=>{chainSaved=value;return Task.CompletedTask;});
                profilePanel.ChainEnabled.IsChecked=true;
                profilePanel.NewProfileButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                profilePanel.ProfileName.Text="My chain";
                profilePanel.ChainList.SelectedIndex=9;
                profilePanel.RemoveChainButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                profilePanel.ChainCandidate.SelectedValue="Transcript AI";
                profilePanel.AddChainButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(((SettingsPanel.ChainItem)profilePanel.ChainList.Items[9]).Name=="Transcript AI","explicit keyed entry added");
                profilePanel.AttemptTimeout.SelectedItem=15;
                var firstItem=(SettingsPanel.ChainItem)profilePanel.ChainList.Items[0];
                firstItem.Enabled=false;
                profilePanel.ChainList.SelectedIndex=1;
                profilePanel.MoveUpButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                profilePanel.ProfilePicker.SelectedValue="default";
                Check(profilePanel.AttemptTimeout.SelectedItem is 30&&((SettingsPanel.ChainItem)profilePanel.ChainList.Items[0]).Enabled,"switching restores each profile independently");
                profilePanel.ProfilePicker.SelectedIndex=1;
                Check(profilePanel.ProfileName.Text=="My chain"&&profilePanel.AttemptTimeout.SelectedItem is 15&&((SettingsPanel.ChainItem)profilePanel.ChainList.Items[0]).Name=="CleanTranscript"&&!((SettingsPanel.ChainItem)profilePanel.ChainList.Items[1]).Enabled,"profile edits survive switching");
                profilePanel.ChainEnabled.IsChecked=false;
                profilePanel.SingleTimeout.SelectedItem=60;
                profilePanel.ChainEnabled.IsChecked=true;
                profilePanel.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(profilePanel.SaveButton.IsEnabled));
                Check(chainSaved!=null&&chainSaved.ChainEnabled&&chainSaved.ChainProfiles.Length==2&&chainSaved.EffectiveSingleTimeout==60&&chainSaved.AttemptTimeoutSeconds==15&&!chainSaved.Chain.Contains("FreeTranscriptAPI")&&chainSaved.Chain.Contains("Transcript AI"),"profile editing and separate single timeout saved");
                Check(panel.AudioTools.Visibility==Visibility.Collapsed,"URL mode hides audio tools");
                panel.LocalMode.SelectedItem="OpenAI audio";
                Check(panel.AudioTools.Visibility==Visibility.Visible&&panel.Endpoint.Text.EndsWith("/audio/transcriptions"),"audio mode displays requirements");
                panel.LocalMode.SelectedItem="URL-to-text";
                Check(panel.AudioTools.Visibility==Visibility.Collapsed&&panel.Endpoint.Text.EndsWith("/transcribe"),"URL mode restores default endpoint");
                panel.ProviderTabs.SelectedIndex=4;
                panel.ApplyTemplate();
                panel.ProviderTabs.ApplyTemplate();
                foreach(var (fg,bg) in new[]{(Brushes.Black,Brushes.White),(Brushes.White,Brushes.Black)})
                {
                    panel.Resources["Color05B"]=fg;panel.Resources["Color02B"]=bg;panel.Resources["Color14B"]=fg;
                    panel.Measure(new Size(900,800));panel.Arrange(new Rect(0,0,900,800));panel.UpdateLayout();
                    Check(Equals(panel.Endpoint.Foreground,fg)&&Equals(panel.Endpoint.Background,bg)&&Equals(panel.Endpoint.CaretBrush,fg),"input theme");
                    Check(Equals(panel.SaveButton.Foreground,fg)&&Equals(panel.SaveButton.Background,bg),"button theme");
                }
                Settings? captured=null;
                var edit=new SettingsPanel(new Settings(),value=>{captured=value;return Task.CompletedTask;});
                edit.DefaultProvider.SelectedValue="Transcript AI";
                edit.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(edit.SaveButton.IsEnabled));
                Check(captured==null&&edit.ProviderTabs.SelectedIndex==2,"required key directs user to its tab");
                edit.AiKey.Password="new-test-key";
                edit.DefaultProvider.SelectedValue="TubeTranscript.com";
                edit.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(edit.SaveButton.IsEnabled));
                Check(captured?.Provider=="TubeTranscript.com"&&SettingsStore.Unprotect(captured.TranscriptAiKey)=="new-test-key","save preserves settings from another tab");
                var savedEdit=new SettingsPanel(captured!,_=>Task.CompletedTask);
                Check(savedEdit.AiKey.Password=="new-test-key","key restored in its provider tab");
                var first=(SettingsPanel)plugin.CreateSettingPanel();
                var stale=(SettingsPanel)plugin.CreateSettingPanel();
                first.AiKey.Password="replacement";
                first.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(first.SaveButton.IsEnabled));
                Check(first.StatusText.Text=="Settings saved.","first panel saved");
                stale.AiKey.Password="stale";
                stale.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(stale.SaveButton.IsEnabled));
                Check(stale.StatusText.Text.Contains("another panel")&&SettingsStore.Unprotect(store.Load().TranscriptAiKey)=="replacement","stale panel cannot overwrite newer settings");
                first.AiKey.Password="second replacement";
                first.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(first.SaveButton.IsEnabled));
                Check(first.ProviderTabs.SelectedIndex==2&&first.StatusText.Text!="Settings saved."&&SettingsStore.Unprotect(store.Load().TranscriptAiKey)=="replacement","invalid inactive key rejected without overwriting settings");
                first.AiKey.Password="second-replacement";
                first.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(first.SaveButton.IsEnabled));
                Check(first.StatusText.Text=="Settings saved."&&SettingsStore.Unprotect(store.Load().TranscriptAiKey)=="second-replacement","same panel can save successive revisions");
                Settings? cleared=null;
                var localEdit=new SettingsPanel(new Settings{Provider="Local endpoint",LocalKey="not-valid-base64"},value=>{cleared=value;return Task.CompletedTask;});
                Check(localEdit.LocalKeyWarning.Visibility==Visibility.Visible,"unreadable local key visible");
                localEdit.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(localEdit.SaveButton.IsEnabled));
                Check(cleared==null,"unreadable local key not silently discarded");
                localEdit.ClearLocalKeyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                localEdit.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Task.FromResult(localEdit.SaveButton.IsEnabled));
                Check(cleared?.LocalKey=="","explicit clear removes unreadable optional key");
                using var search=new CancellationTokenSource();
                var rows=await plugin.QueryAsync(Q(Video.Url(id)),search.Token);
                Check(provider.Calls==0,"typing does not send requests");
                var start=rows.Single(x=>x.Title=="Get transcript");
                start.Action(new ActionContext());start.Action(new ActionContext());
                await Until(()=>Task.FromResult(provider.Calls==1));
                search.Cancel();
                await plugin.QueryAsync(Q("other"),default);
                provider.Release.TrySetResult(true);
                await Until(async()=> (await plugin.QueryAsync(Q(Video.Url(id)),default)).Any(x=>x.Title=="Copy full transcript"));
                Check(provider.Calls==1,"one request after query cancellation");
                start.Action(new ActionContext());
                await Task.Delay(50);
                Check(provider.Calls==1,"stale uncached action cannot resend");
                var saved=new Cache(Path.Combine(dir,"Transcripts")).Read(id);
                Check(saved?.Text=="Привет 🌍","background result persisted");
                var history=await plugin.QueryAsync(Q("Example"),default);
                Check(history.Any(x=>x.Title=="Example"),"search saved title");
                var beforeRefresh=await plugin.QueryAsync(Q(Video.Url(id)),default);
                var staleDelete=beforeRefresh.Single(x=>x.Title=="Delete cached transcript");
                var refresh=beforeRefresh.Single(x=>x.Title=="Retranscribe video");
                refresh.Action(new ActionContext());
                await Until(async()=>provider.Calls==2&&(await plugin.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                refresh.Action(new ActionContext());
                await Task.Delay(50);
                Check(provider.Calls==2,"stale refresh cannot spend another credit");
                staleDelete.Action(new ActionContext());
                await Task.Delay(100);
                Check(new Cache(Path.Combine(dir,"Transcripts")).Read(id)!=null,"stale delete cannot delete refreshed transcript");
            }
            using(var restarted=new Main(()=>provider))
            {
                await restarted.InitAsync(ctx);
                Check((await restarted.QueryAsync(Q(Video.Url(id)),default)).Any(x=>x.Title=="Copy full transcript"),"restart restores cache");
                Check(provider.Calls==2,"cache does not fetch again");
            }
            var otherId="jNQXAC9IVRw";
            var copyCache=new Cache(Path.Combine(dir,"Transcripts"));
            var longText=string.Concat(Enumerable.Repeat("Привет 🌍 中文\r\n",100000));
            copyCache.Save(new(otherId,"fixture","ru",longText,DateTimeOffset.UtcNow,"Large transcript","[0:00] "+longText));
            var uiThread=Environment.CurrentManagedThreadId;
            var firstWrite=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var allowWrite=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var newestWrite=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            int writes=0,concurrent=0,maxConcurrent=0;
            bool firstTimedOut=false,oldSkipped=false;
            using(var copyPlugin=new Main(()=>provider,(text,current,token)=>{
                Check(Environment.CurrentManagedThreadId!=uiThread&&Thread.CurrentThread.GetApartmentState()==ApartmentState.STA,"clipboard transfer runs on separate STA worker");
                var active=Interlocked.Increment(ref concurrent);
                maxConcurrent=Math.Max(maxConcurrent,active);
                try
                {
                    if(Interlocked.Increment(ref writes)==1)
                    {
                        firstWrite.TrySetResult(true);
                        firstTimedOut=!allowWrite.Task.Wait(TimeSpan.FromSeconds(5));
                        oldSkipped=!current();
                        return !oldSkipped;
                    }
                    token.ThrowIfCancellationRequested();
                    if(!current())return false;
                    newestWrite.TrySetResult(text);
                    return true;
                }
                finally{Interlocked.Decrement(ref concurrent);}
            }))
            {
                await copyPlugin.InitAsync(ctx);
                var firstCopy=(await copyPlugin.QueryAsync(Q(Video.Url(id)),default)).Single(x=>x.Title=="Copy full transcript");
                var variantRows=await copyPlugin.QueryAsync(Q(Video.Url(otherId)),default);
                Check(variantRows.Any(x=>x.Title=="Open transcript with timestamps")&&variantRows.Any(x=>x.Title=="Open transcript without timestamps")&&variantRows.Any(x=>x.Title=="Copy transcript with timestamps"),"four actions for timed transcript");
                var nextCopy=variantRows.Single(x=>x.Title=="Copy transcript without timestamps");
                try
                {
                    firstCopy.Action(new ActionContext());
                    await firstWrite.Task.WaitAsync(TimeSpan.FromSeconds(5));
                    // The dispatcher must still execute while the first clipboard worker is blocked.
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    nextCopy.Action(new ActionContext());
                    Check(!firstTimedOut&&Volatile.Read(ref writes)==1,"clipboard action leaves UI responsive and serializes transfers");
                }
                finally{allowWrite.TrySetResult(true);}
                Check(await newestWrite.Task.WaitAsync(TimeSpan.FromSeconds(10))==longText,"latest large Unicode transcript copied in full");
                Check(oldSkipped&&maxConcurrent==1,"superseded write skipped and workers never overlap");
                Check(provider.Calls==2,"copy uses saved transcript without network request");
            }
            var timedCopied=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(var timedPlugin=new Main(()=>provider,(text,current,_)=>{if(!current())return false;timedCopied.TrySetResult(text);return true;}))
            {
                await timedPlugin.InitAsync(ctx);
                (await timedPlugin.QueryAsync(Q(Video.Url(otherId)),default)).Single(x=>x.Title=="Copy transcript with timestamps").Action(new ActionContext());
                Check(await timedCopied.Task.WaitAsync(TimeSpan.FromSeconds(10))=="[0:00] "+longText,"timed action copies its exact variant");
            }
            var viewerId="aBcDeFgHiJk";
            copyCache.Save(new(viewerId,"fixture","en","Original text",DateTimeOffset.UtcNow));
            var savedBytes=File.ReadAllBytes(Path.Combine(dir,"Transcripts",Cache.FileKey(viewerId)+".json"));
            string? editedCopy=null;
            var viewer=new TranscriptWindow("fixture",copyCache.Read(viewerId)!.Text,false,false,(text,_)=>{editedCopy=text;return Task.FromResult(true);});
            viewer.Show();
            try
            {
                Check(viewer.Owner==null&&viewer.ShowInTaskbar&&viewer.IsVisible,"viewer is independent and modeless");
                viewer.Editor.Text="temporary edit 🌍";
                await viewer.CopyText(false,false);
                Check(editedCopy=="temporary edit 🌍"&&copyCache.Read(viewerId)?.Text=="Original text","temporary editor edits copied without modifying cache");
                viewer.Editor.Select(0,9);
                await viewer.CopyText(true,false);
                Check(editedCopy=="temporary","selected text copied");
            }
            finally{viewer.Close();}
            Check(savedBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(dir,"Transcripts",Cache.FileKey(viewerId)+".json")))&&!File.Exists(Path.Combine(dir,"Transcripts",Cache.FileKey(viewerId)+".txt")),"temporary editor never writes cached record or export");
            copyCache.Delete(viewerId);
            // Exercise the real plugin result action and actual cache, not a substitute viewer delegate.
            var openId="ZbCdEfGhIjK";
            var openText=string.Concat(Enumerable.Repeat("Full text 🌍 中文\r\n",3000));
            var timedText="[00:00:00.000] "+openText;
            copyCache.Save(new(openId,"fixture","en",openText,DateTimeOffset.UtcNow,"Real open fixture",timedText));
            var launcher=new Window{Width=320,Height=100,ShowInTaskbar=false};
            launcher.Show();
            using(var openPlugin=new Main(()=>provider))
            {
                await openPlugin.InitAsync(ctx);
                try
                {
                    foreach(var (action,expected) in new[]{("Open transcript without timestamps",openText),("Open transcript with timestamps",timedText)})
                    {
                        launcher.Show();
                        var rows=await openPlugin.QueryAsync(Q(Video.Url(openId)),default);
                        if(action=="Open transcript without timestamps")
                        {
                            using var locked=new FileStream(Path.Combine(dir,"Transcripts",Cache.FileKey(openId)+".json"),FileMode.Open,FileAccess.Read,FileShare.None);
                            rows.Single(x=>x.Title==action).Action(new ActionContext());
                            launcher.Hide();
                            await Task.Delay(150);
                        }
                        else
                        {
                            rows.Single(x=>x.Title==action).Action(new ActionContext());
                            launcher.Hide();
                        }
                        await Until(()=>Task.FromResult(Application.Current.Windows.OfType<TranscriptWindow>().Any(x=>x.IsVisible&&x.Title.Contains("Real open fixture"))));
                        var opened=Application.Current.Windows.OfType<TranscriptWindow>().Single(x=>x.IsVisible&&x.Title.Contains("Real open fixture"));
                        try
                        {
                            Check(opened.Owner==null&&opened.Editor.Text==expected,"real open action reads full saved variant and survives launcher hide");
                            opened.Editor.Text="temporary";
                        }
                        finally{opened.Close();}
                        Check(copyCache.Read(openId)?.Text==openText&&copyCache.Read(openId)?.TimestampedText==timedText,"real viewer never modifies cache");
                    }
                    Check(provider.Calls==2,"opening saved file never requests provider");
                }
                finally{launcher.Close();}
            }
            copyCache.Delete(openId);
            using(var viewerLifetime=new CancellationTokenSource())
            {
                var shown=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var running=TranscriptWindow.ShowIndependentAsync("independent","[0:00] Sample",true,true,(_,_)=>Task.FromResult(true),viewerLifetime.Token,window=>{
                    shown.TrySetResult(window.Owner==null&&window.IsVisible&&window.ShowInTaskbar&&Environment.CurrentManagedThreadId==uiThread&&Thread.CurrentThread.GetApartmentState()==ApartmentState.STA);
                });
                try{Check(await shown.Task.WaitAsync(TimeSpan.FromSeconds(10)),"independent viewer uses host STA and no owner");}
                finally{viewerLifetime.Cancel();}
                await running.WaitAsync(TimeSpan.FromSeconds(10));
            }
            var system=EditorLaunch.Create(new Settings{ViewerMode="System default"},"C:\\test transcript.txt");
            Check(system.UseShellExecute&&system.FileName.EndsWith("test transcript.txt"),"system viewer uses file association");
            var editorExe=Environment.ProcessPath!;
            var custom=EditorLaunch.Create(new Settings{ViewerMode="Custom executable",EditorPath=editorExe},"C:\\test transcript.txt");
            Check(!custom.UseShellExecute&&custom.ArgumentList.Single().EndsWith("test transcript.txt"),"custom editor receives one safe path argument");
            copyCache.Delete(otherId);
            var cancelProvider=new BlockingCancellationProvider();
            using(var cancelPlugin=new Main(()=>cancelProvider))
            {
                await cancelPlugin.InitAsync(ctx);
                var rows=await cancelPlugin.QueryAsync(Q(Video.Url(id)),default);
                rows.Single(x=>x.Title=="Retranscribe video").Action(new ActionContext());
                await Until(()=>Task.FromResult(cancelProvider.Started.Task.IsCompleted));
                var active=await cancelPlugin.QueryAsync(Q(Video.Url(id)),default);
                try
                {
                    active.Single(x=>x.Title=="Cancel transcription").Action(new ActionContext());
                    await Until(()=>Task.FromResult(cancelProvider.CallbackEntered.Task.IsCompleted));
                    Check(!cancelProvider.TimedOut,"cancel action does not block the UI on provider callbacks");
                }
                finally{cancelProvider.AllowCallback.TrySetResult(true);}
                await Until(async()=> (await cancelPlugin.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                Check(!cancelProvider.TimedOut&&new Cache(Path.Combine(dir,"Transcripts")).Read(id)?.Text=="Привет 🌍","cancel preserves saved transcript");
            }
            var failing=new RepeatedFailureProvider();
            using(var retryPlugin=new Main(()=>failing))
            {
                await retryPlugin.InitAsync(ctx);
                var firstRows=await retryPlugin.QueryAsync(Q(Video.Url(id)),default);
                var firstAction=firstRows.Single(x=>x.Title=="Retranscribe video");
                firstAction.Action(new ActionContext());
                await Until(async()=>failing.Calls==1&&(await retryPlugin.QueryAsync(Q(Video.Url(id)),default)).Any(x=>x.Title=="Last attempt failed")&&(await retryPlugin.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                firstAction.Action(new ActionContext());
                await Task.Delay(50);
                Check(failing.Calls==1,"old refresh cannot resend after failure");
                var retryRows=await retryPlugin.QueryAsync(Q(Video.Url(id)),default);
                var retry=retryRows.Single(x=>x.Title=="Retranscribe video");
                var oldDelete=retryRows.Single(x=>x.Title=="Delete cached transcript");
                retry.Action(new ActionContext());
                await Until(async()=>failing.Calls==2&&(await retryPlugin.QueryAsync(Q(Video.Url(id)),default)).All(x=>x.Title!="Transcription in progress"));
                retry.Action(new ActionContext());
                oldDelete.Action(new ActionContext());
                await Task.Delay(100);
                Check(failing.Calls==2&&new Cache(Path.Combine(dir,"Transcripts")).Read(id)?.Text=="Привет 🌍","identical failure messages do not revive stale refresh or delete");
            }
            var invalidSettingsPath=Path.Combine(dir,"settings-directory");
            Directory.CreateDirectory(invalidSettingsPath);
            try{_ = new SettingsStore(invalidSettingsPath).Load();throw new Exception("directory treated as missing settings");}
            catch(UnauthorizedAccessException){}
            using(var locked=new FileStream(Path.Combine(dir,"Settings.json"),FileMode.Open,FileAccess.Read,FileShare.None))
            {
                try{_ = store.Load();throw new Exception("inaccessible settings replaced with defaults");}catch(IOException){}
            }
            File.WriteAllText(Path.Combine(dir,"Settings.json"),"{broken");
            using(var recovered=new Main(()=>provider))
            {
                await recovered.InitAsync(ctx);
                var rows=await recovered.QueryAsync(Q(Video.Url(id)),default);
                Check(rows.Any(x=>x.Title=="Copy full transcript"),"corrupt settings preserve offline history");
                Check(rows.Any(x=>x.Title=="Provider settings unavailable")&&!rows.Any(x=>x.Title=="Retranscribe video"),"corrupt settings block network requests");
                Check(provider.Calls==2,"offline recovery does not fetch");
            }
        }
        finally{Directory.Delete(dir,true);}
    }
}
public class FakeFlow:DispatchProxy
{
    public int SettingsOpened;
    protected override object? Invoke(MethodInfo? method,object?[]? args)
    {
        if(method?.Name=="OpenSettingDialog")Interlocked.Increment(ref SettingsOpened);
        if(method?.ReturnType==typeof(void))return null;
        return method?.ReturnType.IsValueType==true?Activator.CreateInstance(method.ReturnType):null;
    }
}
internal sealed class HostHttpFixture(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){token.ThrowIfCancellationRequested();return Task.FromResult(respond(request));}
}
internal sealed class FixtureProvider:IVideoProvider
{
    private int calls;
    public int Calls=>Volatile.Read(ref calls);
    public TaskCompletionSource<bool> Release{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task<Transcript> GetAsync(string id,CancellationToken token)
    {
        Interlocked.Increment(ref calls);
        await Release.Task.WaitAsync(token);
        return new(id,"fixture","ru","Привет 🌍",DateTimeOffset.UtcNow,"Example");
    }
}

internal sealed class BlockingCancellationProvider:IVideoProvider
{
    public TaskCompletionSource<bool> Started{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> CallbackEntered{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> AllowCallback{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public volatile bool TimedOut;
    public async Task<Transcript> GetAsync(string id,CancellationToken token)
    {
        using var registration=token.Register(()=>{
            CallbackEntered.TrySetResult(true);
            TimedOut=!AllowCallback.Task.Wait(TimeSpan.FromSeconds(5));
        });
        Started.TrySetResult(true);
        await Task.Delay(Timeout.Infinite,token);
        throw new InvalidOperationException("Cancellation fixture unexpectedly completed.");
    }
}

internal sealed class RepeatedFailureProvider:IVideoProvider
{
    private int calls;
    public int Calls=>Volatile.Read(ref calls);
    public Task<Transcript> GetAsync(string id,CancellationToken token)
    {
        Interlocked.Increment(ref calls);
        return Task.FromException<Transcript>(new ProviderException("Fixture failure"));
    }
}
