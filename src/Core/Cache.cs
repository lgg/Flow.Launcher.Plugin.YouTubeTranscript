using System.Text.Json;
namespace YouTubeTranscript.Core;
public sealed class Cache(string root)
{
    private readonly object diskGate = new();
    private string FileFor(string id)
    {
        if (!Video.ValidId(id)) throw new ArgumentException("Invalid video ID");
        return Path.Combine(root, id + ".json");
    }
    public Transcript? Read(string id)
    {
        var path = FileFor(id);
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var value = JsonSerializer.Deserialize<Transcript>(stream);
        return value != null && value.Id == id && !string.IsNullOrWhiteSpace(value.Text) ? value : throw new InvalidDataException("Invalid cached transcript.");
    }
    public void Save(Transcript item, CancellationToken token = default)
    {
        lock (diskGate) SaveCore(item,token);
    }
    private void SaveCore(Transcript item,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(item.Text)) throw new InvalidDataException("Empty transcript");
        Directory.CreateDirectory(root);
        var path = FileFor(item.Id);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { JsonSerializer.Serialize(stream, item); stream.Flush(true); }
            token.ThrowIfCancellationRequested();
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
    public string Export(string id)
    {
        lock(diskGate) return ExportCore(id);
    }
    private string ExportCore(string id)
    {
        var item=Read(id)??throw new InvalidOperationException("Transcript no longer exists.");
        var path=Path.ChangeExtension(FileFor(id),".txt");
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,item.Text,new System.Text.UTF8Encoding(false));File.Move(tmp,path,true);return path;}
        finally{File.Delete(tmp);}
    }
    public void Delete(string id)
    {
        lock(diskGate){var path=FileFor(id);File.Delete(Path.ChangeExtension(path,".txt"));File.Delete(path);}
    }
    public IEnumerable<string> Ids() => Directory.Exists(root)
        ? Directory.EnumerateFiles(root, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Where(Video.ValidId)
        : Enumerable.Empty<string>();
}