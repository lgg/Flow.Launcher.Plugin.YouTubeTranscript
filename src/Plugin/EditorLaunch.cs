using System.Diagnostics;
using System.IO;
using YouTubeTranscript.Core;

namespace Flow.Launcher.Plugin.YouTubeTranscript;

internal static class EditorLaunch
{
    internal static ProcessStartInfo Create(Settings settings,string path)
    {
        if(settings.ViewerMode=="System default")return new(path){UseShellExecute=true};
        if(settings.ViewerMode!="Custom executable"||!Path.IsPathFullyQualified(settings.EditorPath)||
            !File.Exists(settings.EditorPath)||!string.Equals(Path.GetExtension(settings.EditorPath),".exe",StringComparison.OrdinalIgnoreCase))
            throw new ProviderException("Configure an existing text editor executable.");
        var info=new ProcessStartInfo(settings.EditorPath){UseShellExecute=false};
        info.ArgumentList.Add(path);
        return info;
    }
}
