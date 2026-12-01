using System.Text;

namespace Attendance.Infrastructure.Accounts;

public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const int BitsPerCharacter = 5;
    private const int BitsPerByte = 8;
    private const int GroupLength = 4;

    public static string Encode(ReadOnlySpan<byte> data)
    {
        var builder = new StringBuilder((data.Length * BitsPerByte + BitsPerCharacter - 1) / BitsPerCharacter);
        var buffer = 0;
        var bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << BitsPerByte) | value;
            bits += BitsPerByte;
            while (bits >= BitsPerCharacter)
            {
                bits -= BitsPerCharacter;
                builder.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }

        if (bits > 0)
        {
            builder.Append(Alphabet[(buffer << (BitsPerCharacter - bits)) & 31]);
        }

        return builder.ToString();
    }

    public static byte[] Decode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var output = new List<byte>(text.Length * BitsPerCharacter / BitsPerByte);
        var buffer = 0;
        var bits = 0;
        foreach (var character in text)
        {
            if (character is ' ' or '-' or '=')
            {
                continue;
            }

            var index = Alphabet.IndexOf(char.ToUpperInvariant(character), StringComparison.Ordinal);
            if (index < 0)
            {
                throw new FormatException("The value is not Base32.");
            }

            buffer = (buffer << BitsPerCharacter) | index;
            bits += BitsPerCharacter;
            if (bits >= BitsPerByte)
            {
                bits -= BitsPerByte;
                output.Add((byte)((buffer >> bits) & 0xFF));
            }
        }

        return [.. output];
    }

    public static string Grouped(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return string.Join(' ', key.Chunk(GroupLength).Select(group => new string(group).ToLowerInvariant()));
    }
}
