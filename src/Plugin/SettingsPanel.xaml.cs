using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using Microsoft.Win32;
using YouTubeTranscript.Core;

namespace Flow.Launcher.Plugin.YouTubeTranscript;

internal partial class SettingsPanel : ScrollViewer
{
    private sealed record ProviderOption(string Id, string Name);
    private static readonly ProviderOption[] Options =
    [
        new("TubeTranscript.com", "TubeTranscript.com"),
        new("Transcript AI", "YouTube Transcript AI"),
        new("YTTranscript.ai", "YTTranscript.ai"),
        new("Local endpoint", "Local / self-hosted")
    ];
    private readonly Func<Settings, Task> save;
    private Settings saved;
    private bool initializing = true;
    private bool aiUnreadable, ytUnreadable, localUnreadable;

    public SettingsPanel(Settings cfg, Func<Settings, Task> save)
    {
        this.save = save;
        saved = cfg;
        InitializeComponent();
        foreach(var field in new Control[]{EditorPath,Endpoint,Model,Extractor,Ffmpeg})ThemeSupport.AttachEditorMenu(this,field);
        foreach(var field in new[]{AiKey,YtKey,LocalKey})ThemeSupport.AttachEditorMenu(this,field,true);
        DefaultProvider.ItemsSource = Options;
        DefaultProvider.SelectedValue = cfg.Provider;
        ViewerMode.ItemsSource = new[] { "Built-in", "System default", "Custom executable" };
        ViewerMode.SelectedItem = Settings.NormalizeViewer(cfg.ViewerMode);
        EditorPath.Text = cfg.EditorPath;
        LocalMode.ItemsSource = new[] { "URL-to-text", "OpenAI audio" };
        LocalMode.SelectedItem = cfg.LocalMode;
        Endpoint.Text = cfg.LocalEndpoint;
        Model.Text = cfg.LocalModel;
        Extractor.Text = cfg.Extractor;
        Ffmpeg.Text = cfg.Ffmpeg;
        aiUnreadable = !LoadKey(AiKey, AiKeyWarning, cfg.TranscriptAiKey);
        ytUnreadable = !LoadKey(YtKey, YtKeyWarning, cfg.YtTranscriptKey);
        localUnreadable = !LoadKey(LocalKey, LocalKeyWarning, cfg.LocalKey);
        ProviderTabs.SelectedIndex = 0;
        initializing = false;
        UpdateProvider();
        UpdateLocalMode(false);
        UpdateViewerMode();
    }

    private static bool LoadKey(PasswordBox box, TextBlock warning, string encrypted)
    {
        try { box.Password = SettingsStore.Unprotect(encrypted); return true; }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            warning.Text = "Stored key could not be decrypted. Enter a replacement key.";
            warning.Visibility = Visibility.Visible;
            return false;
        }
    }

    private void ProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initializing) UpdateProvider();
    }

    private void UpdateProvider()
    {
        var option = DefaultProvider.SelectedItem as ProviderOption;
        bool dirty = option?.Id != saved.Provider;
        ActiveProviderText.Text = (dirty ? "Selected provider: " : "Default provider: ") + option?.Name +
            (dirty ? " · Save to apply" : "");
        StatusText.Text = dirty ? "Save settings to apply your selection." : "";
    }

    private void OpenProvider(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string index } && int.TryParse(index, out var i) &&
            i >= 1 && i < ProviderTabs.Items.Count) ProviderTabs.SelectedIndex = i;
    }

    private void UseDefault(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) DefaultProvider.SelectedValue = id;
    }

    private void ViewerModeChanged(object sender,SelectionChangedEventArgs e)
    {
        if(!initializing)UpdateViewerMode();
    }
    private void UpdateViewerMode()
    {
        EditorOptions.Visibility=(string?)ViewerMode.SelectedItem=="Custom executable"?Visibility.Visible:Visibility.Collapsed;
        if(!initializing&&!Equals(ViewerMode.SelectedItem,saved.ViewerMode))StatusText.Text="Save settings to apply your viewer selection.";
    }
    private void BrowseEditor(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Filter="Executable files (*.exe)|*.exe",CheckFileExists=true,Multiselect=false};
        if(dialog.ShowDialog()==true)EditorPath.Text=dialog.FileName;
    }

    private void LocalModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initializing) UpdateLocalMode(true);
    }

    private void UpdateLocalMode(bool switchEndpoint)
    {
        bool audio = (string?)LocalMode.SelectedItem == "OpenAI audio";
        if (switchEndpoint)
        {
            if (audio && Endpoint.Text == "http://127.0.0.1:8000/transcribe")
                Endpoint.Text = "http://127.0.0.1:8000/v1/audio/transcriptions";
            else if (!audio && Endpoint.Text == "http://127.0.0.1:8000/v1/audio/transcriptions")
                Endpoint.Text = "http://127.0.0.1:8000/transcribe";
        }
        LocalRequirements.Text = audio
            ? "Requires an OpenAI-compatible speech endpoint, model ID, yt-dlp and FFmpeg. Audio is sent to your configured server. Plain text only."
            : "Requires a URL-to-text server that receives the video URL and returns a completed transcript. No local audio tools needed. Optional timestampedText provides the timed variant.";
        ModelLabel.Text = audio ? "Model ID (required)" : "Model ID (optional)";
        AudioTools.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearLocalKey(object sender, RoutedEventArgs e)
    {
        LocalKey.Password = "";
        localUnreadable = false;
        LocalKeyWarning.Visibility = Visibility.Collapsed;
        StatusText.Text = "Save settings to remove the local API key.";
    }

    private void BrowseTool(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Executable files (*.exe)|*.exe", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog() != true) return;
        if (sender is Button { Tag: "extractor" }) Extractor.Text = dialog.FileName;
        else Ffmpeg.Text = dialog.FileName;
    }

    private void OpenLink(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try { using var process = Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception) { StatusText.Text = "Could not open the provider website."; }
    }

    private static bool IsAudioTool(string path) => Path.IsPathFullyQualified(path) && File.Exists(path) &&
        string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase);

    private static string StoreKey(string text, bool unreadable, string previous) =>
        unreadable && text.Length == 0 ? previous : SettingsStore.Protect(text);

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (!SaveButton.IsEnabled) return;
        SaveButton.IsEnabled = false;
        ProviderTabs.IsEnabled = false;
        StatusText.Text = "Saving…";
        string selected = DefaultProvider.SelectedValue as string ?? "";
        string mode = LocalMode.SelectedItem as string ?? "";
        string viewer=ViewerMode.SelectedItem as string ?? "",editor=EditorPath.Text.Trim();
        string ai = AiKey.Password.Trim(), yt = YtKey.Password.Trim(), local = LocalKey.Password.Trim();
        string endpoint = Endpoint.Text.Trim(), model = Model.Text.Trim(), extractor = Extractor.Text.Trim(), ffmpeg = Ffmpeg.Text.Trim();
        int errorTab = selected switch { "Transcript AI" => 2, "YTTranscript.ai" => 3, "Local endpoint" => 4, _ => 0 };
        try
        {
            var updated = await Task.Run(() =>
            {
                errorTab=0;
                if(viewer is not ("Built-in" or "System default" or "Custom executable")||(viewer=="Custom executable"&&!IsAudioTool(editor)))
                    throw new ProviderException("Select a viewer or an existing editor executable.");
                if (!Options.Any(option => option.Id == selected) || mode is not ("URL-to-text" or "OpenAI audio"))
                    throw new ProviderException("Select a provider and connection mode.");
                if (selected == "Transcript AI" || ai.Length > 0)
                { errorTab=2; _ = ProviderHttp.RequireKey(ai); }
                if (selected == "YTTranscript.ai" || yt.Length > 0)
                { errorTab=3; _ = ProviderHttp.RequireKey(yt); }
                if (local.Length > 0)
                { errorTab=4; _ = ProviderHttp.RequireKey(local); }
                errorTab = selected switch { "Transcript AI" => 2, "YTTranscript.ai" => 3, "Local endpoint" => 4, _ => 0 };
                if (selected == "Local endpoint")
                {
                    if (localUnreadable && local.Length == 0) throw new ProviderException("Enter a replacement local API key.");
                    if (mode == "URL-to-text") _ = LocalUrlProvider.ValidateEndpoint(endpoint);
                    else
                    {
                        _ = SpeechEndpoint.ValidateEndpoint(endpoint);
                        if (model.Length == 0 || !IsAudioTool(extractor) || !IsAudioTool(ffmpeg))
                            throw new ProviderException("Configure the model ID and existing yt-dlp and FFmpeg executables.");
                    }
                }
                return new Settings
                {
                    Provider = selected, ViewerMode=viewer,EditorPath=editor, LocalMode = mode, LocalEndpoint = endpoint, LocalModel = model,
                    Extractor = extractor, Ffmpeg = ffmpeg,
                    TranscriptAiKey = StoreKey(ai, aiUnreadable, saved.TranscriptAiKey),
                    YtTranscriptKey = StoreKey(yt, ytUnreadable, saved.YtTranscriptKey),
                    LocalKey = StoreKey(local, localUnreadable, saved.LocalKey)
                };
            });
            await save(updated);
            saved = updated;
            if (ai.Length > 0) { aiUnreadable = false; AiKeyWarning.Visibility = Visibility.Collapsed; }
            if (yt.Length > 0) { ytUnreadable = false; YtKeyWarning.Visibility = Visibility.Collapsed; }
            if (local.Length > 0) { localUnreadable = false; LocalKeyWarning.Visibility = Visibility.Collapsed; }
            UpdateProvider();
            StatusText.Text = "Settings saved.";
        }
        catch (ProviderException ex) { ProviderTabs.SelectedIndex = errorTab; StatusText.Text = ex.Message; }
        catch (InvalidDataException ex) { StatusText.Text = ex.Message; }
        catch (Exception) { StatusText.Text = "Could not save settings. Check local storage and try again."; }
        finally { ProviderTabs.IsEnabled = true; SaveButton.IsEnabled = true; }
    }
}
