using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Flow.Launcher.Plugin.YouTubeTranscript;

internal sealed class TranscriptWindow:Window
{
    internal TextBox Editor {get;}
    internal Button CopyButton {get;}
    internal TextBlock Status {get;}
    private readonly CancellationTokenSource closed=new();
    private readonly Func<string,CancellationToken,Task<bool>> copy;
    private readonly string original;
    private bool copying,pasting;
    private long editRevision;
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

    internal TranscriptWindow(string title,string text,bool timestamps,bool dark,Func<string,CancellationToken,Task<bool>> copy)
    {
        this.copy=copy;
        original=text;
        Title="YouTube Transcript — "+title;
        Width=800;Height=620;MinWidth=480;MinHeight=320;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        ShowInTaskbar=true;
        dark&=!SystemParameters.HighContrast;
        ThemeSupport.ApplyViewer(this,dark);
        var foreground=Foreground;
        if(dark)SourceInitialized+=(_,_)=>{
            int value=1;var hwnd=new WindowInteropHelper(this).Handle;
            if(DwmSetWindowAttribute(hwnd,20,ref value,sizeof(int))!=0)DwmSetWindowAttribute(hwnd,19,ref value,sizeof(int));
        };
        var grid=new Grid{Margin=new Thickness(16)};
        grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        grid.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        grid.Children.Add(new TextBlock{Text=(timestamps?"With timestamps":"Without timestamps")+" · Temporary edits only. Closing this window discards edits.",TextWrapping=TextWrapping.Wrap,Foreground=foreground,Margin=new Thickness(0,0,0,12)});
        Editor=new TextBox{Text=text,AcceptsReturn=true,AcceptsTab=true,TextWrapping=TextWrapping.Wrap,
            FontFamily=new FontFamily("Segoe UI"),FontSize=14,Padding=new Thickness(10),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            UndoLimit=20};
        ThemeSupport.AttachEditorMenu(this,Editor);
        Grid.SetRow(Editor,1);grid.Children.Add(Editor);
        var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        Button Make(string label)=>new(){Content=label,Margin=new Thickness(8,0,0,0)};
        CopyButton=Make("Copy all");CopyButton.Click+=async(_,_)=>await CopyText(false,false);
        var reset=Make("Reset edits");reset.Click+=(_,_)=>{Editor.IsUndoEnabled=false;Editor.Text=original;Editor.IsUndoEnabled=true;Status.Text="Original text restored.";};
        var close=Make("Close");close.Click+=(_,_)=>Close();
        buttons.Children.Add(CopyButton);buttons.Children.Add(reset);buttons.Children.Add(close);
        DockPanel.SetDock(buttons,Dock.Right);footer.Children.Add(buttons);
        Status=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=foreground,VerticalAlignment=VerticalAlignment.Center};
        footer.Children.Add(Status);Grid.SetRow(footer,2);grid.Children.Add(footer);
        Content=grid;
        Editor.TextChanged+=(_,_)=>editRevision++;
        Editor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste,async(_,e)=>{e.Handled=true;await PasteText();},(_,e)=>{e.CanExecute=!pasting;e.Handled=true;}));
        Editor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy,async(_,e)=>{e.Handled=true;await CopyText(true,false);},(_,e)=>{e.CanExecute=!copying&&Editor.SelectionLength>0;e.Handled=true;}));
        Editor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Cut,async(_,e)=>{e.Handled=true;await CopyText(true,true);},(_,e)=>{e.CanExecute=!copying&&Editor.SelectionLength>0;e.Handled=true;}));
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
        Closed+=(_,_)=>closed.Cancel();
    }

    private async Task PasteText()
    {
        if(pasting||closed.IsCancellationRequested)return;
        long revision=editRevision;int start=Editor.SelectionStart,length=Editor.SelectionLength;
        pasting=true;
        try
        {
            var text=await NativeTextClipboard.RunStaAsync(()=>Clipboard.GetText(TextDataFormat.UnicodeText));
            if(text.Length>0&&!closed.IsCancellationRequested&&revision==editRevision&&start==Editor.SelectionStart&&length==Editor.SelectionLength)
                Editor.SelectedText=text;
        }
        catch(Exception){if(!closed.IsCancellationRequested)Status.Text="Clipboard unavailable. Try again.";}
        finally{pasting=false;}
    }

    internal async Task CopyText(bool selection,bool cut)
    {
        if(copying||closed.IsCancellationRequested)return;
        var text=selection?Editor.SelectedText:Editor.Text;
        if(text.Length==0)return;
        int start=Editor.SelectionStart,length=Editor.SelectionLength;
        var before=cut?Editor.Text:null;
        copying=true;CopyButton.IsEnabled=false;Status.Text="Copying…";
        try
        {
            if(await copy(text,closed.Token))
            {
                if(closed.IsCancellationRequested)return;
                if(cut&&Editor.Text==before&&Editor.SelectionStart==start&&Editor.SelectionLength==length)Editor.SelectedText="";
                Status.Text="Copied.";
            }
            else if(!closed.IsCancellationRequested)Status.Text="Copy superseded.";
        }
        catch(OperationCanceledException) when(closed.IsCancellationRequested){}
        catch(Exception){if(!closed.IsCancellationRequested)Status.Text="Clipboard unavailable. Try again.";}
        finally
        {
            copying=false;
            if(!closed.IsCancellationRequested){CopyButton.IsEnabled=true;CommandManager.InvalidateRequerySuggested();}
        }
    }

    internal static Task ShowIndependentAsync(string title,string text,bool timestamps,bool dark,Func<string,CancellationToken,Task<bool>> copy,CancellationToken lifetime,Action<TranscriptWindow>? shown=null)
    {
        var completion=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            try
            {
                if(lifetime.IsCancellationRequested){completion.TrySetResult();return;}
                var dispatcher=Dispatcher.CurrentDispatcher;
                var window=new TranscriptWindow(title,text,timestamps,dark,copy);
                window.Closed+=(_,_)=>dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                using var registration=lifetime.Register(()=>{
                    if(!dispatcher.HasShutdownStarted)dispatcher.BeginInvoke(new Action(()=>{if(window.IsVisible)window.Close();}));
                });
                if(lifetime.IsCancellationRequested){window.Close();completion.TrySetResult();return;}
                try
                {
                    window.Show();
                    shown?.Invoke(window);
                    Dispatcher.Run();
                }
                finally{if(window.IsVisible)window.Close();}
                completion.TrySetResult();
            }
            catch(Exception ex){completion.TrySetException(ex);}
        }){IsBackground=true,Name="YouTube Transcript viewer"};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
