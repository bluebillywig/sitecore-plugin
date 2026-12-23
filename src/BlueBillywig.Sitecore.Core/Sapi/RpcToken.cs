using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace BlueBillywig.Sitecore.Core.Sapi
{
    /// <summary>
    /// The <c>rpctoken</c> header: <c>{id}-{HMAC-SHA1 of the 120 second counter}</c>, the full digest in lower-case hex. Same as
    /// BlueBillywig.Sapi, the .NET SDK, which cannot be used here because it needs .NET 8.
    /// </summary>
    public static class RpcToken
    {
        public const int WindowSeconds = 120;

        public static string Create(string apiId, string secret, DateTimeOffset now) =>
            apiId + "-" + Digest(secret, now.ToUnixTimeSeconds() / WindowSeconds);

        internal static string Digest(string secret, long counter)
        {
            var bytes = BitConverter.GetBytes(counter);
            if (BitConverter.IsLittleEndian)
            {
                Array.Reverse(bytes);
            }

            using (var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(secret)))
            {
                return string.Concat(hmac.ComputeHash(bytes).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
            }
        }
    }
}
