using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Bawami;

/// <summary>Configuration help uses topic IDs, never the visible caption.</summary>
public static class SettingsHelp
{
    public static readonly DependencyProperty TopicProperty =
        DependencyProperty.RegisterAttached("Topic", typeof(string), typeof(SettingsHelp),
            new PropertyMetadata(null));
    public static void SetTopic(DependencyObject element, string? value) => element.SetValue(TopicProperty, value);
    public static string? GetTopic(DependencyObject element) => (string?)element.GetValue(TopicProperty);

    // This value is already translated, e.g. the editor's bound parameter help.
    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.RegisterAttached("Description", typeof(string), typeof(SettingsHelp),
            new PropertyMetadata(null));
    public static void SetDescription(DependencyObject element, string? value) => element.SetValue(DescriptionProperty, value);
    public static string? GetDescription(DependencyObject element) => (string?)element.GetValue(DescriptionProperty);

    // Runtime diagnostics can include an untranslated system error. Resolve the
    // explanatory text by its topic, and append the diagnostic without translating it.
    public static readonly DependencyProperty DetailProperty =
        DependencyProperty.RegisterAttached("Detail", typeof(string), typeof(SettingsHelp),
            new PropertyMetadata(null));
    public static void SetDetail(DependencyObject element, string? value) => element.SetValue(DetailProperty, value);
    public static string? GetDetail(DependencyObject element) => (string?)element.GetValue(DetailProperty);

    static readonly Lazy<Dictionary<string, Dictionary<string, string>>> catalogs = new(LoadCatalogs);

    static Dictionary<string, Dictionary<string, string>> LoadCatalogs()
    {
        // Keep the complete help in the EXE, so a missing or outdated loose
        // language file cannot turn an explanation into a control caption.
        using var stream = typeof(SettingsHelp).Assembly.GetManifestResourceStream("BaWaMI.Localization.SettingsHelp.json");
        if (stream == null) return new();
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream) ?? new();
    }

    internal static string? Text(string topic)
    {
        var data = catalogs.Value;
        if (data.TryGetValue(Localization.CurrentLanguage, out var selected) &&
            selected.TryGetValue(topic, out var translated) && !string.IsNullOrWhiteSpace(translated))
            return translated;
        return data.TryGetValue("en", out var english) && english.TryGetValue(topic, out var fallback) ? fallback : null;
    }

    static string? Resolve(DependencyObject element)
    {
        if (GetDescription(element) is { } description && !string.IsNullOrWhiteSpace(description))
            return description;
        if (GetTopic(element) is not { } topic || Text(topic) is not { } text) return null;
        return GetDetail(element) is { Length: > 0 } detail ? text + "\n\n" + detail : text;
    }

    internal static bool UpdateToolTip(FrameworkElement element)
    {
        if (GetTopic(element) == null && GetDescription(element) == null &&
            !BindingOperations.IsDataBound(element, DescriptionProperty)) return false;
        // Never overwrite a data-bound tooltip, and never run the ordinary
        // caption translator on a tooltip managed by this class.
        if (!BindingOperations.IsDataBound(element, FrameworkElement.ToolTipProperty))
            element.SetCurrentValue(FrameworkElement.ToolTipProperty, Resolve(element));
        ToolTipService.SetShowOnDisabled(element, true);
        return true;
    }

    static DependencyObject? Parent(DependencyObject element)
    {
        if (element is Visual or Visual3D)
            return VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element);
        if (element is FrameworkContentElement content)
            return content.Parent ?? ContentOperations.GetParent(content);
        if (element is ContentElement ce)
            return ContentOperations.GetParent(ce);
        return LogicalTreeHelper.GetParent(element);
    }

    internal static bool IsInside(DependencyObject? element, DependencyObject ancestor)
    {
        for (; element != null; element = Parent(element))
            if (ReferenceEquals(element, ancestor)) return true;
        return false;
    }

    // Use the closest explicit help topic; leave an unmatched label blank
    // rather than treating the label itself as a description.
    internal static string? FindDescription(DependencyObject? element)
    {
        for (; element != null; element = Parent(element))
            if (Resolve(element) is { } description) return description;
        return null;
    }
}
