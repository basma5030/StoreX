namespace StoreX.Api.Modules.Accounting.Application;

/// <summary>
/// Converts a database row version to and from the text token that API
/// clients send back when they update a record.
/// </summary>
internal static class RowVersionToken
{
    public static string Encode(byte[]? rowVersion)
    {
        return rowVersion is { Length: > 0 }
            ? Convert.ToBase64String(rowVersion)
            : string.Empty;
    }

    // Returns false when the token is not valid base64.
    public static bool TryDecode(string token, out byte[] rowVersion)
    {
        try
        {
            rowVersion = Convert.FromBase64String(token.Trim());
            return true;
        }
        catch (FormatException)
        {
            rowVersion = Array.Empty<byte>();
            return false;
        }
    }

    public static bool Matches(byte[]? current, byte[] expected)
    {
        return (current ?? Array.Empty<byte>())
            .AsSpan()
            .SequenceEqual(expected);
    }
}
