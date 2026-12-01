namespace StoreX.Api.Modules.Treasury.Application;

internal static class TreasuryNumbering
{
    // Builds the number that comes after the last one, e.g. RCT-000007 -> RCT-000008.
    public static string Next(string prefix, string? lastNumber)
    {
        long next = 1;

        if (lastNumber is not null &&
            lastNumber.StartsWith(prefix, StringComparison.Ordinal) &&
            long.TryParse(lastNumber[prefix.Length..], out var last))
        {
            next = last + 1;
        }

        return prefix + next.ToString("D6");
    }
}
