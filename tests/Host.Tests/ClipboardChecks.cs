using System.Runtime.InteropServices;
using System.Text;
using Flow.Launcher.Plugin.YouTubeTranscript;

internal static class ClipboardChecks
{
    private static void Check(bool condition,string label){if(!condition)throw new Exception(label);}
    private static void Throws<T>(Action action) where T:Exception
    {
        try{action();}catch(T){return;}
        throw new Exception("Expected "+typeof(T).Name);
    }

    internal static async Task Run()
    {
        const string sample="Привет 🌍 中文\r\nSecond line";
        var encoded=NativeTextClipboard.EncodeText(sample);
        Check(encoded.SequenceEqual(Encoding.Unicode.GetBytes(sample+"\0")),"native clipboard UTF-16LE and terminator");
        Throws<ArgumentException>(()=>NativeTextClipboard.EncodeText("before\0after"));
        Throws<EncoderFallbackException>(()=>NativeTextClipboard.EncodeText("\uD800"));
        Check(new[]{0,5,33,170}.All(NativeTextClipboard.IsTransientOpenError)&&
              new[]{8,1400}.All(e=>!NativeTextClipboard.IsTransientOpenError(e)),"only transient acquisition errors retried");

        int opens=0,transfers=0;
        Check(NativeTextClipboard.WriteWithRetry(()=>++opens==3,()=>{transfers++;return true;},()=>true,default,delayMs:0)
            &&opens==3&&transfers==1,"retry acquisition, transfer once");
        opens=0;transfers=0;
        try
        {
            NativeTextClipboard.WriteWithRetry(()=>{opens++;return false;},()=>{transfers++;return true;},()=>true,default,3,0);
            throw new Exception("Busy clipboard did not fail");
        }
        catch(COMException ex) when(ex.HResult==NativeTextClipboard.CantOpen){}
        Check(opens==3&&transfers==0,"bounded contention does not empty clipboard");
        opens=0;transfers=0;
        Throws<InvalidOperationException>(()=>NativeTextClipboard.WriteWithRetry(()=>{opens++;throw new InvalidOperationException();},()=>{transfers++;return true;},()=>true,default,delayMs:0));
        Check(opens==1&&transfers==0,"permanent acquisition failure not retried");
        opens=0;transfers=0;
        Throws<COMException>(()=>NativeTextClipboard.WriteWithRetry(()=>{opens++;return true;},()=>{transfers++;throw new COMException("transfer",NativeTextClipboard.CantOpen);},()=>true,default,delayMs:0));
        Check(opens==1&&transfers==1,"transfer failure never repeated");
        opens=0;transfers=0;
        Check(!NativeTextClipboard.WriteWithRetry(()=>{opens++;return false;},()=>{transfers++;return true;},()=>opens==0,default,delayMs:0)&&opens==1&&transfers==0,"supersession stops acquisition retries");
        using var cancelled=new CancellationTokenSource();
        cancelled.Cancel();
        Throws<OperationCanceledException>(()=>NativeTextClipboard.WriteWithRetry(()=>throw new Exception("Unexpected acquisition"),()=>true,()=>true,cancelled.Token));
        int ui=Environment.CurrentManagedThreadId;
        Check(await NativeTextClipboard.RunStaAsync(()=>Thread.CurrentThread.GetApartmentState()==ApartmentState.STA&&Environment.CurrentManagedThreadId!=ui),"worker is STA and not dispatcher");
        try{await NativeTextClipboard.RunStaAsync<bool>(()=>throw new InvalidOperationException("fixture"));throw new Exception("Worker error lost");}
        catch(InvalidOperationException ex) when(ex.Message=="fixture"){}
    }
}
