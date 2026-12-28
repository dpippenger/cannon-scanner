using System.Xml.Linq;

namespace Flatbed.Core;

/// <summary>What the flatbed supports. Lengths are in 1/300 inch, the unit eSCL uses.</summary>
public sealed record ScannerCapabilities(
    string Model,
    string Version,
    int MaxWidth,
    int MaxHeight,
    IReadOnlyList<int> Resolutions,
    IReadOnlyList<string> ColorModes)
{
    public static ScannerCapabilities Parse(string xml)
    {
        XElement root = XDocument.Parse(xml).Root!;
        if (root.Name.LocalName != "ScannerCapabilities")
            throw new InvalidDataException("The device did not return scanner capabilities.");

        // Element names are matched without their namespace, because printers disagree on the prefixes.
        XElement platen = Find(root, "PlatenInputCaps")
            ?? throw new InvalidDataException("The device does not report a flatbed scanner.");

        int[] resolutions = All(platen, "XResolution").Select(e => ParseInt(e.Value)).Where(v => v > 0).ToArray();
        if (resolutions.Length == 0 && Find(platen, "XResolutionRange") is { } range)
        {
            int min = ParseInt(Find(range, "Min")?.Value), max = ParseInt(Find(range, "Max")?.Value);
            resolutions = new[] { 75, 100, 150, 200, 300, 400, 600, 1200 }.Where(r => r >= min && r <= max).ToArray();
        }

        return new ScannerCapabilities(
            Find(root, "MakeAndModel")?.Value.Trim() ?? "Scanner",
            Find(root, "Version")?.Value.Trim() ?? "2.0",
            Positive(ParseInt(Find(platen, "MaxWidth")?.Value), 2550),
            Positive(ParseInt(Find(platen, "MaxHeight")?.Value), 3508),
            resolutions.Length > 0 ? resolutions.Distinct().Order().ToArray() : [300],
            All(platen, "ColorMode").Select(e => e.Value.Trim()).Distinct().ToArray());
    }

    private static IEnumerable<XElement> All(XElement parent, string name) =>
        parent.Descendants().Where(e => e.Name.LocalName == name);

    private static XElement? Find(XElement parent, string name) => All(parent, name).FirstOrDefault();

    private static int ParseInt(string? value) => int.TryParse(value, out int n) ? n : 0;

    private static int Positive(int value, int fallback) => value > 0 ? value : fallback;
}
