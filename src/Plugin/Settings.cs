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
    public string LocalModel {get;init;} = "Systran/faster-whisper-small";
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
        return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid settings.");
    }
    public void Save(Settings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,JsonSerializer.Serialize(s));File.Move(tmp,path,true);}
        finally{File.Delete(tmp);}
    }
}
internal sealed class SettingsPanel : ScrollViewer
{
    public SettingsPanel(Settings cfg, Func<Settings,Task> save)
    {
        var panel=new StackPanel{Margin=new Thickness(12)};
        Content=panel;VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        void Label(string value)=>panel.Children.Add(new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,4)});
        TextBox Input(string title,string value){Label(title);var box=new TextBox{Text=value};panel.Children.Add(box);return box;}
        PasswordBox Secret(string title,string encrypted)
        {
            Label(title);var box=new PasswordBox();
            try{box.Password=SettingsStore.Unprotect(encrypted);}catch(CryptographicException){Label("Stored key could not be decrypted. Enter it again.");}catch(FormatException){Label("Invalid stored key. Enter it again.");}
            panel.Children.Add(box);return box;
        }
        Label("Default provider");
        string[] names=["Transcript AI","YTTranscript.ai","Local endpoint"];
        var providers=new ComboBox{ItemsSource=names,SelectedItem=names.Contains(cfg.Provider)?cfg.Provider:names[0]};panel.Children.Add(providers);
        Label("YouTube Transcript AI: 10 free requests per day. YTTranscript.ai: paid API key required.");
        var ai=Secret("YouTube Transcript AI key",cfg.TranscriptAiKey);
        var yt=Secret("YTTranscript.ai API key",cfg.YtTranscriptKey);
        Label("TubeTranscript.com is not available: its web request contract has not been verified.");
        Label("Local server: connect to an existing service. No AI models are installed by this plugin.");
        string[] modes=["OpenAI audio","URL-to-text"];
        var localMode=new ComboBox{ItemsSource=modes,SelectedItem=modes.Contains(cfg.LocalMode)?cfg.LocalMode:modes[0]};
        panel.Children.Add(localMode);
        var endpoint=Input("Local transcription endpoint",cfg.LocalEndpoint);
        var model=Input("Local model ID (optional for URL-to-text)",cfg.LocalModel);
        var key=Secret("Local API key (optional)",cfg.LocalKey);
        var extractor=Input("yt-dlp.exe absolute path (audio modes only)",cfg.Extractor);
        var ffmpeg=Input("ffmpeg.exe absolute path (audio modes only)",cfg.Ffmpeg);
        var button=new Button{Content="Save",Margin=new Thickness(0,12,0,4)};
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(button);panel.Children.Add(status);
        button.Click+=async (_,_)=>{
            button.IsEnabled=false;
            try
            {
                string selected=(string)providers.SelectedItem;
                string mode=(string)localMode.SelectedItem;
                if(selected=="Local endpoint")
                {
                    if(mode=="URL-to-text")_=global::YouTubeTranscript.Core.LocalUrlProvider.ValidateEndpoint(endpoint.Text.Trim());
                    else
                    {
                        _=global::YouTubeTranscript.Core.SpeechEndpoint.ValidateEndpoint(endpoint.Text.Trim());
                        if(string.IsNullOrWhiteSpace(model.Text)||!Path.IsPathFullyQualified(extractor.Text)||!File.Exists(extractor.Text)||!Path.IsPathFullyQualified(ffmpeg.Text)||!File.Exists(ffmpeg.Text))throw new InvalidOperationException("Configure the local model ID and existing audio tools.");
                    }
                }
                var updated=new Settings{Provider=selected,TranscriptAiKey=SettingsStore.Protect(ai.Password),YtTranscriptKey=SettingsStore.Protect(yt.Password),LocalMode=mode,LocalEndpoint=endpoint.Text.Trim(),LocalModel=model.Text.Trim(),LocalKey=SettingsStore.Protect(key.Password),Extractor=extractor.Text.Trim(),Ffmpeg=ffmpeg.Text.Trim()};
                await save(updated);status.Text="Settings saved.";
            }
            catch(Exception){status.Text="Could not save settings. Check the endpoint and local storage.";}
            finally{button.IsEnabled=true;}
        };
    }
}