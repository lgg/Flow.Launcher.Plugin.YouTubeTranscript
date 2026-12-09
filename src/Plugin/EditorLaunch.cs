using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using YouTubeTranscript.Core;

namespace Flow.Launcher.Plugin.YouTubeTranscript;

internal static class EditorLaunch
{
    internal static async Task OpenAsync(Settings settings,Func<Task> builtIn,Action external,Action<Exception> fallback,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(Settings.NormalizeViewer(settings.ViewerMode)!="Built-in")
        {
            try{external();return;}
            catch(Exception ex) when(ex is Win32Exception or ProviderException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {token.ThrowIfCancellationRequested();fallback(ex);}
        }
        token.ThrowIfCancellationRequested();
        await builtIn().ConfigureAwait(false);
    }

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
