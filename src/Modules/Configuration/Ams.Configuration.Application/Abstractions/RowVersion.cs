namespace Ams.Configuration.Application.Abstractions;

/// <summary>Row versions travel as base64 text in the API and as 8 bytes in the database.</summary>
public static class RowVersion
{
    public static string Encode(byte[] value) => Convert.ToBase64String(value ?? []);

    public static bool TryDecode(string? text, out byte[] value)
    {
        value = [];
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var buffer = new byte[8];
        if (Convert.TryFromBase64String(text, buffer, out var written) && written == 8)
        {
            value = buffer;
            return true;
        }

        return false;
    }
}
