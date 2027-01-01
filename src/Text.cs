using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Trysac.UnitySceneLightRules;

internal static class Guard
{
    public static void NotNull(object? value, string name)
    {
#if NET6_0_OR_GREATER
        ArgumentNullException.ThrowIfNull(value, name);
#else
        if (value is null)
        {
            throw new ArgumentNullException(name);
        }
#endif
    }
}

/// <summary>SHA-256 helpers.</summary>
public static class Hashing
{
    /// <summary>Returns the lower-case hexadecimal SHA-256 of the bytes.</summary>
    /// <param name="data">The bytes to hash.</param>
    /// <returns>64 lower-case hexadecimal characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    public static string Sha256Hex(byte[] data)
    {
        Guard.NotNull(data, nameof(data));
#if NET5_0_OR_GREATER
        var hash = SHA256.HashData(data);
#else
        byte[] hash;
        using (var sha = SHA256.Create())
        {
            hash = sha.ComputeHash(data);
        }
#endif
        var builder = new StringBuilder(64);
        foreach (var b in hash)
        {
            builder.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return builder.ToString();
    }
}

/// <summary>Size-limited file reads.</summary>
public static class SafeFile
{
    /// <summary>Default maximum size of a project file, in bytes.</summary>
    public const long MaxBytes = 32L * 1024 * 1024;

    /// <summary>Reads a whole file after checking it exists and is not larger than the limit.</summary>
    /// <param name="path">Full path of the file.</param>
    /// <param name="display">Relative name used in error messages (never the full path).</param>
    /// <param name="maxBytes">Size limit.</param>
    /// <param name="tooLargeExit">Exit code of the error raised when the file is too large.</param>
    /// <returns>The file content.</returns>
    /// <exception cref="ToolException">The file is missing or too large.</exception>
    public static byte[] ReadAllBytes(string path, string display, long maxBytes, int tooLargeExit)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new ToolException("file-missing", "file not found: " + display, 2);
        }
        if (info.Length > maxBytes)
        {
            throw new ToolException("file-too-large", "file exceeds the size limit: " + display, tooLargeExit);
        }
        return File.ReadAllBytes(path);
    }
}
