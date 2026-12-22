using System.Windows.Markup;

namespace Bawami;

public sealed class SkinImageExtension : MarkupExtension
{
    public string Path { get; set; } = "";
    public override object ProvideValue(IServiceProvider serviceProvider) => ClassicSurface.Asset(Path, true);
}
