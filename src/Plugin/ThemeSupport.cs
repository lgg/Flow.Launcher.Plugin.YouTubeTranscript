using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Flow.Launcher.Plugin.YouTubeTranscript;

internal static class ThemeSupport
{
    internal static bool IsDark(Brush? background,Brush? foreground)
    {
        if(SystemParameters.HighContrast)return false;
        static int Luminance(Color c)=>c.R*299+c.G*587+c.B*114;
        if(background is SolidColorBrush bg&&bg.Color.A>=128)return Luminance(bg.Color)<128000;
        if(foreground is SolidColorBrush fg&&fg.Color.A>=128)return Luminance(fg.Color)>128000;
        return Luminance(SystemColors.WindowColor)<128000;
    }

    internal static void ApplyViewer(Window window,bool dark)
    {
        dark&=!SystemParameters.HighContrast;
        Brush From(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        var surface=dark?From("#202124"):SystemColors.WindowBrush;
        var foreground=dark?From("#E8EAED"):SystemColors.WindowTextBrush;
        var border=dark?From("#60636B"):SystemColors.ActiveBorderBrush;
        window.Resources["Color02B"]=surface;
        window.Resources["Color05B"]=foreground;
        window.Resources["Color04B"]=foreground;
        window.Resources["Color14B"]=border;
        window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Flow.Launcher.Plugin.YouTubeTranscript;component/ThemeControls.xaml",UriKind.Relative)});
        window.Background=surface;window.Foreground=foreground;
    }

    internal static void AttachEditorMenu(FrameworkElement scope,Control editor,bool password=false)
    {
        var menu=new ContextMenu();
        // Popup windows have a separate visual tree; bind their palette to the actual editor.
        menu.SetBinding(Control.BackgroundProperty,new System.Windows.Data.Binding("PlacementTarget.Background"){Source=menu});
        menu.SetBinding(Control.ForegroundProperty,new System.Windows.Data.Binding("PlacementTarget.Foreground"){Source=menu});
        menu.SetBinding(Control.BorderBrushProperty,new System.Windows.Data.Binding("PlacementTarget.BorderBrush"){Source=menu});
        menu.Style=(Style)scope.FindResource(typeof(ContextMenu));
        void Add(string title,RoutedUICommand command,string gesture)
        {
            var item=new MenuItem{Header=title,Command=command,CommandTarget=editor,InputGestureText=gesture,Style=(Style)scope.FindResource(typeof(MenuItem))};
            item.SetBinding(Control.BackgroundProperty,new System.Windows.Data.Binding(nameof(Control.Background)){Source=editor});
            item.SetBinding(Control.ForegroundProperty,new System.Windows.Data.Binding(nameof(Control.Foreground)){Source=editor});
            menu.Items.Add(item);
        }
        if(!password)
        {
            Add("Undo",ApplicationCommands.Undo,"Ctrl+Z");
            Add("Redo",ApplicationCommands.Redo,"Ctrl+Y");
            Add("Cut",ApplicationCommands.Cut,"Ctrl+X");
            Add("Copy",ApplicationCommands.Copy,"Ctrl+C");
        }
        Add("Paste",ApplicationCommands.Paste,"Ctrl+V");
        Add("Select all",ApplicationCommands.SelectAll,"Ctrl+A");
        editor.ContextMenu=menu;
    }
}
