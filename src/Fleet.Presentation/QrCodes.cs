using QRCoder;

namespace Fleet.Presentation;

public static class QrCodes
{
    private const int MinimumSide = 400;

    // A PNG of the QR code for the text, at least 400 pixels on a side.
    public static byte[] Png(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        var pixelsPerModule = Math.Max(10, (MinimumSide + data.ModuleMatrix.Count - 1) / data.ModuleMatrix.Count);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }
}
