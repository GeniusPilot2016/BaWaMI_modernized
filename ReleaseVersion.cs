namespace Bawami;

internal static class ReleaseVersion
{
    // Leave zero revisions out of sight; show the release stage when one has been specified.
    internal static string Format(Version version, string? suffix)
    {
        var result = version.ToString(3);
        if (version.Revision > 0) result += $" Revision {version.Revision}";
        if (string.IsNullOrWhiteSpace(suffix)) return result;

        var token = suffix.Trim().Replace("release-candidate", "rc", StringComparison.OrdinalIgnoreCase);
        var parts = token.Split(new[] { '.', '-', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return result;
        var stage = parts[0].ToLowerInvariant() switch
        {
            "release" or "stable" or "final" => "",
            "a" or "alpha" => "Alpha",
            "b" or "beta" => "Beta",
            "rc" => "Release Candidate",
            "dev" => "Development",
            "preview" => "Preview",
            "nightly" => "Nightly",
            _ => parts[0]
        };
        if (stage.Length == 0) return result;
        return result + " " + stage + (parts.Length > 1 ? " " + string.Join(".", parts.Skip(1)) : "");
    }
}
