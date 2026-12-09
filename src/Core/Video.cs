using System.Text.RegularExpressions;
namespace YouTubeTranscript.Core;
public static class Video
{
    public static bool ValidId(string? value) => value != null && Regex.IsMatch(value, @"\A[A-Za-z0-9_-]{11}\z", RegexOptions.CultureInvariant);
    public static string? Parse(string? input)
    {
        if(string.IsNullOrWhiteSpace(input))return null;
        input = input.Trim();
        if (ValidId(input)) return input;
        if (input.Length > 4096 || !Uri.TryCreate(input, UriKind.Absolute, out var u) || u.Scheme != "https" || !u.IsDefaultPort || u.UserInfo.Length != 0) return null;
        var parts = u.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? id = null;
        if (u.Host == "youtu.be" && parts.Length == 1) id = parts[0];
        else if (u.Host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "music.youtube.com")
        {
            if (parts is ["watch"])
            {
                var values = u.Query.TrimStart('?').Split('&').Where(p => p.StartsWith("v=", StringComparison.Ordinal)).ToArray();
                if (values.Length == 1) id = Uri.UnescapeDataString(values[0][2..]);
            }
            else if (parts.Length == 2 && parts[0] is "shorts" or "live" or "embed") id = parts[1];
        }
        return ValidId(id) ? id : null;
    }
    public static string Url(string id) => ValidId(id) ? "https://www.youtube.com/watch?v=" + id : throw new ArgumentException("Invalid video ID");
}