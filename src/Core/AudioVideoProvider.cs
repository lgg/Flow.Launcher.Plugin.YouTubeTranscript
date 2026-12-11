using System.Diagnostics;
namespace YouTubeTranscript.Core;
public sealed class AudioVideoProvider(SpeechEndpoint speech, string extractor, string ffmpeg, string source, Action<string> progress,Action<string,Exception>? diagnostic=null) : IVideoProvider
{
    private static string TrustedExe(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path) || !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            throw new ProviderException("Configure the absolute path to the trusted audio tool.");
        return path;
    }
    private static async Task Run(string path, string dir, IEnumerable<string> args, CancellationToken ct)
    {
        var info = new ProcessStartInfo(TrustedExe(path)){WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in args) info.ArgumentList.Add(arg);
        // Keep provider credentials out of audio tool process environments.
        foreach(var key in info.Environment.Keys.Where(k=>k.Contains("API_KEY",StringComparison.OrdinalIgnoreCase)||k.Contains("TOKEN",StringComparison.OrdinalIgnoreCase)||k.Contains("SECRET",StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(key);
        using var process=Process.Start(info)??throw new ProviderException("Could not start audio tool.");
        var stdout=process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        var stderr=process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        try{await process.WaitForExitAsync(ct);await Task.WhenAll(stdout,stderr).WaitAsync(ct);}
        catch(OperationCanceledException)
        {
            try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}
            catch(System.ComponentModel.Win32Exception){throw new ProviderException("Could not stop the audio tool. Check its process in Task Manager.");}
            try{await Task.WhenAll(process.WaitForExitAsync(CancellationToken.None),stdout,stderr).WaitAsync(TimeSpan.FromSeconds(15));}
            catch(TimeoutException){throw new ProviderException("Audio tool did not shut down after cancellation.");}
            throw;
        }
        if(process.ExitCode!=0)throw new ProviderException("Audio tool failed. Check the configured tool, video availability and disk space.");
    }
    public async Task<Transcript> GetAsync(string id,CancellationToken ct)
    {
        _=TrustedExe(extractor);_=TrustedExe(ffmpeg);
        var url=Video.Url(id);
        var dir=Path.Combine(Path.GetTempPath(),"FlowYT-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            progress("Fetching audio");
            await Run(extractor,dir,["--ignore-config","--no-playlist","--no-progress","--match-filter","!is_live & !is_upcoming","--socket-timeout","30","--retries","2","--max-filesize","2G","-f","bestaudio","-o","audio.%(ext)s","--",url],ct);
            var file=Directory.GetFiles(dir,"audio.*").SingleOrDefault(p=>!p.EndsWith(".part",StringComparison.OrdinalIgnoreCase))??throw new ProviderException("No audio was downloaded.");
            if(new FileInfo(file).Length>2L*1024*1024*1024)throw new ProviderException("Audio exceeds 2 GiB safety limit.");
            progress("Preparing audio chunks");
            await Run(ffmpeg,dir,["-nostdin","-hide_banner","-loglevel","error","-i",file,"-vn","-ac","1","-ar","16000","-c:a","libmp3lame","-b:a","64k","-f","segment","-segment_time","600","-reset_timestamps","1","chunk-%05d.mp3"],ct);
            var chunks=Directory.GetFiles(dir,"chunk-*.mp3").OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            if(chunks.Length==0)throw new ProviderException("No audio chunks.");
            var text=new List<string>();
            long characters=0;
            for(int i=0;i<chunks.Length;i++)
            {
                progress($"Recognizing audio: {i+1}/{chunks.Length}");
                if(new FileInfo(chunks[i]).Length>24_000_000)throw new ProviderException("Audio chunk exceeds upload limit.");
                await using var audio=File.OpenRead(chunks[i]);
                var part=await speech.TranscribeAsync(audio,Path.GetFileName(chunks[i]),ct);
                if(string.IsNullOrWhiteSpace(part))continue;
                characters+=part.Length+(text.Count>0?2L:0L);
                if(characters>Cache.MaxCharacters)throw new ProviderException("Transcript exceeds the storage safety limit.");
                text.Add(part);
            }
            if(text.Count==0)throw new ProviderException("No speech detected.");
            return new(id,source,"auto",string.Join("\n\n",text),DateTimeOffset.UtcNow);
        }
        finally{await Maintenance.DeleteDirectoryAsync(dir,diagnostic).ConfigureAwait(false);}
    }
}