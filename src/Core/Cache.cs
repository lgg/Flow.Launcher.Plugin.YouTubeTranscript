using System.Text;
using System.Text.Json;

namespace YouTubeTranscript.Core;
public sealed record TranscriptSummary(string Id,string Source,string Language,int Characters,DateTimeOffset Created,string? Title,bool HasTimestamps=false);
public sealed class Cache(string root,Action<string,Exception>? diagnostic=null)
{
    private readonly object diskGate = new();
    private void Report(string operation,Exception ex)=>Maintenance.Report(diagnostic,operation,ex);
    public const int MaxCharacters = 64 * 1024 * 1024;
    private const long MaxCacheBytes = 12L * MaxCharacters + 1024 * 1024;

    // Hex encoding distinguishes case-sensitive video IDs on Windows filesystems.
    public static string FileKey(string id)
    {
        if (!Video.ValidId(id)) throw new ArgumentException("Invalid video ID");
        return Convert.ToHexString(Encoding.ASCII.GetBytes(id)).ToLowerInvariant();
    }
    private string FileFor(string id)=>Path.Combine(root,FileKey(id)+".json");
    private string LegacyFor(string id)=>Path.Combine(root,id+".json");
    private sealed record IndexEntry(TranscriptSummary Summary,long Length,long LastWriteTicks,int Schema=0);
    private string IndexPath(string id) => Path.ChangeExtension(FileFor(id),".meta.json");
    public static TranscriptSummary Describe(Transcript t) => new(t.Id,t.Source,t.Language,t.Text.Length,t.Created,t.Title,t.TimestampedText!=null);
    internal static bool ValidText(string? text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>MaxCharacters||text.Contains('\0'))return false;
        try{_ = new UTF8Encoding(false,true).GetByteCount(text);return true;}
        catch(EncoderFallbackException){return false;}
    }
    public static bool IsValidTranscript(Transcript? value)=>value!=null&&Video.ValidId(value.Id)&&!string.IsNullOrWhiteSpace(value.Source)&&!string.IsNullOrWhiteSpace(value.Language)&&ValidText(value.Text)&&(value.TimestampedText==null||ValidText(value.TimestampedText));
    private static Transcript? ReadRecord(string path)
    {
        FileStream stream;
        try{stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);}
        catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
        using var owned=stream;
        if(stream.Length>MaxCacheBytes)throw new InvalidDataException("Cached transcript exceeds the storage limit.");
        var value=JsonSerializer.Deserialize<Transcript>(stream);
        return IsValidTranscript(value)
            ?TranscriptFormats.UpgradeLegacy(value!):throw new InvalidDataException("Invalid cached transcript.");
    }
    private static Transcript? ReadMatching(string path,string id)
    {
        var value=ReadRecord(path);
        if(value!=null&&value.Id!=id)throw new InvalidDataException("Mismatched cached transcript.");
        return value;
    }
    public Transcript? Read(string id)
    {
        var path=FileFor(id);
        try
        {
            var current=ReadMatching(path,id);
            if(current!=null)return current;
        }
        catch(Exception ex) when(ex is InvalidDataException or JsonException){}
        lock(diskGate)
        {
            Exception? invalid=null;
            try
            {
                var current=ReadMatching(path,id);
                if(current!=null)return current;
            }
            catch(Exception ex) when(ex is InvalidDataException or JsonException){invalid=ex;}
            var legacy=LegacyFor(id);
            var value=ReadRecord(legacy);
            if(value?.Id==id)
            {
                TryMigrate(legacy,id);
                return value;
            }
            if(invalid!=null)throw new InvalidDataException("Invalid cached transcript.",invalid);
            return null;
        }
    }
    private static void DeleteIfPresent(string path)
    {
        try{File.Delete(path);}
        catch(DirectoryNotFoundException){}
    }
    private static void DeleteDerived(string path)
    {
        DeleteIfPresent(Path.ChangeExtension(path,".meta.json"));
        DeleteIfPresent(Path.ChangeExtension(path,".txt"));
        DeleteIfPresent(Path.ChangeExtension(path,".timed.txt"));
    }
    private void TryDeleteExport(string path)
    {
        foreach(var extension in new[]{".txt",".timed.txt"})
            try{File.Delete(Path.ChangeExtension(path,extension));}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Report("Delete derived export",ex);}
    }
    private void TryMigrate(string legacy,string id)
    {
        var target=FileFor(id);
        try
        {
            Transcript? current;
            try{current=ReadMatching(target,id);}
            catch(Exception ex) when(ex is InvalidDataException or JsonException){current=null;}
            if(current!=null)
            {
                DeleteDerived(legacy);
                DeleteIfPresent(legacy);
                return;
            }
            // A valid legacy record can replace a damaged destination, never the reverse.
            DeleteIfPresent(IndexPath(id));
            File.Move(legacy,target,true);
            TryDeleteExport(target);
            DeleteDerived(legacy);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            Report("Migrate legacy transcript",ex);
        }
    }
    public TranscriptSummary? ReadSummary(string id)
    {
        lock(diskGate)
        {
            var path=FileFor(id);
            // A remaining legacy file may be the only readable record after a failed migration.
            if(File.Exists(path)&&!File.Exists(LegacyFor(id)))
            {
                var stat=new FileInfo(path);
                try
                {
                    var idx=IndexPath(id);
                    if(File.Exists(idx)&&new FileInfo(idx).Length<=65536)
                    {
                        var value=JsonSerializer.Deserialize<IndexEntry>(File.ReadAllText(idx));
                        if(value?.Schema==2&&value.Summary is {} summary && summary.Id==id && !string.IsNullOrWhiteSpace(summary.Source) && !string.IsNullOrWhiteSpace(summary.Language) && summary.Characters>0 && summary.Characters<=MaxCharacters
                           && value.Length==stat.Length && value.LastWriteTicks==stat.LastWriteTimeUtc.Ticks)return summary;
                    }
                }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){Report("Read derived index",ex);}
            }
            var item=Read(id);
            if(item==null)return null;
            var result=Describe(item);
            if(!File.Exists(LegacyFor(id)))TryIndex(result);
            return result;
        }
    }
    private void TryIndex(TranscriptSummary summary)
    {
        try
        {
            var stat=new FileInfo(FileFor(summary.Id));
            if(!stat.Exists)return;
            Atomic(IndexPath(summary.Id),stream=>JsonSerializer.Serialize(stream,new IndexEntry(summary,stat.Length,stat.LastWriteTimeUtc.Ticks,2)),default);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Report("Write derived index",ex);}
    }
    private void RemoveMatchingLegacy(string id)
    {
        var path=LegacyFor(id);
        Transcript? value;
        try{value=ReadRecord(path);}
        catch(Exception ex) when(ex is InvalidDataException or JsonException)
        {
            // A corrupt legacy file can be removed only by its actual filename.
            var exact=Directory.Exists(root)&&Directory.EnumerateFiles(root,"*.json").Any(x=>string.Equals(Path.GetFileName(x),id+".json",StringComparison.Ordinal));
            if(!exact)return;
            DeleteDerived(path);File.Delete(path);return;
        }
        if(value?.Id!=id)return;
        DeleteDerived(path);File.Delete(path);
    }
    public void Save(Transcript item, CancellationToken token = default)
    {
        lock (diskGate)
        {
            token.ThrowIfCancellationRequested();
            if (!IsValidTranscript(item))
                throw new InvalidDataException("Empty, oversized or invalid Unicode transcript.");
            Directory.CreateDirectory(root);
            var path=FileFor(item.Id);
            // Invalidate the summary before publishing a new record, including same-size rewrites.
            // A locked text export is independent of the authoritative JSON record.
            Atomic(path,stream=>JsonSerializer.Serialize(stream,item),token,()=>File.Delete(IndexPath(item.Id)));
            TryDeleteExport(path);
            TryIndex(Describe(item));
            // An inaccessible legacy entry cannot invalidate a committed new record.
            try{RemoveMatchingLegacy(item.Id);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Report("Remove legacy transcript",ex);}
        }
    }
    private void Atomic(string path,Action<FileStream> write,CancellationToken token,Action? beforeCommit=null)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { write(stream); stream.Flush(true); }
            token.ThrowIfCancellationRequested();
            beforeCommit?.Invoke();
            token.ThrowIfCancellationRequested();
            File.Move(temp, path, true);
        }
        finally { try{File.Delete(temp);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Report("Delete temporary cache file",ex);} }
    }
    public string Export(string id,bool timestamps=false)
    {
        lock(diskGate)
        {
            var item=Read(id)??throw new FileNotFoundException("Transcript no longer exists.");
            var text=item.SelectText(timestamps);
            var path=Path.ChangeExtension(FileFor(id),timestamps?".timed.txt":".txt");
            Atomic(path,stream=>{using var writer=new StreamWriter(stream,new UTF8Encoding(false),leaveOpen:true);writer.Write(text);},default);
            return path;
        }
    }
    public void Delete(string id)
    {
        lock(diskGate)
        {
            var path=FileFor(id);
            RemoveMatchingLegacy(id);
            DeleteDerived(path);
            DeleteIfPresent(path);
        }
    }
    public IEnumerable<string> Ids()
    {
        lock(diskGate)
        {
            var ids=new HashSet<string>(StringComparer.Ordinal);
            if(!Directory.Exists(root))return ids;
            foreach(var file in Directory.EnumerateFiles(root,"*.json").ToArray())
            {
                var name=Path.GetFileNameWithoutExtension(file);
                if(Video.ValidId(name))
                {
                    try
                    {
                        var legacy=ReadRecord(file);
                        if(legacy!=null){ids.Add(legacy.Id);TryMigrate(file,legacy.Id);}
                    }
                    catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException){ids.Add(name);}
                }
                else if(name.Length==22)
                {
                    try
                    {
                        var id=Encoding.ASCII.GetString(Convert.FromHexString(name));
                        if(Video.ValidId(id)&&FileKey(id)==name)ids.Add(id);
                    }
                    catch(FormatException){}
                }
            }
            return ids;
        }
    }
}
