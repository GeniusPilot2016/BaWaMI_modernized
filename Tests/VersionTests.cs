using Bawami;

// Alpha, beta, RC, etc. should all be readable without needing to decode the build metadata.
var cases = new (int Revision, string? Suffix, string Expected)[]
{
    (0, null, "1.2.3"),
    (0, "", "1.2.3"),
    (134, "", "1.2.3 Revision 134"),
    (0, "alpha", "1.2.3 Alpha"),
    (0, "beta.2", "1.2.3 Beta 2"),
    (134, "rc.2", "1.2.3 Revision 134 Release Candidate 2"),
    (0, "RC", "1.2.3 Release Candidate"),
    (0, "release-candidate.1", "1.2.3 Release Candidate 1"),
    (0, "preview.3", "1.2.3 Preview 3"),
    (1, "nightly", "1.2.3 Revision 1 Nightly"),
    (0, "dev", "1.2.3 Development")
};
foreach (var (revision, suffix, expected) in cases)
{
    var actual = ReleaseVersion.Format(new Version(1, 2, 3, revision), suffix);
    if (actual != expected) throw new Exception($"Expected '{expected}', got '{actual}'");
}
Console.WriteLine($"{cases.Length} version checks passed.");
