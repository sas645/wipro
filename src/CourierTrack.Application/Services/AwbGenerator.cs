namespace CourierTrack.Application.Services;

public interface IAwbGenerator
{
    string Next();
    bool IsValid(string awb);
}

/// <summary>
/// AWB format: <c>CT</c> + 9 digits + 1 mod-7 check digit (e.g. CT4821930562).
/// The check digit lets the tracking page reject typos instantly without a DB round-trip.
/// </summary>
public sealed class AwbGenerator : IAwbGenerator
{
    public const string Prefix = "CT";
    public const string Pattern = "^CT[0-9]{10}$";

    public string Next()
    {
        var body = Random.Shared.NextInt64(100_000_000, 999_999_999);
        return $"{Prefix}{body}{body % 7}";
    }

    public bool IsValid(string awb)
    {
        if (string.IsNullOrWhiteSpace(awb)) return false;
        awb = awb.Trim().ToUpperInvariant();
        if (awb.Length != 12 || !awb.StartsWith(Prefix) || !awb[2..].All(char.IsDigit)) return false;
        var body = long.Parse(awb[2..11]);
        return body % 7 == awb[11] - '0';
    }
}
