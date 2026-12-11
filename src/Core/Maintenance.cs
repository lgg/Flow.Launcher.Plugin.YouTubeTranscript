using System.Diagnostics;

namespace YouTubeTranscript.Core;

internal static class Maintenance
{
    internal static void Report(Action<string,Exception>? diagnostic,string operation,Exception ex)
    {
        if(diagnostic==null){Trace.TraceWarning("{0}: {1} (0x{2:X8})",operation,ex.GetType().Name,ex.HResult);return;}
        try{diagnostic(operation,ex);}
        catch(Exception failure){Trace.TraceWarning("{0}: diagnostic callback failed ({1}); original {2} (0x{3:X8})",operation,failure.GetType().Name,ex.GetType().Name,ex.HResult);}
    }
    internal static async Task DeleteDirectoryAsync(string path,Action<string,Exception>? diagnostic)
    {
        for(int i=0;;i++)
        {
            try{Directory.Delete(path,true);return;}
            catch(DirectoryNotFoundException){return;}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                if(i==2){Report(diagnostic,"Delete temporary audio directory",ex);return;}
                await Task.Delay(150*(i+1)).ConfigureAwait(false);
            }
        }
    }
}
