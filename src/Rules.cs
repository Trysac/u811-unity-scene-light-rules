using System.Text.Json;

namespace Trysac.UnitySceneLightRules;

/// <summary>The per-game rules file: every limit, level and option comes from here.</summary>
public sealed class Rules
{
    private const int MaxBytes = 1024 * 1024;

    private Rules(JsonElement root, string sha256)
    {
        Root = root;
        Sha256 = sha256;
    }

    /// <summary>SHA-256 (64 hex characters) of the rules file bytes.</summary>
    public string Sha256 { get; }

    private JsonElement Root { get; }

    /// <summary>Loads a rules file (at most 1 MiB).</summary>
    /// <param name="path">Path of the JSON file.</param>
    /// <returns>The parsed rules.</returns>
    /// <exception cref="ToolException">The file is missing, too large or not a JSON object.</exception>
    public static Rules Load(string path)
    {
        return Parse(SafeFile.ReadAllBytes(path, "rules file", MaxBytes, 2));
    }

    /// <summary>Parses rules from bytes.</summary>
    /// <param name="bytes">UTF-8 JSON text of an object.</param>
    /// <returns>The parsed rules.</returns>
    /// <exception cref="ToolException">The text is not a JSON object or is nested deeper than 16 levels.</exception>
    public static Rules Parse(byte[] bytes)
    {
        if (bytes is null)
        {
            throw new ArgumentNullException(nameof(bytes));
        }
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException)
        {
            throw new ToolException("rules-invalid", "the rules file is not valid JSON", 2);
        }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ToolException("rules-invalid", "the rules file must be a JSON object", 2);
            }
            return new Rules(doc.RootElement.Clone(), Hashing.Sha256Hex(bytes));
        }
    }

    /// <summary>Reads a number at a key path; null when absent.</summary>
    /// <param name="path">Key path.</param>
    /// <returns>The number or null.</returns>
    public double? GetNumber(params string[] path)
    {
        var found = Find(path);
        if (found is null)
        {
            return null;
        }
        if (found.Value.ValueKind != JsonValueKind.Number)
        {
            throw Wrong(path, "a number");
        }
        return found.Value.GetDouble();
    }

    /// <summary>Reads a boolean at a key path; null when absent.</summary>
    /// <param name="path">Key path.</param>
    /// <returns>The boolean or null.</returns>
    public bool? GetBool(params string[] path)
    {
        var found = Find(path);
        if (found is null)
        {
            return null;
        }
        if (found.Value.ValueKind != JsonValueKind.True && found.Value.ValueKind != JsonValueKind.False)
        {
            throw Wrong(path, "a boolean");
        }
        return found.Value.GetBoolean();
    }

    /// <summary>Reads a string at a key path; null when absent.</summary>
    /// <param name="path">Key path.</param>
    /// <returns>The string or null.</returns>
    public string? GetString(params string[] path)
    {
        var found = Find(path);
        if (found is null)
        {
            return null;
        }
        if (found.Value.ValueKind != JsonValueKind.String)
        {
            throw Wrong(path, "a string");
        }
        return found.Value.GetString();
    }

    /// <summary>Reads a list of strings at a key path; null when absent.</summary>
    /// <param name="path">Key path.</param>
    /// <returns>The list or null.</returns>
    public IReadOnlyList<string>? GetStringList(params string[] path)
    {
        var found = Find(path);
        if (found is null)
        {
            return null;
        }
        if (found.Value.ValueKind != JsonValueKind.Array)
        {
            throw Wrong(path, "a list of strings");
        }
        var list = new List<string>();
        foreach (var item in found.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw Wrong(path, "a list of strings");
            }
            list.Add(item.GetString() ?? string.Empty);
        }
        return list;
    }

    private static ToolException Wrong(string[] path, string what)
    {
        return new ToolException("rules-invalid", "rules key " + string.Join(".", path) + " must be " + what, 2);
    }

    private JsonElement? Find(string[] path)
    {
        var current = Root;
        foreach (var key in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(key, out var next))
            {
                return null;
            }
            current = next;
        }
        return current.ValueKind == JsonValueKind.Null ? null : current;
    }
}
