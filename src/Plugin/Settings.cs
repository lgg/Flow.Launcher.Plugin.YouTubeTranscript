using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace Flow.Launcher.Plugin.YouTubeTranscript;
internal sealed record Settings
{
    public string Provider {get;init;} = "Transcript AI";
    public string TranscriptAiKey {get;init;} = "";
    public string YtTranscriptKey {get;init;} = "";
    public string LocalMode {get;init;} = "URL-to-text";
    public string LocalKey {get;init;} = "";
    public string LocalEndpoint {get;init;} = "http://127.0.0.1:8000/transcribe";
    public string LocalModel {get;init;} = "";
    public string Extractor {get;init;} = "";
    public string Ffmpeg {get;init;} = "";
}
internal sealed class SettingsStore(string path)
{
    internal static string Protect(string value) => value.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));
    internal static string Unprotect(string value) => value.Length == 0 ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value),null,DataProtectionScope.CurrentUser));
    public Settings Load()
    {
        if (!File.Exists(path)) return new();
        if(new FileInfo(path).Length>256*1024)throw new InvalidDataException("Settings file too large.");
        var value=JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid settings.");
        if(new[]{value.Provider,value.LocalMode,value.TranscriptAiKey,value.YtTranscriptKey,value.LocalKey,value.LocalEndpoint,value.LocalModel,value.Extractor,value.Ffmpeg}.Any(x=>x==null))
            throw new InvalidDataException("Invalid null setting.");
        if(value.Provider is not ("Transcript AI" or "YTTranscript.ai" or "TubeTranscript.com" or "Local endpoint") || value.LocalMode is not ("URL-to-text" or "OpenAI audio"))
            throw new InvalidDataException("Unknown provider or local mode.");
        return value;
    }
    public void Save(Settings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(stream,s);stream.Flush(true);}File.Move(tmp,path,true);}
        finally{File.Delete(tmp);}
    }
}
internal sealed class SettingsPanel : ScrollViewer
{
    public SettingsPanel(Settings cfg, Func<Settings,Task> save)
    {
        var panel=new StackPanel{Margin=new Thickness(16),MaxWidth=760};
        TextElementTheme(panel);
        Content=panel;VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        void Label(string value)=>panel.Children.Add(new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,4)});
        TextBox Input(string title,string value){Label(title);var box=new TextBox{Text=value,MinHeight=30};Theme(box);panel.Children.Add(box);return box;}
        PasswordBox Secret(string title,string encrypted)
        {
            Label(title);var box=new PasswordBox{MinHeight=30};Theme(box);
            try{box.Password=SettingsStore.Unprotect(encrypted);}catch(CryptographicException){Label("Stored key could not be decrypted. Enter it again.");}catch(FormatException){Label("Invalid stored key. Enter it again.");}
            panel.Children.Add(box);return box;
        }
        Label("Default provider");
        string[] names=["Transcript AI","TubeTranscript.com","YTTranscript.ai","Local endpoint"];
        var providers=new ComboBox{ItemsSource=names,SelectedItem=names.Contains(cfg.Provider)?cfg.Provider:names[0]};Theme(providers);panel.Children.Add(providers);
        Label("YouTube Transcript AI: 10 free requests per day. YTTranscript.ai: paid API key required.");
        var ai=Secret("YouTube Transcript AI key",cfg.TranscriptAiKey);
        var yt=Secret("YTTranscript.ai API key",cfg.YtTranscriptKey);
        Label("TubeTranscript.com: experimental, no API key. Uses the observed public web request. May stop working if the service changes; no fallback or automatic retries.");
        Label("Local server: connect to an existing service. No AI models are installed by this plugin.");
        string[] modes=["URL-to-text","OpenAI audio"];
        var localMode=new ComboBox{ItemsSource=modes,SelectedItem=modes.Contains(cfg.LocalMode)?cfg.LocalMode:modes[0]};
        Theme(localMode);panel.Children.Add(localMode);
        var endpoint=Input("Local transcription endpoint",cfg.LocalEndpoint);
        localMode.SelectionChanged+=(_,_)=>{
            if((string?)localMode.SelectedItem=="OpenAI audio"&&endpoint.Text=="http://127.0.0.1:8000/transcribe")endpoint.Text="http://127.0.0.1:8000/v1/audio/transcriptions";
            else if((string?)localMode.SelectedItem=="URL-to-text"&&endpoint.Text=="http://127.0.0.1:8000/v1/audio/transcriptions")endpoint.Text="http://127.0.0.1:8000/transcribe";
        };
        var model=Input("Local model ID (optional for URL-to-text)",cfg.LocalModel);
        var key=Secret("Local API key (optional)",cfg.LocalKey);
        var extractor=Input("yt-dlp.exe absolute path (audio modes only)",cfg.Extractor);
        var ffmpeg=Input("ffmpeg.exe absolute path (audio modes only)",cfg.Ffmpeg);
        var button=new Button{Content="Save settings",Margin=new Thickness(0,12,0,4),MinHeight=32,HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(12,5,12,5)};Theme(button);
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(button);panel.Children.Add(status);
        button.Click+=async (_,_)=>{
            button.IsEnabled=false;
            try
            {
                string selected=(string)providers.SelectedItem;
                string mode=(string)localMode.SelectedItem;
                if(selected=="Transcript AI")_=global::YouTubeTranscript.Core.ProviderHttp.RequireKey(ai.Password.Trim());
                if(selected=="YTTranscript.ai")_=global::YouTubeTranscript.Core.ProviderHttp.RequireKey(yt.Password.Trim());
                if(selected=="Local endpoint")
                {
                    if(!string.IsNullOrWhiteSpace(key.Password))_=global::YouTubeTranscript.Core.ProviderHttp.RequireKey(key.Password.Trim());
                    if(mode=="URL-to-text")_=global::YouTubeTranscript.Core.LocalUrlProvider.ValidateEndpoint(endpoint.Text.Trim());
                    else
                    {
                        _=global::YouTubeTranscript.Core.SpeechEndpoint.ValidateEndpoint(endpoint.Text.Trim());
                        if(string.IsNullOrWhiteSpace(model.Text)||!IsAudioTool(extractor.Text.Trim())||!IsAudioTool(ffmpeg.Text.Trim()))throw new InvalidOperationException("Configure the local model ID and existing audio tools.");
                    }
                }
                var updated=new Settings{Provider=selected,TranscriptAiKey=SettingsStore.Protect(ai.Password.Trim()),YtTranscriptKey=SettingsStore.Protect(yt.Password.Trim()),LocalMode=mode,LocalEndpoint=endpoint.Text.Trim(),LocalModel=model.Text.Trim(),LocalKey=SettingsStore.Protect(key.Password.Trim()),Extractor=extractor.Text.Trim(),Ffmpeg=ffmpeg.Text.Trim()};
                await save(updated);status.Text="Settings saved.";
            }
            catch(global::YouTubeTranscript.Core.ProviderException ex){status.Text=ex.Message;}
            catch(InvalidOperationException ex){status.Text=ex.Message;}
            catch(Exception){status.Text="Could not save settings. Check the endpoint and local storage.";}
            finally{button.IsEnabled=true;}
        };
    }

    private static bool IsAudioTool(string path)=>Path.IsPathFullyQualified(path)&&File.Exists(path)&&string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase);

    private static void TextElementTheme(FrameworkElement element)
    {
        element.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty,"Color05B");
    }
    private static void Theme(Control control)
    {
        control.SetResourceReference(Control.ForegroundProperty,"Color05B");
        control.SetResourceReference(Control.BackgroundProperty,"Color02B");
        control.SetResourceReference(Control.BorderBrushProperty,"Color14B");
        if(control is TextBox input)input.SetResourceReference(TextBox.CaretBrushProperty,"Color05B");
        if(control is PasswordBox secret)secret.SetResourceReference(PasswordBox.CaretBrushProperty,"Color05B");
    }
}
