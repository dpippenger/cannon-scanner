namespace Flatbed.Core;

public readonly record struct JpegInfo(int Width, int Height, int Components);

public static class Jpeg
{
    /// <summary>Reads the image size from the JPEG frame header, without decoding the picture.</summary>
    public static JpegInfo ReadInfo(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
            throw new InvalidDataException("The scanner did not send a JPEG image.");

        int i = 2;
        while (i + 3 < data.Length)
        {
            if (data[i] != 0xFF) { i++; continue; }
            byte marker = data[i + 1];
            if (marker == 0xFF) { i++; continue; }
            if (marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xD8)) { i += 2; continue; }
            if (marker is 0xD9 or 0xDA) break;

            int length = data[i + 2] << 8 | data[i + 3];
            bool isFrameHeader = marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC);
            if (isFrameHeader && i + 9 < data.Length)
            {
                int height = data[i + 5] << 8 | data[i + 6];
                int width = data[i + 7] << 8 | data[i + 8];
                if (width == 0 || height == 0) break;
                return new JpegInfo(width, height, data[i + 9]);
            }
            i += 2 + length;
        }
        throw new InvalidDataException("The scanned image is damaged or incomplete.");
    }
}
