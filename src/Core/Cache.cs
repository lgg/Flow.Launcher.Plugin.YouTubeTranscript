using System.Text;
using System.Text.Json;

namespace YouTubeTranscript.Core;
public sealed record TranscriptSummary(string Id,string Source,string Language,int Characters,DateTimeOffset Created,string? Title);
public sealed class Cache(string root)
{
    private readonly object diskGate = new();
    public const int MaxCharacters = 64 * 1024 * 1024;
    private const long MaxCacheBytes = 6L * MaxCharacters + 1024 * 1024;
    private string FileFor(string id)
    {
        if (!Video.ValidId(id)) throw new ArgumentException("Invalid video ID");
        return Path.Combine(root, id + ".json");
    }
    private sealed record IndexEntry(TranscriptSummary Summary,long Length,long LastWriteTicks);
    private string IndexPath(string id) => Path.ChangeExtension(FileFor(id),".meta.json");
    public static TranscriptSummary Describe(Transcript t) => new(t.Id,t.Source,t.Language,t.Text.Length,t.Created,t.Title);
    public Transcript? Read(string id)
    {
        var path = FileFor(id);
        FileStream stream;
        try{stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);}
        catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
        using var owned=stream;
        if(stream.Length>MaxCacheBytes)throw new InvalidDataException("Cached transcript exceeds the storage limit.");
        var value = JsonSerializer.Deserialize<Transcript>(stream);
        return value != null && value.Id == id && !string.IsNullOrWhiteSpace(value.Source) && !string.IsNullOrWhiteSpace(value.Language) && !string.IsNullOrWhiteSpace(value.Text) && value.Text.Length<=MaxCharacters
            ? value : throw new InvalidDataException("Invalid cached transcript.");
    }
    public TranscriptSummary? ReadSummary(string id)
    {
        lock(diskGate)
        {
            var path=FileFor(id);
            if(!File.Exists(path))return null;
            var stat=new FileInfo(path);
            try
            {
                var idx=IndexPath(id);
                if(File.Exists(idx)&&new FileInfo(idx).Length<=65536)
                {
                    var value=JsonSerializer.Deserialize<IndexEntry>(File.ReadAllText(idx));
                    if(value?.Summary is {} summary && summary.Id==id && !string.IsNullOrWhiteSpace(summary.Source) && !string.IsNullOrWhiteSpace(summary.Language) && summary.Characters>0 && summary.Characters<=MaxCharacters
                       && value.Length==stat.Length && value.LastWriteTicks==stat.LastWriteTimeUtc.Ticks)return summary;
                }
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){}
            var item=Read(id);
            if(item==null)return null;
            var result=Describe(item);
            TryIndex(result);
            return result;
        }
    }
    private void TryIndex(TranscriptSummary summary)
    {
        try
        {
            var stat=new FileInfo(FileFor(summary.Id));
            Atomic(IndexPath(summary.Id),stream=>JsonSerializer.Serialize(stream,new IndexEntry(summary,stat.Length,stat.LastWriteTimeUtc.Ticks)),default);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
    }
    public void Save(Transcript item, CancellationToken token = default)
    {
        lock (diskGate)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(item.Source) || string.IsNullOrWhiteSpace(item.Language) || string.IsNullOrWhiteSpace(item.Text) || item.Text.Length>MaxCharacters)
                throw new InvalidDataException("Empty or oversized transcript.");
            Directory.CreateDirectory(root);
            var path=FileFor(item.Id);
            // Stage the new record before invalidating derived files.
            Atomic(path,stream=>JsonSerializer.Serialize(stream,item),token,()=>{
                File.Delete(IndexPath(item.Id));
                File.Delete(Path.ChangeExtension(path,".txt"));
            });
            TryIndex(Describe(item));
        }
    }
    private static void Atomic(string path,Action<FileStream> write,CancellationToken token,Action? beforeCommit=null)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { write(stream); stream.Flush(true); }
            token.ThrowIfCancellationRequested();
            beforeCommit?.Invoke();
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
    public string Export(string id)
    {
        lock(diskGate)
        {
            var item=Read(id)??throw new FileNotFoundException("Transcript no longer exists.");
            var path=Path.ChangeExtension(FileFor(id),".txt");
            Atomic(path,stream=>{using var writer=new StreamWriter(stream,new UTF8Encoding(false),leaveOpen:true);writer.Write(item.Text);},default);
            return path;
        }
    }
    public void Delete(string id)
    {
        lock(diskGate)
        {
            var path=FileFor(id);
            File.Delete(Path.ChangeExtension(path,".txt"));
            File.Delete(IndexPath(id));
            File.Delete(path);
        }
    }
    public IEnumerable<string> Ids() => Directory.Exists(root)
        ? Directory.EnumerateFiles(root, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Where(Video.ValidId)
        : Enumerable.Empty<string>();
}