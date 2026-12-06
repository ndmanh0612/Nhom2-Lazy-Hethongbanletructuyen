using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using QRCoder;

namespace PhoneStore.Modules.Order.Application.Payments;

/// <summary>NAPAS247 transfer-to-account payload. Rendering is local; no bank data is sent to a QR API.</summary>
public static class VietQrGenerator
{
    public static string BuildPayload(string bankBin, string accountNumber, long amount, string reference)
    {
        if (!Regex.IsMatch(bankBin, @"^\d{6}$") || !Regex.IsMatch(accountNumber, @"^\d{6,19}$"))
            throw new ArgumentException("Invalid receiving bank account.");
        if (amount is <= 0 or > 9_999_999_999_999) throw new ArgumentOutOfRangeException(nameof(amount));
        if (!Regex.IsMatch(reference, "^[A-Z0-9]{1,25}$"))
            throw new ArgumentException("Transfer reference must contain 1–25 ASCII letters/digits.", nameof(reference));

        var beneficiary = Tlv("00", bankBin) + Tlv("01", accountNumber);
        var merchant = Tlv("00", "A000000727") + Tlv("01", beneficiary) + Tlv("02", "QRIBFTTA");
        var payload = Tlv("00", "01") + Tlv("01", "12") + Tlv("38", merchant)
            + Tlv("53", "704") + Tlv("54", amount.ToString(CultureInfo.InvariantCulture))
            + Tlv("58", "VN") + Tlv("62", Tlv("08", reference)) + "6304";
        return payload + Crc16(payload).ToString("X4", CultureInfo.InvariantCulture);
    }

    public static string CreatePngDataUrl(string bankBin, string accountNumber, long amount, string reference)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(BuildPayload(bankBin, accountNumber, amount, reference), QRCodeGenerator.ECCLevel.M);
        using var image = new PngByteQRCode(data);
        return "data:image/png;base64," + Convert.ToBase64String(image.GetGraphic(8));
    }

    private static string Tlv(string id, string value)
    {
        var length = Encoding.UTF8.GetByteCount(value);
        if (length > 99) throw new ArgumentException("QR field is too long.");
        return id + length.ToString("D2", CultureInfo.InvariantCulture) + value;
    }

    private static ushort Crc16(string value)
    {
        ushort crc = 0xFFFF;
        foreach (var octet in Encoding.UTF8.GetBytes(value))
        {
            crc ^= (ushort)(octet << 8);
            for (var bit = 0; bit < 8; bit++)
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
        }
        return crc;
    }
}
