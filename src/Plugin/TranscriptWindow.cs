using System.Windows;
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
    private bool copying;

    internal TranscriptWindow(string title,string text,bool timestamps,bool dark,Func<string,CancellationToken,Task<bool>> copy)
    {
        this.copy=copy;
        original=text;
        Title="YouTube Transcript — "+title;
        Width=800;Height=620;MinWidth=480;MinHeight=320;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        ShowInTaskbar=true;
        dark&=!SystemParameters.HighContrast;
        Brush Color(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        var background=dark?Color("#202124"):SystemColors.WindowBrush;
        var foreground=dark?Color("#E8EAED"):SystemColors.WindowTextBrush;
        var surface=dark?Color("#17181A"):SystemColors.WindowBrush;
        var border=dark?Color("#4B4D52"):SystemColors.ActiveBorderBrush;
        Background=background;Foreground=foreground;
        Resources[SystemColors.WindowBrushKey]=surface;
        Resources[SystemColors.WindowTextBrushKey]=foreground;
        Resources[SystemColors.ControlBrushKey]=dark?Color("#303238"):SystemColors.ControlBrush;
        Resources[SystemColors.ControlTextBrushKey]=foreground;
        var grid=new Grid{Margin=new Thickness(16)};
        grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        grid.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        grid.Children.Add(new TextBlock{Text=(timestamps?"With timestamps":"Without timestamps")+" · Temporary edits only. Closing this window discards edits.",TextWrapping=TextWrapping.Wrap,Foreground=foreground,Margin=new Thickness(0,0,0,12)});
        Editor=new TextBox{Text=text,AcceptsReturn=true,AcceptsTab=true,TextWrapping=TextWrapping.Wrap,
            Background=surface,Foreground=foreground,CaretBrush=foreground,BorderBrush=border,
            FontFamily=new FontFamily("Segoe UI"),FontSize=14,Padding=new Thickness(10),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            UndoLimit=20};
        Grid.SetRow(Editor,1);grid.Children.Add(Editor);
        var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        Button Make(string label)=>new(){Content=label,Padding=new Thickness(12,6,12,6),Margin=new Thickness(8,0,0,0),Foreground=foreground,Background=Resources[SystemColors.ControlBrushKey] as Brush,BorderBrush=border};
        CopyButton=Make("Copy all");CopyButton.Click+=async(_,_)=>await CopyText(false,false);
        var reset=Make("Reset edits");reset.Click+=(_,_)=>{Editor.Text=original;Editor.ClearUndo();Status.Text="Original text restored.";};
        var close=Make("Close");close.Click+=(_,_)=>Close();
        buttons.Children.Add(CopyButton);buttons.Children.Add(reset);buttons.Children.Add(close);
        DockPanel.SetDock(buttons,Dock.Right);footer.Children.Add(buttons);
        Status=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=foreground,VerticalAlignment=VerticalAlignment.Center};
        footer.Children.Add(Status);Grid.SetRow(footer,2);grid.Children.Add(footer);
        Content=grid;
        Editor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy,async(_,e)=>{e.Handled=true;await CopyText(true,false);},(_,e)=>{e.CanExecute=!copying&&Editor.SelectionLength>0;e.Handled=true;}));
        Editor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Cut,async(_,e)=>{e.Handled=true;await CopyText(true,true);},(_,e)=>{e.CanExecute=!copying&&Editor.SelectionLength>0;e.Handled=true;}));
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
        Closed+=(_,_)=>closed.Cancel();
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

    internal static void ShowIndependent(string title,string text,bool timestamps,bool dark,Func<string,CancellationToken,Task<bool>> copy,CancellationToken lifetime,Action<Exception> onError)
    {
        var thread=new Thread(()=>{
            try
            {
                if(lifetime.IsCancellationRequested)return;
                var dispatcher=Dispatcher.CurrentDispatcher;
                var window=new TranscriptWindow(title,text,timestamps,dark,copy);
                window.Closed+=(_,_)=>dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                using var registration=lifetime.Register(()=>{
                    if(!dispatcher.HasShutdownStarted)dispatcher.BeginInvoke(new Action(()=>{if(window.IsVisible)window.Close();}));
                });
                if(lifetime.IsCancellationRequested)return;
                window.Show();
                Dispatcher.Run();
            }
            catch(Exception ex){onError(ex);}
        }){IsBackground=true,Name="YouTube Transcript viewer"};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
}
