using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace YouTubeTranscript.Core;

internal static class TranscriptFormats
{
    private static readonly Regex ParagraphStart=new(@"^\[(?:\d+:\d{2}(?::\d{2})?)\][ \t]+(?=\S)",RegexOptions.CultureInvariant);
    internal static bool ValidSeconds(double value)=>double.IsFinite(value)&&value>=0&&value<=TimeSpan.MaxValue.TotalSeconds-1;
    internal static string Stamp(double seconds)
    {
        if(!ValidSeconds(seconds))throw new ProviderException("Invalid caption timestamp.");
        var t=TimeSpan.FromMilliseconds(Math.Round(seconds*1000,MidpointRounding.AwayFromZero));
        return string.Create(CultureInfo.InvariantCulture,$"[{(long)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds:000}]");
    }
    internal static void Append(StringBuilder output,string value,string separator)
    {
        if((long)output.Length+value.Length+(output.Length>0?separator.Length:0)>Cache.MaxCharacters)
            throw new ProviderException("Transcript exceeds the storage limit.");
        if(output.Length>0)output.Append(separator);
        output.Append(value);
    }
    internal static (string Plain,string? Timed) ParseMarkdown(string body,CancellationToken token=default)
    {
        var plain=new StringBuilder();var timed=new StringBuilder();
        bool started=false,hasTimes=true;
        double previous=-1;
        using var reader=new StringReader(body);
        string? line;
        while((line=reader.ReadLine())!=null)
        {
            token.ThrowIfCancellationRequested();
            var match=ParagraphStart.Match(line);
            if(match.Success)
            {
                started=true;
                var clock=line[1..line.IndexOf(']')].Split(':');
                var parts=new List<long>();
                foreach(var field in clock)if(long.TryParse(field,NumberStyles.None,CultureInfo.InvariantCulture,out long n))parts.Add(n);
                double seconds=parts.Aggregate(0d,(a,b)=>a*60+b);
                if(parts.Count!=clock.Length||parts[^1]>59||(parts.Count==3&&parts[1]>59)||!ValidSeconds(seconds)||seconds<previous)hasTimes=false;
                else previous=seconds;
                plain.Append(line.AsSpan(match.Length));
                timed.Append(line);
            }
            else if(started){plain.Append(line);timed.Append(line);}
            else continue;
            plain.Append('\n');timed.Append('\n');
        }
        var a=plain.ToString().TrimEnd('\n');var b=timed.ToString().TrimEnd('\n');
        if(!started||string.IsNullOrWhiteSpace(a)||a.Length>Cache.MaxCharacters||b.Length>Cache.MaxCharacters)
            throw new ProviderException("Response has no valid transcript paragraphs.");
        return(a,hasTimes?b:null);
    }
    internal static Transcript UpgradeLegacy(Transcript value)
    {
        // Old Markdown records retained the original timestamps. Other legacy adapters did not.
        if(value.TimestampedText==null&&value.Source=="YouTube Transcript AI"&&value.Text.StartsWith("# Transcript:",StringComparison.Ordinal))
        {
            try
            {
                var (plain,timed)=ParseMarkdown(value.Text);
                return value with {Text=plain,TimestampedText=timed};
            }
            catch(ProviderException){return value;}
        }
        return value;
    }
}
