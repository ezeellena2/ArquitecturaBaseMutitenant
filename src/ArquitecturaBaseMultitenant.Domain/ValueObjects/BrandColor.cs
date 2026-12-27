using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.ValueObjects;

/// <summary>Color hexadecimal #RRGGBB validado y normalizado en mayúsculas para la marca de una organización.</summary>
public sealed class BrandColor : ValueObject
{
    public const int Length = 7;

    private BrandColor(string value, byte red, byte green, byte blue)
    {
        Value = value;
        Red = red;
        Green = green;
        Blue = blue;
    }

    public string Value { get; }

    public byte Red { get; }

    public byte Green { get; }

    public byte Blue { get; }

    public static Result<BrandColor> Create(string? value)
    {
        if (value is not { Length: Length } || value[0] != '#')
        {
            return BrandErrors.ColorInvalid;
        }

        if (!TryReadByte(value[1], value[2], out var red)
            || !TryReadByte(value[3], value[4], out var green)
            || !TryReadByte(value[5], value[6], out var blue))
        {
            return BrandErrors.ColorInvalid;
        }

        return FromRgb(red, green, blue);
    }

    public static BrandColor FromRgb(byte red, byte green, byte blue) =>
        new("#" + Convert.ToHexString([red, green, blue]), red, green, blue);

    public override string ToString() => Value;

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    private static bool TryReadByte(char high, char low, out byte value)
    {
        if (TryHexNibble(high, out var hi) && TryHexNibble(low, out var lo))
        {
            value = (byte)((hi << 4) | lo);
            return true;
        }

        value = 0;
        return false;
    }

    private static bool TryHexNibble(char character, out int nibble)
    {
        nibble = character switch
        {
            >= '0' and <= '9' => character - '0',
            >= 'A' and <= 'F' => character - 'A' + 10,
            >= 'a' and <= 'f' => character - 'a' + 10,
            _ => -1,
        };
        return nibble >= 0;
    }
}
