using System.Globalization;
using System.Text;
using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Invoices;

/// <summary>
/// The number KSeF gives an accepted invoice, e.g. "5265877635-20250826-0100001AF629-AF":
/// seller NIP, acceptance date, 12 hex characters, and a CRC-8 checksum of the first 32 characters
/// (polynomial 0x07, initial value 0x00). Source: faktury/numer-ksef.md in the official documentation.
/// </summary>
public sealed record KsefNumber
{
    public const int Length = 35;
    private const int DataLength = 32;
    private const byte Polynomial = 0x07;
    private const int BitsPerByte = 8;
    private const byte HighBit = 0x80;

    private KsefNumber(string value) => Value = value;

    public string Value { get; }

    public static Result<KsefNumber> Create(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length != Length)
        {
            return Invalid($"A KSeF number has {Length} characters.");
        }

        var expected = Checksum(trimmed[..DataLength]);
        return string.Equals(trimmed[(DataLength + 1)..], expected, StringComparison.Ordinal) && trimmed[DataLength] == '-'
            ? new KsefNumber(trimmed)
            : Invalid("The KSeF number checksum is wrong.");
    }

    /// <summary>Builds a valid number from its data part (used by the fake KSeF and in tests).</summary>
    public static KsefNumber FromData(string data32) =>
        data32.Length == DataLength
            ? new KsefNumber($"{data32}-{Checksum(data32)}")
            : throw new ArgumentException($"The data part has {DataLength} characters.", nameof(data32));

    /// <summary>CRC-8, polynomial 0x07, initial value 0x00, as two upper-case hex characters.</summary>
    private static string Checksum(string data)
    {
        byte crc = 0;
        foreach (var b in Encoding.ASCII.GetBytes(data))
        {
            crc ^= b;
            for (var bit = 0; bit < BitsPerByte; bit++)
            {
                crc = (crc & HighBit) != 0 ? (byte)((crc << 1) ^ Polynomial) : (byte)(crc << 1);
            }
        }
        return crc.ToString("X2", CultureInfo.InvariantCulture);
    }

    private static Error Invalid(string message) => new("KsefNumber.Invalid", message, ErrorType.Validation);

    public override string ToString() => Value;
}
