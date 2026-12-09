using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Flow.Launcher.Plugin.YouTubeTranscript;

internal static class NativeTextClipboard
{
    private const uint UnicodeText=13;
    private const uint Moveable=0x0002;
    internal const int CantOpen=unchecked((int)0x800401D0);
    private static readonly Encoding Utf16=new UnicodeEncoding(false,false,true);

    [DllImport("user32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll",SetLastError=true)]
    private static extern IntPtr SetClipboardData(uint format,IntPtr memory);

    [DllImport("user32.dll",SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll",EntryPoint="CreateWindowExW",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    private static extern IntPtr CreateWindow(uint exStyle,string className,string title,uint style,
        int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr parameter);

    [DllImport("user32.dll")]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern IntPtr GlobalAlloc(uint flags,UIntPtr size);

    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern IntPtr GlobalLock(IntPtr memory);

    [DllImport("kernel32.dll")]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr memory);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalFree(IntPtr memory);

    internal static byte[] EncodeText(string text)
    {
        if(text.Contains('\0'))throw new ArgumentException("Clipboard text contains an embedded null.",nameof(text));
        var bytes=new byte[checked((text.Length+1)*2)];
        Utf16.GetBytes(text.AsSpan(),bytes.AsSpan(0,bytes.Length-2));
        return bytes;
    }

    internal static Task<T> RunStaAsync<T>(Func<T> operation)
    {
        var completion=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=new Thread(()=>{
            try{completion.TrySetResult(operation());}
            catch(OperationCanceledException ex){completion.TrySetCanceled(ex.CancellationToken);}
            catch(Exception ex){completion.TrySetException(ex);}
        }){IsBackground=true,Name="YouTube Transcript clipboard"};
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return completion.Task;
    }

    internal static bool IsTransientOpenError(int error)=>error is 0 or 5 or 33 or 170;

    internal static bool WriteWithRetry(Func<bool> tryOpen,Func<bool> transfer,Func<bool> isCurrent,
        CancellationToken token,int attempts=8,int delayMs=100)
    {
        if(attempts<1)throw new ArgumentOutOfRangeException(nameof(attempts));
        if(delayMs<0)throw new ArgumentOutOfRangeException(nameof(delayMs));
        for(int i=0;i<attempts;i++)
        {
            token.ThrowIfCancellationRequested();
            if(!isCurrent())return false;
            if(tryOpen())return transfer();
            if(i+1<attempts&&token.WaitHandle.WaitOne(delayMs))token.ThrowIfCancellationRequested();
        }
        token.ThrowIfCancellationRequested();
        if(!isCurrent())return false;
        throw new COMException("Clipboard is busy.",CantOpen);
    }

    internal static bool SetText(string text,Func<bool> isCurrent,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!isCurrent())return false;
        var bytes=EncodeText(text);
        IntPtr memory=IntPtr.Zero,owner=IntPtr.Zero;
        try
        {
            // Complete the allocation before acquiring the clipboard. The owner window is
            // needed because EmptyClipboard with a null owner prevents SetClipboardData.
            memory=GlobalAlloc(Moveable,(UIntPtr)bytes.Length);
            if(memory==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            var pointer=GlobalLock(memory);
            if(pointer==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            try{Marshal.Copy(bytes,0,pointer,bytes.Length);}
            finally{GlobalUnlock(memory);}
            owner=CreateWindow(0,"STATIC","",0,0,0,0,0,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            if(owner==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());

            return WriteWithRetry(()=>{
                if(OpenClipboard(owner))return true;
                var error=Marshal.GetLastWin32Error();
                if(IsTransientOpenError(error))return false;
                throw new Win32Exception(error);
            },()=>{
                bool transferred=false;
                try
                {
                    token.ThrowIfCancellationRequested();
                    if(!isCurrent())return false;
                    if(!EmptyClipboard())throw new Win32Exception(Marshal.GetLastWin32Error());
                    if(SetClipboardData(UnicodeText,memory)==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
                    memory=IntPtr.Zero; // The system owns this allocation after a successful transfer.
                    transferred=true;
                    return true;
                }
                finally
                {
                    if(!CloseClipboard()&&transferred)throw new Win32Exception(Marshal.GetLastWin32Error());
                }
            },isCurrent,token);
        }
        finally
        {
            if(memory!=IntPtr.Zero)GlobalFree(memory);
            if(owner!=IntPtr.Zero)DestroyWindow(owner);
        }
    }
}
