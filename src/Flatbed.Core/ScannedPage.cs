namespace Flatbed.Core;

/// <summary>One scanned page: the scanner's own JPEG plus its real-world size.</summary>
public sealed record ScannedPage(byte[] JpegData, double WidthInches, double HeightInches, int Rotation = 0)
{
    public ScannedPage Rotate(int degrees) => this with { Rotation = ((Rotation + degrees) % 360 + 360) % 360 };
}
