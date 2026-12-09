using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Flow.Launcher.Plugin.YouTubeTranscript;

internal static class ThemeChecks
{
    private static void Check(bool condition,string label){if(!condition)throw new Exception(label);}
    private static bool Same(Brush? first,Brush? second)=>first is SolidColorBrush a&&second is SolidColorBrush b&&a.Color==b.Color;
    private static T? Descendant<T>(DependencyObject root,string? name=null) where T:FrameworkElement
    {
        if(root is T match&&(name==null||match.Name==name))return match;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            if(Descendant<T>(VisualTreeHelper.GetChild(root,i),name) is {} child)return child;
        return null;
    }
    private static async Task Pump()=>await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    private static async Task VerifyCombo(ComboBox combo,Brush fg,Brush bg)
    {
        combo.BringIntoView();await Pump();
        combo.ApplyTemplate();
        var toggle=(ToggleButton)combo.Template.FindName("DropToggle",combo);
        toggle.ApplyTemplate();
        var frame=(Border)combo.Template.FindName("ComboChrome",combo);
        var chevron=(System.Windows.Shapes.Path)combo.Template.FindName("Chevron",combo);
        var selection=(ContentPresenter)combo.Template.FindName("SelectedContent",combo);
        Check(Same(frame.Background,bg)&&Same(combo.Foreground,fg)&&frame.BorderThickness.Left==1,"closed combo template uses palette and border");
        Check(frame.ActualWidth>=combo.ActualWidth-2&&toggle.ActualWidth>=frame.ActualWidth-4,"selector chrome and click target fill control");
        var arrow=chevron.TranslatePoint(new Point(0,0),combo);
        var label=selection.TranslatePoint(new Point(0,0),combo);
        Check(arrow.X>=combo.ActualWidth-32&&arrow.X+chevron.ActualWidth<=combo.ActualWidth&&label.X+selection.ActualWidth<=arrow.X,"chevron right of non-overlapping label");
        Check(toggle.Style==null&&toggle.OverridesDefaultStyle,"host toggle style cannot override selector layout");
        combo.IsDropDownOpen=true;
        try
        {
            await Pump();
            var popup=(Popup)combo.Template.FindName("PART_Popup",combo);
            Check(popup.IsOpen&&popup.Child is Border,"dropdown opens");
            var border=(Border)popup.Child;
            Check(Same(border.Background,bg),"popup surface uses theme");
            for(int i=0;i<combo.Items.Count;i++)
            {
                var item=(ComboBoxItem?)combo.ItemContainerGenerator.ContainerFromIndex(i);
                Check(item!=null,"dropdown item realized");
                item!.ApplyTemplate();
                var itemFrame=(Border)item.Template.FindName("ItemFrame",item);
                Check(Same(itemFrame.Background,bg)&&Same(item.Foreground,fg),"dropdown item uses theme");
            }
        }
        finally{combo.IsDropDownOpen=false;await Pump();}
    }

    internal static async Task Run()
    {
        var panel=new SettingsPanel(new Settings(),_=>Task.CompletedTask);
        var host=new Window{Content=panel,Width=850,Height=700,ShowInTaskbar=false};
        var poison=new Style(typeof(ToggleButton));
        poison.Setters.Add(new Setter(Control.HorizontalAlignmentProperty,HorizontalAlignment.Left));
        poison.Setters.Add(new Setter(FrameworkElement.WidthProperty,12.0));
        host.Resources[typeof(ToggleButton)]=poison;
        host.Show();
        try
        {
            foreach(var (fg,bg) in new[]{(Brushes.Black,Brushes.White),(Brushes.White,Brushes.Black)})
            {
                panel.Resources["Color05B"]=fg;panel.Resources["Color04B"]=fg;
                panel.Resources["Color02B"]=bg;panel.Resources["Color14B"]=fg;
                panel.Resources["Color07B"]=bg;panel.Resources["Color00B"]=bg;
                panel.Resources["Color13B"]=fg;panel.Resources["Color15B"]=fg;
                panel.Resources["Color21B"]=bg;panel.Resources["CustomContextHover"]=bg;
                panel.ProviderTabs.SelectedIndex=0;
                await Pump();
                await VerifyCombo(panel.DefaultProvider,fg,bg);
                await VerifyCombo(panel.ViewerMode,fg,bg);
                panel.ProviderTabs.SelectedIndex=4;
                await Pump();
                await VerifyCombo(panel.LocalMode,fg,bg);
                panel.Endpoint.ApplyTemplate();
                Check(Same(((Border)panel.Endpoint.Template.FindName("Frame",panel.Endpoint)).Background,bg),"input template surface");
                panel.LocalKey.ApplyTemplate();
                Check(Same(((Border)panel.LocalKey.Template.FindName("Frame",panel.LocalKey)).Background,bg),"password template surface");
                panel.SaveButton.ApplyTemplate();
                Check(Same(((Border)panel.SaveButton.Template.FindName("Frame",panel.SaveButton)).Background,bg),"button template surface");
                var menu=panel.Endpoint.ContextMenu;
                menu.PlacementTarget=panel.Endpoint;menu.IsOpen=true;
                try
                {
                    await Pump();
                    menu.ApplyTemplate();
                    Check(Same(((Border)menu.Template.FindName("MenuFrame",menu)).Background,bg),"context menu surface");
                    Check(menu.Items.OfType<MenuItem>().All(item=>Same(item.Foreground,fg)&&Same(item.Background,bg)),"context menu item palette");
                }
                finally{menu.IsOpen=false;await Pump();}
            }
        }
        finally{host.Close();}
        foreach(bool dark in new[]{false,true})
        {
            var viewer=new TranscriptWindow("theme fixture",string.Join("\n",Enumerable.Repeat("Sample text",200)),false,dark,(_,_)=>Task.FromResult(true));
            viewer.Show();
            try
            {
                await Pump();viewer.Editor.ApplyTemplate();viewer.CopyButton.ApplyTemplate();
                var bg=(Brush)viewer.Resources["Color02B"];var fg=(Brush)viewer.Resources["Color05B"];
                Check(Same(viewer.Background,bg)&&Same(viewer.Editor.Foreground,fg),"viewer palette");
                Check(Same(((Border)viewer.Editor.Template.FindName("Frame",viewer.Editor)).Background,bg),"viewer editor template");
                Check(Same(((Border)viewer.CopyButton.Template.FindName("Frame",viewer.CopyButton)).Background,bg),"viewer button template");
                var scroll=Descendant<ScrollBar>(viewer.Editor);
                Check(scroll!=null,"viewer scrollbar exists");
                scroll!.ApplyTemplate();Check(scroll.Template.FindName("PART_Track",scroll) is Track&&Same(scroll.Background,bg),"viewer scrollbar palette");
                var menu=viewer.Editor.ContextMenu;menu.PlacementTarget=viewer.Editor;menu.IsOpen=true;
                try{await Pump();menu.ApplyTemplate();Check(Same(((Border)menu.Template.FindName("MenuFrame",menu)).Background,bg),"viewer context menu");}
                finally{menu.IsOpen=false;await Pump();}
            }
            finally{viewer.Close();}
        }
        int builtin=0,external=0,fallback=0;
        Task Builtin(){builtin++;return Task.CompletedTask;}
        void External()=>external++;
        void Fallback(Exception _)=>fallback++;
        await EditorLaunch.OpenAsync(new Settings(),Builtin,External,Fallback,default);
        await EditorLaunch.OpenAsync(new Settings{ViewerMode="unknown"},Builtin,External,Fallback,default);
        Check(builtin==2&&external==0&&fallback==0,"default and invalid viewer route");
        await EditorLaunch.OpenAsync(new Settings{ViewerMode="System default"},Builtin,External,Fallback,default);
        await EditorLaunch.OpenAsync(new Settings{ViewerMode="Custom executable"},Builtin,External,Fallback,default);
        Check(builtin==2&&external==2&&fallback==0,"explicit external viewer honored exactly once");
        await EditorLaunch.OpenAsync(new Settings{ViewerMode="Custom executable"},Builtin,()=>throw new System.ComponentModel.Win32Exception(),Fallback,default);
        Check(builtin==3&&fallback==1,"failed external viewer falls back exactly once");
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        try{await EditorLaunch.OpenAsync(new Settings(),Builtin,External,Fallback,cancelled.Token);throw new Exception("cancelled viewer opened");}
        catch(OperationCanceledException){}
        Check(builtin==3,"cancelled viewer not opened");
    }
}
