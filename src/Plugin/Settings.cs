using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using YouTubeTranscript.Core;

namespace Flow.Launcher.Plugin.YouTubeTranscript;
internal sealed record ChainProfile(string Id,string Name,string[] Providers,int TimeoutSeconds)
{
    public string[] DisabledProviders {get;init;} = [];
    [JsonIgnore] public string[] EnabledProviders=>Providers.Where(p=>!DisabledProviders.Contains(p)).ToArray();
    internal static string CleanName(string value)
    {
        var name=new string(value.Where(c=>!char.IsControl(c)&&char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format).Take(60).ToArray()).Trim();
        if(name.Length>0&&char.IsHighSurrogate(name[^1]))name=name[..^1].TrimEnd();
        return name;
    }
    internal static ChainProfile Recommended()=>new("default","Recommended",HostedCatalog.Recommended.ToArray(),30);
    internal bool IsValid()=>!string.IsNullOrWhiteSpace(Id)&&Id.Length<=80&&!string.IsNullOrWhiteSpace(Name)&&Name==CleanName(Name)&&HostedCatalog.ValidChain(Providers)&&HostedCatalog.ValidTimeout(TimeoutSeconds)&&DisabledProviders!=null&&DisabledProviders.Distinct(StringComparer.Ordinal).Count()==DisabledProviders.Length&&DisabledProviders.All(Providers.Contains)&&DisabledProviders.Length<Providers.Length;
}
internal sealed record Settings
{
    public string Provider {get;init;} = "FreeTranscriptAPI";
    public bool ChainEnabled {get;init;} = false;
    public ChainProfile[] ChainProfiles {get;init;} = [ChainProfile.Recommended()];
    public string ActiveChainId {get;init;} = "default";
    public int? SingleTimeoutSeconds {get;init;}
    [JsonIgnore] public int EffectiveSingleTimeout=>SingleTimeoutSeconds??AttemptTimeoutSeconds;
    [JsonIgnore] public string[] Chain=>ChainProfiles.Single(p=>p.Id==ActiveChainId).EnabledProviders;
    [JsonIgnore] public int AttemptTimeoutSeconds=>ChainProfiles.Single(p=>p.Id==ActiveChainId).TimeoutSeconds;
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
        if(!HostedCatalog.IsProvider(value.Provider) || value.LocalMode is not ("URL-to-text" or "OpenAI audio") || value.ChainProfiles==null || value.ChainProfiles.Length is <1 or >20 || value.ChainProfiles.Any(p=>p==null||!p.IsValid()) ||
           value.ChainProfiles.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=value.ChainProfiles.Length ||
           !value.ChainProfiles.Any(p=>p.Id==value.ActiveChainId) || value.SingleTimeoutSeconds is int single&&!HostedCatalog.ValidTimeout(single))
            throw new InvalidDataException("Invalid provider, mode, chain profile or timeout.");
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
        finally{try{File.Delete(tmp);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){System.Diagnostics.Trace.TraceWarning("Delete temporary settings file: {0} (0x{1:X8})",ex.GetType().Name,ex.HResult);}}
    }
}
