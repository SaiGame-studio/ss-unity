using System;
using System.Security.Cryptography;

namespace SaiGame.Services
{
    /// <summary>
    /// Generates UUIDv7 request IDs. Reuse the same ID when retrying one command so
    /// the server applies it only once.
    /// </summary>
    public static class MatchmakingRequestId
    {
        private static readonly RandomNumberGenerator Random = RandomNumberGenerator.Create();

        public static string New()
        {
            byte[] bytes = new byte[16];
            Random.GetBytes(bytes);
            long ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            for (int i = 0; i < 6; i++)
                bytes[i] = (byte)(ms >> (40 - 8 * i));
            bytes[6] = (byte)(0x70 | (bytes[6] & 0x0F));
            bytes[8] = (byte)(0x80 | (bytes[8] & 0x3F));
            string hex = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            return $"{hex.Substring(0, 8)}-{hex.Substring(8, 4)}-{hex.Substring(12, 4)}-{hex.Substring(16, 4)}-{hex.Substring(20, 12)}";
        }
    }
}
