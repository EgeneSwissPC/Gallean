namespace Gallean.Engine.Scenarios;

internal static class SixbitTextEncoder
{
    private const int BitsPerByte = 8;
    private const int BitsPerCharacter = 6;
    private const int CharacterMask = (1 << BitsPerCharacter) - 1;
    private const char FirstCharacter = '!';

    public static string Encode(ReadOnlySpan<byte> bytes)
    {
        char[] chars = new char[(bytes.Length * BitsPerByte + BitsPerCharacter - 1) / BitsPerCharacter];
        int index = 0;
        int bits = 0;
        int bitsCount = 0;

        foreach (byte value in bytes)
        {
            bits = (bits << BitsPerByte) | value;
            bitsCount += BitsPerByte;

            while (bitsCount >= BitsPerCharacter)
            {
                bitsCount -= BitsPerCharacter;
                chars[index] = ToCharacter(bits >> bitsCount);
                index++;
            }
        }

        if (bitsCount > 0)
        {
            chars[index] = ToCharacter(bits << (BitsPerCharacter - bitsCount));
        }

        return new string(chars);
    }

    // Gallean Upgrade (map editor "Export as .sg"): the inverse of Encode. byteCount trims the padding bits (null: as
    // many whole bytes as the characters hold).
    public static byte[] Decode(string text, int? byteCount)
    {
        int count = byteCount ?? text.Length * BitsPerCharacter / BitsPerByte;
        byte[] bytes = new byte[count];
        int index = 0;
        int bits = 0;
        int bitsCount = 0;

        foreach (char character in text)
        {
            bits = (bits << BitsPerCharacter) | ((character - FirstCharacter) & CharacterMask);
            bitsCount += BitsPerCharacter;

            if (bitsCount >= BitsPerByte)
            {
                bitsCount -= BitsPerByte;

                if (index < count)
                {
                    bytes[index] = (byte)(bits >> bitsCount);
                    index++;
                }

                bits &= (1 << bitsCount) - 1;
            }
        }

        return bytes;
    }

    private static char ToCharacter(int value)
    {
        return (char)(FirstCharacter + (value & CharacterMask));
    }
}
