using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Market.Infrastructure.Execution;

/// <summary>
/// Deterministic client order IDs (idempotency keys) for T-Invest.
/// </summary>
/// <remarks>
/// Re-sending the same signal (restart, redelivery from the channel)
/// produces the same <c>OrderId</c>, so the exchange will not create a duplicate position.
/// </remarks>
public static class OrderIdFactory
{
    /// <summary>T-Invest limit on <c>OrderId</c> length.</summary>
    public const int MaxLength = 36;

    /// <summary>
    /// Creates an idempotency key for a pair order leg.
    /// </summary>
    public static string Create(Guid strategyId, DateTime timestamp, ushort assetId, int qtyLots)
    {
        var payload = string.Create(
            CultureInfo.InvariantCulture,
            $"{strategyId:N}|{timestamp.Ticks}|{assetId}|{qtyLots}");

        return Hash(payload);
    }

    /// <summary>
    /// Creates an idempotency key for a compensating (closing) order.
    /// </summary>
    public static string CreateCompensation(string originalOrderId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(originalOrderId);
        return Hash($"compensate|{originalOrderId}");
    }

    private static string Hash(string payload)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(payload), hash);

        // 16 bytes of the hash as a GUID — exactly 36 characters, as the API requires.
        return new Guid(hash[..16]).ToString("D");
    }
}
