using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AlertHub.Core.Abstractions;
using AlertHub.Core.Configuration;
using Microsoft.Extensions.Options;

namespace AlertHub.Infrastructure.Ingest;

public sealed class HmacValidator(IOptions<AlertHubOptions> options, IClock clock)
{
    public bool TryValidate(
        string body,
        string? signatureHeader,
        string? timestampHeader,
        string secret,
        out string? error
    )
    {
        error = null;

        if (string.IsNullOrWhiteSpace(secret))
        {
            error = "The HMAC secret is not configured.";
            return false;
        }

        if (
            string.IsNullOrWhiteSpace(timestampHeader)
            || !DateTimeOffset.TryParse(
                timestampHeader,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var timestamp
            )
        )
        {
            error = "Missing or invalid X-AlertHub-Timestamp header.";
            return false;
        }

        if (Math.Abs((clock.UtcNow - timestamp).TotalSeconds) > options.Value.Hmac.ToleranceSeconds)
        {
            error = "The request timestamp is outside the allowed window.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            error = "Missing X-AlertHub-Signature header.";
            return false;
        }

        var provided = signatureHeader.Trim();
        if (provided.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
        {
            provided = provided[7..];
        }

        var expected = Compute(secret, timestampHeader, body);
        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        var providedBytes = Encoding.ASCII.GetBytes(provided.ToLowerInvariant());

        if (
            expectedBytes.Length != providedBytes.Length
            || !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes)
        )
        {
            error = "Invalid signature.";
            return false;
        }

        return true;
    }

    public static string Compute(string secret, string timestamp, string body)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(timestamp + "\n" + body));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
