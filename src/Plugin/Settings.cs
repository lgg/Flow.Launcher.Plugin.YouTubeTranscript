using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Flow.Launcher.Plugin.YouTubeTranscript;
internal sealed record Settings
{
    public string Provider {get;init;} = "TubeTranscript.com";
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
