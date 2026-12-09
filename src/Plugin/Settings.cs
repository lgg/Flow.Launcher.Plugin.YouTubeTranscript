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
    public string ViewerMode {get;init;} = "Built-in";
    public string EditorPath {get;init;} = "";
    internal static string NormalizeViewer(string? value)=>value is "System default" or "Custom executable"?value:"Built-in";
}
internal sealed class SettingsStore(string path)
{
    private const int MaxSettingsBytes=256*1024;
    internal static string Protect(string value) => value.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));
    internal static string Unprotect(string value) => value.Length == 0 ? "" : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value),null,DataProtectionScope.CurrentUser));
    public Settings Load()
    {
        FileStream stream;
        try{stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);}
        catch(FileNotFoundException){return new();}
        catch(DirectoryNotFoundException){return new();}
        using var owned=stream;
        if(stream.Length>MaxSettingsBytes)throw new InvalidDataException("Settings file too large.");
        var value=JsonSerializer.Deserialize<Settings>(stream) ?? throw new InvalidDataException("Invalid settings.");
        value=value with {ViewerMode=Settings.NormalizeViewer(value.ViewerMode),EditorPath=value.EditorPath??""};
        Validate(value);
        return value;
    }
    private static void Validate(Settings value)
    {
        if(new[]{value.Provider,value.LocalMode,value.TranscriptAiKey,value.YtTranscriptKey,value.LocalKey,value.LocalEndpoint,value.LocalModel,value.Extractor,value.Ffmpeg,value.ViewerMode,value.EditorPath}.Any(x=>x==null))
            throw new InvalidDataException("Invalid null setting.");
        if(value.Provider is not ("Transcript AI" or "YTTranscript.ai" or "TubeTranscript.com" or "Local endpoint") || value.LocalMode is not ("URL-to-text" or "OpenAI audio"))
            throw new InvalidDataException("Unknown provider or local mode.");
        if(value.ViewerMode is not ("Built-in" or "System default" or "Custom executable"))
            throw new InvalidDataException("Unknown transcript viewer.");
    }
    public void Save(Settings s)
    {
        Validate(s);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(s);
        if(bytes.Length>MaxSettingsBytes)throw new InvalidDataException("Settings file too large.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(bytes);stream.Flush(true);}File.Move(tmp,path,true);}
        finally{File.Delete(tmp);}
    }
}
