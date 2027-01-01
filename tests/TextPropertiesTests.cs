using System.Security.Cryptography;
using FsCheck.Xunit;

namespace Trysac.UnitySceneLightRules.Tests;

/// <summary>Property tests of the hashing helper against the framework implementation.</summary>
public sealed class HashingPropertiesTests
{
    [Property]
    public bool HexMatchesTheFrameworkHash(byte[]? data)
    {
        var bytes = data ?? Array.Empty<byte>();
        var mine = Hashing.Sha256Hex(bytes);
        return string.Equals(mine.ToUpperInvariant(), Convert.ToHexString(SHA256.HashData(bytes)), StringComparison.Ordinal);
    }

    [Property]
    public bool HexIsAlways64LowerCaseCharacters(byte[]? data)
    {
        var mine = Hashing.Sha256Hex(data ?? Array.Empty<byte>());
        return mine.Length == 64 && mine.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
    }
}
