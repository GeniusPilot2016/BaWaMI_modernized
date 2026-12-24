using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using Bawami.Engine;

namespace Bawami;

public static class Localization
{
    internal static readonly string[] LanguageCodes = { "en", "de", "fr", "it", "es", "tr", "ru", "uk", "vi" };
    internal static readonly string[] LanguageNames = { "English", "Deutsch", "Français", "Italiano", "Español", "Türkçe", "Русский", "Українська", "Tiếng Việt" };
    static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, Entry>> originals = new();
    static Dictionary<string, string> translations = new(StringComparer.Ordinal);
    static string language = "en";
    sealed class Entry
    {
        public string Original;
        public string Last;
        public Entry(string original) { Original = Last = original; }
    }

    internal static bool IsEnglish => language == "en";
    internal static string CurrentLanguage => language;

    // Text rendered by a view's own update method or binding is not an
    // English caption. A second translation pass must leave it alone.
    public static readonly DependencyProperty ManagedTextProperty =
        DependencyProperty.RegisterAttached("ManagedText", typeof(bool), typeof(Localization),
            new PropertyMetadata(false));
    public static void SetManagedText(DependencyObject element, bool value) =>
        element.SetValue(ManagedTextProperty, value);
    public static bool GetManagedText(DependencyObject element) =>
        (bool)element.GetValue(ManagedTextProperty);
    internal static int IndexOf(string? code)
    {
        int index = Array.IndexOf(LanguageCodes, code);
        return index < 0 ? 0 : index;
    }

    internal static void SetLanguage(string? code)
    {
        language = LanguageCodes[IndexOf(code)];
        translations = new(StringComparer.Ordinal);
        if (IsEnglish) return;
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Data", "localization", language + ".json");
            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
            if (data != null)
            {
                translations = new(data, StringComparer.Ordinal);
                foreach (var pair in data)
                    translations.TryAdd(System.Text.RegularExpressions.Regex.Replace(pair.Key.Trim(), @"\s+", " "), pair.Value);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (JsonException) { }
    }

    internal static string T(string text)
    {
        if (IsEnglish || string.IsNullOrEmpty(text)) return text;
        if (translations.TryGetValue(text, out var translated)) return translated;
        if (!text.Any(char.IsWhiteSpace)) return text;
        // WPF normalizes whitespace in XAML, and help files may use CRLF.
        // Preserve leading/trailing spaces used in a few original labels.
        string trimmed = text.Trim();
        if (trimmed.Length == 0) return text;
        if (!translations.TryGetValue(trimmed, out translated))
        {
            string compact = System.Text.RegularExpressions.Regex.Replace(trimmed, @"\s+", " ");
            if (!translations.TryGetValue(compact, out translated)) return text;
        }
        int left = text.Length - text.TrimStart().Length;
        int right = text.Length - text.TrimEnd().Length;
        return new string(' ', left) + translated + new string(' ', right);
    }

    static void TranslateProperty(DependencyObject element, DependencyProperty property)
    {
        if (BindingOperations.IsDataBound(element, property) || element.GetValue(property) is not string current || current.Length == 0) return;
        var map = originals.GetOrCreateValue(element);
        if (!map.TryGetValue(property, out var entry))
        {
            // Only remember text for which a translation exists.
            // This keeps user-entered data and live MIDI information out of the language system.
            if (T(current) == current && IsEnglish) {
                entry = new Entry(current);
                map[property] = entry;
            } else if (T(current) != current) {
                entry = new Entry(current);
                map[property] = entry;
            } else return;
        }
        else if (current != entry.Last)
        {
            // The application changed the text after the previous pass.
            entry.Original = current;
        }
        string next = T(entry.Original);
        if (current != next) element.SetCurrentValue(property, next);
        entry.Last = next;
    }

    internal static void Apply(DependencyObject root)
    {
        var seen = new HashSet<DependencyObject>();
        void Visit(DependencyObject node)
        {
            if (!seen.Add(node)) return;
            if (node is Window window && window is not MainWindow)
                TranslateProperty(window, Window.TitleProperty);
            if (node is TextBlock block && !GetManagedText(block) && !BindingOperations.IsDataBound(block, TextBlock.TextProperty))
            {
                // Preserve inline formatting and bindings.
                if (block.Inlines.Count <= 1 && (block.Inlines.FirstInline is null or Run))
                {
                    TranslateProperty(block, TextBlock.TextProperty);
                    ConfigWindow.FitLabel(block);
                }
            }
            if (node is DataGrid grid)
                foreach (DataGridColumn column in grid.Columns)
                    TranslateProperty(column, DataGridColumn.HeaderProperty);
            if (node is HeaderedContentControl header)
                TranslateProperty(header, HeaderedContentControl.HeaderProperty);
            if (node is HeaderedItemsControl items)
                TranslateProperty(items, HeaderedItemsControl.HeaderProperty);
            if (node is ContentControl content)
                TranslateProperty(content, ContentControl.ContentProperty);
            if (node is FrameworkElement element && !SettingsHelp.UpdateToolTip(element) && !GetManagedText(element))
                TranslateProperty(element, FrameworkElement.ToolTipProperty);
            if (node is FrameworkElement { ContextMenu: { } menu }) Visit(menu);
            foreach (object child in LogicalTreeHelper.GetChildren(node))
                if (child is DependencyObject dependency) Visit(dependency);
        }
        Visit(root);
        if (root is MainWindow playerWindow) playerWindow.RefreshSongTitle();
        if (root is ConfigWindow config) config.RefreshLanguage();
        if (root is InstrumentWindow library) library.RefreshLanguage();
    }
}


public sealed class InstrumentNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not InstrumentChoice choice) return value;
        return $"{choice.Program:D3}  {Localization.T(choice.Name)}" +
            (choice.Msb != 0 || choice.Lsb != 0 ? $" ({choice.Msb:D3}/{choice.Lsb:D3})" : "");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
