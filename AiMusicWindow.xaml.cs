using Bawami.Engine;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;

namespace Bawami;

public partial class AiMusicWindow : Window
{
    internal MidiSong? Song { get; private set; }
    internal byte[]? Midi { get; private set; }
    internal string SuggestedFileName { get; private set; } = "AI Generated Music";
    internal bool Strict { get; init; } = true;
    CancellationTokenSource? pending;
    CancellationTokenSource? listing;
    readonly Dictionary<AiProvider,string> recent = new();
    static readonly string[] ExampleThemes =
    {
        "Create a lively chiptune soundtrack for a race through a neon city.",
        "Compose a quiet piano and strings theme for a rainy evening.",
        "Write upbeat jazz with a playful saxophone solo.",
        "Make a heroic orchestral adventure led by bold brass.",
        "Create dreamy ambient electronic music with a slow, floating pulse.",
        "Write a funky bass and brass groove for a late-night dance floor.",
        "Compose warm acoustic folk with guitar, flute and hand percussion.",
        "Build a dark cinematic piece from suspense into relief.",
        "Create a bright game soundtrack with marimba, synth and percussion.",
        "Write a peaceful piano nocturne with a gentle, memorable melody.",
    };
    static readonly string[] ExampleDirections =
    {
        "Give it a clear opening, a contrasting middle, a memorable return, and a satisfying ending.",
        "Develop a distinct melody over varied accompaniment, with natural dynamics and clear phrasing.",
        "Build gradually, add a contrasting section, then finish with a strong cadence.",
        "Keep a steady moderate tempo, vary the rhythm, and leave room for each instrument.",
        "Make it instrumental, develop the main motif, and finish naturally without a long fade.",
    };
    static string[] LocalizedExamples() => ExampleThemes
        .SelectMany(theme => ExampleDirections.Select(direction =>
            Localization.T(theme) + " " + Localization.T(direction)))
        .ToArray();
    bool closed;
    public AiMusicWindow()
    {
        InitializeComponent();
        ControlTheme.SettingsCaption(this);
        // Pick once. The localized watermark doubles as the default request.
        var examples = LocalizedExamples();
        PromptExample.Text = examples[Random.Shared.Next(examples.Length)];
        Prompt.TextChanged += (_,_) => PromptExample.Visibility =
            string.IsNullOrWhiteSpace(Prompt.Text) ? Visibility.Visible : Visibility.Collapsed;
        Provider.ItemsSource = Enum.GetValues<AiProvider>();
        Provider.SelectionChanged += (_,_) =>
        {
            if (!IsLoaded) return;
            if (Provider.SelectedItem is AiProvider selected) AiProfiles.SetPreferred(selected);
            UpdateProfile();
        };
        Loaded += (_,_) => UpdateProfile();
        Provider.SelectedItem = AiProfiles.Preferred();
        Closed += (_,_) => { closed=true; listing?.Cancel(); pending?.Cancel(); };
    }

    void Refresh_Click(object sender, RoutedEventArgs e) => UpdateProfile();

    void ModelChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (Models.SelectedItem is not AiModel model || Provider.SelectedItem is not AiProvider provider)
        {
            ExtendedThinking.IsEnabled = false;
            ExtendedThinking.IsChecked = false;
            return;
        }
        UpdateThinkingState(model, provider);
        recent[provider] = model.Id;
        GenerateButton.IsEnabled = true;
        Status.Text = Localization.T("Blank input uses the example. API charges may apply.");
    }

    void UpdateThinkingState(AiModel? model, AiProvider? provider)
    {
        bool supported = model != null && provider.HasValue &&
            (model.SupportsExtendedThinking || AiCatalog.SupportsExtendedThinking(provider.Value, model.Id));
        ExtendedThinking.IsEnabled = supported;
        if (!supported) ExtendedThinking.IsChecked = false;
    }

    static string KeyFor(AiProvider provider, AiProfile profile) => profile.Key.Length > 0
        ? profile.Key : Environment.GetEnvironmentVariable(AiRequest.Variable(provider))?.Trim() ?? "";

    async void UpdateProfile()
    {
        if (closed || Provider.SelectedItem is not AiProvider selected) return;
        listing?.Cancel();
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        listing = request;
        Models.ItemsSource = null;
        Models.IsEnabled = GenerateButton.IsEnabled = false;
        ExtendedThinking.IsEnabled = false;
        ExtendedThinking.IsChecked = false;
        try
        {
            if (!AiProfiles.TryRead(selected, out var profile))
            {
                Status.Text = Localization.T("Cannot decrypt this profile. Remove it to start over.");
                return;
            }
            var key = KeyFor(selected,profile);
            if (string.IsNullOrWhiteSpace(key))
            {
                Status.Text = Localization.T("Add an API key in AI settings.");
                return;
            }
            Status.Text = Localization.T("Loading models…");
            // Keep provider setup, pagination, JSON parsing, filtering, and
            // sorting away from the WPF dispatcher, even for a fast response.
            await Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ContextIdle);
            var items = await Task.Run(
                () => AiCatalog.ListAsync(selected, key, request.Token), request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (closed || listing != request) return;
            Models.ItemsSource = items;
            Models.IsEnabled = items.Length > 0;
            Status.Text = Localization.T(items.Length == 0 ? "No text models available." : "Choose a model.");
            string previous = recent.GetValueOrDefault(selected,profile.Model);
            Models.SelectedItem = items.FirstOrDefault(m=>m.Id==previous ||
                (selected==AiProvider.Google && "models/"+m.Id==previous));
            UpdateThinkingState(Models.SelectedItem as AiModel, selected);
        }
        catch (Exception error)
        {
            if (closed || listing != request) return;
            Status.Text = Localization.T(error switch {
                OperationCanceledException => "Request timed out.",
                HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden } => "Check the API key.",
                HttpRequestException { StatusCode: System.Net.HttpStatusCode.TooManyRequests } => "Check your quota or retry later.",
                _ => "Could not load models. Try Refresh."
            });
        }
        finally { if (listing == request) listing = null; }
    }

    void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (Provider.SelectedItem is not AiProvider selected) return;
        var page = new AiSettings();
        page.Choose(selected);
        page.LayoutTransform = new System.Windows.Media.ScaleTransform(.8,.8);
        var dialog = new Window { Owner=this, Content=page, SizeToContent=SizeToContent.WidthAndHeight,
            Title=Localization.T("AI settings"), WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false };
        ControlTheme.SettingsCaption(dialog);
        dialog.ShowDialog();
        var next = page.Saved ?? page.Selected;
        if (selected == next) UpdateProfile();
        else Provider.SelectedItem = next;
    }

    void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (pending != null) pending.Cancel();
        else Close();
    }

    static string FileStem(string prompt)
    {
        const string invalid = "<>:\"/\\|?*_";
        string candidate = new(prompt.Trim().Take(72)
            .Select(ch => char.IsControl(ch) || invalid.Contains(ch) ? ' ' : ch).ToArray());
        candidate = string.Join(' ', candidate.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        candidate = candidate.Trim(' ', '.');
        return candidate.Length == 0 ? "AI Generated Music" : candidate;
    }

    static string AiFileStem(string? fileName, string? title)
    {
        bool hasUnicodeLetters(string? value) => !string.IsNullOrWhiteSpace(value) &&
            value.Any(ch => ch > 127 && char.IsLetter(ch));
        string? selected = fileName;
        if (hasUnicodeLetters(title) && !hasUnicodeLetters(fileName)) selected = title;
        return FileStem(string.IsNullOrWhiteSpace(selected) ? "AI Generated Music" : selected);
    }

    async void Generate_Click(object sender, RoutedEventArgs e)
    {
        if (pending != null || Provider.SelectedItem is not AiProvider selected) return;
        if (!AiProfiles.TryRead(selected, out var profile))
        {
            Status.Text=Localization.T("Cannot decrypt this profile. Remove it to start over.");
            return;
        }
        if (Models.SelectedItem is not AiModel choice) return;
        string key = KeyFor(selected,profile);
        string model = choice.Id;
        string brief = string.IsNullOrWhiteSpace(Prompt.Text) ? PromptExample.Text : Prompt.Text.Trim();
        if (model.Length==0 || key.Length==0 || key.Any(char.IsWhiteSpace))
        {
            Status.Text=Localization.T("Check the API key and model ID.");
            return;
        }
        using var stop = new CancellationTokenSource();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        pending=stop;
        Account.IsEnabled=Prompt.IsEnabled=GenerateButton.IsEnabled=false;
        Status.Text=Localization.T("Waiting for provider…");
        string stage="AI stream";
        try
        {
            // Let WPF paint the waiting state before SendAsync can spend time on
            // connection setup, provider queueing, or the streamed response.
            await Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ContextIdle);
            var text=await AiRequest.Generate(selected,model,key,brief,ExtendedThinking.IsChecked == true,timeout.Token,
                () => Dispatcher.InvokeAsync(() =>
                {
                    if (!closed) Status.Text=Localization.T("Generating music…");
                }, DispatcherPriority.ContextIdle).Task);
            timeout.Token.ThrowIfCancellationRequested();
            Status.Text=Localization.T("Creating MIDI…");
            await Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ContextIdle);
            stage="JSON → MIDI";
            System.Diagnostics.Debug.WriteLine($"[AI] response text length={text.Length}");
            var result=await Task.Run(()=>AiMidi.Convert(text),timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if (closed) return;
            if (result.Midi is not byte[] bytes)
            {
                System.Diagnostics.Debug.WriteLine("[AI] No usable arrangement returned. MIDI import skipped.");
                Status.Text=Localization.T("Invalid or incomplete arrangement. Try another model.");
                string caption = Localization.T("AI Music Maker");
                MessageBox.Show(this, result.Error ?? Status.Text, caption,
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            stage="MIDI import";
            SuggestedFileName = AiFileStem(result.FileName, result.Title);
            Status.Text=Localization.T("Loading generated MIDI…");
            await Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.ContextIdle);
            var song=await Task.Run(
                ()=>MidiSong.ReadStream(new MemoryStream(bytes,false),SuggestedFileName + ".mid",Strict,timeout.Token),
                timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            if(closed)return;
            // Preserve a successful selection, without copying an environment key into storage.
            if (AiProfiles.TryRead(selected, out var latest) && latest.Model != model)
            {
                latest.Model = model;
                try { AiProfiles.Save(selected, latest); }
                catch (Exception) { /* Preference storage is optional for successful imports. */ }
            }
            AiProfiles.SetPreferred(selected);
            System.Diagnostics.Debug.WriteLine($"[AI] import ready bytes={bytes.Length} messages={song.Messages.Count} seconds={song.Duration:F2}");
            Midi=bytes;
            Song=song;
            DialogResult=true;
        }
        catch(OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[AI] {stage} cancelled or timed out");
            Status.Text=Localization.T(stop.IsCancellationRequested ? "Cancelled." : "Request timed out.");
        }
        catch(System.Text.Json.JsonException ex)
        {
            string where=$"{stage} · L{(ex.LineNumber??0)+1} · B{ex.BytePositionInLine??0}";
            System.Diagnostics.Debug.WriteLine($"[AI] Invalid JSON {where}");
            Status.Text=Localization.T("Invalid JSON response.")+" "+where;
        }
        catch(AiApiException ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AI] provider error status={ex.StatusCode?.ToString() ?? "none"} code={ex.ProviderCode ?? "none"}: {ex.Message}");
            var (caption, message) = AiApiErrors.Localized(ex);
            Status.Text = message;
            MessageBox.Show(this, message, caption, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch(InvalidDataException ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AI] {stage}: validation failed");
            Status.Text=Localization.T(ex.Message);
        }
        catch(HttpRequestException) { Status.Text=Localization.T("Could not reach the provider."); }
        catch(Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AI] {stage}: {ex.GetType().Name}");
            Status.Text=stage+" · "+Localization.T("Invalid or incomplete arrangement. Try another model.");
        }
        finally
        {
            pending=null;
            Account.IsEnabled=Prompt.IsEnabled=GenerateButton.IsEnabled=true;
        }
    }
}
