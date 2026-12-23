using System.Windows.Markup;

namespace Bawami;

public sealed class SkinImageExtension : MarkupExtension
{
    public string Path { get; set; } = "";
    // A little adapter so the skin bitmaps can be used directly in XAML, magenta pixels and all.
    public override object ProvideValue(IServiceProvider serviceProvider) => ClassicSurface.Asset(Path, true);
}
