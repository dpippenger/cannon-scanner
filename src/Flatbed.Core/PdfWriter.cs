using System.Globalization;
using System.Text;

namespace Flatbed.Core;

/// <summary>
/// Writes pages to a PDF. Each JPEG is embedded exactly as the scanner sent it, so nothing is
/// recompressed, and rotation is stored as a page property.
/// </summary>
public static class PdfWriter
{
    /// <summary>Writes to a temporary file first, so a failed save never damages an existing PDF.</summary>
    public static void Save(string path, IReadOnlyList<ScannedPage> pages)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                Write(file, pages);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    public static void Write(Stream output, IReadOnlyList<ScannedPage> pages)
    {
        if (pages.Count == 0) throw new ArgumentException("There are no pages to save.", nameof(pages));

        long position = 0;
        var offsets = new List<long>();

        void Raw(ReadOnlySpan<byte> bytes) { output.Write(bytes); position += bytes.Length; }
        void Text(string s) => Raw(Encoding.Latin1.GetBytes(s));
        void Begin() { offsets.Add(position); Text($"{offsets.Count} 0 obj\n"); }

        Text("%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n");

        // Object numbers: 1 catalog, 2 page tree, then page, content and image for each page.
        Begin();
        Text("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Begin();
        Text($"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(' ', pages.Select((_, i) => $"{3 + i * 3} 0 R"))}] >>\nendobj\n");

        for (int i = 0; i < pages.Count; i++)
        {
            ScannedPage page = pages[i];
            JpegInfo info = Jpeg.ReadInfo(page.JpegData);
            string colorSpace = info.Components switch
            {
                1 => "/DeviceGray",
                3 => "/DeviceRGB",
                _ => throw new InvalidDataException($"Page {i + 1} uses an unsupported colour format."),
            };
            string w = Number(page.WidthInches * 72), h = Number(page.HeightInches * 72);
            int id = 3 + i * 3;

            Begin();
            Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] /Rotate {page.Rotation} " +
                 $"/Resources << /XObject << /Im0 {id + 2} 0 R >> >> /Contents {id + 1} 0 R >>\nendobj\n");

            string content = $"q {w} 0 0 {h} 0 0 cm /Im0 Do Q";
            Begin();
            Text($"<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n");

            Begin();
            Text($"<< /Type /XObject /Subtype /Image /Width {info.Width} /Height {info.Height} /ColorSpace {colorSpace} " +
                 $"/BitsPerComponent 8 /Filter /DCTDecode /Length {page.JpegData.Length} >>\nstream\n");
            Raw(page.JpegData);
            Text("\nendstream\nendobj\n");
        }

        long xref = position;
        Text($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets) Text(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Text($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
