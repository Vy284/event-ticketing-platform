using QRCoder;

namespace Checkout.Services;

public class QrService : IQrService
{
    public byte[] GeneratePng(string ticketCode)
    {
        using var gen = new QRCodeGenerator();
        var data = gen.CreateQrCode(ticketCode, QRCodeGenerator.ECCLevel.Q);
        return new PngByteQRCode(data).GetGraphic(10);
    }
}