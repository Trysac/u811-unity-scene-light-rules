using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Trysac.UnitySceneLightRules;

/// <summary>One document (one object) of a Unity text YAML file.</summary>
public sealed class YamlDoc
{
    /// <summary>Creates a document.</summary>
    /// <param name="classId">Unity class id (1 GameObject, 4 Transform, 108 Light).</param>
    /// <param name="fileId">The local file id.</param>
    /// <param name="body">The lines after the header.</param>
    public YamlDoc(int classId, string fileId, string body)
    {
        ClassId = classId;
        FileId = fileId;
        Body = body;
    }

    /// <summary>Unity class id.</summary>
    public int ClassId { get; }

    /// <summary>Local file id.</summary>
    public string FileId { get; }

    /// <summary>Text of the object.</summary>
    public string Body { get; }
}

/// <summary>A deliberately small reader of Unity text YAML (Force Text serialization).</summary>
public static class UnityYaml
{
    /// <summary>Maximum number of documents read from one file.</summary>
    public const int MaxDocuments = 200000;

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);
    private static readonly Regex Header = new(@"^--- !u!(\d{1,5}) &(-?\d{1,20})", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex GuidAny = new(@"guid: ([0-9a-f]{32})(?![0-9a-f])", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex Shadows = new(@"m_Shadows:[ \t]*\r?\n[ \t]+m_Type:[ \t]*(\d+)", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex ShaderDeclaration = new(@"Shader\s+\x22([^\x22]+)\x22", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex MetaGuid = new(@"^guid: ([0-9a-f]{32})", RegexOptions.Multiline | RegexOptions.CultureInvariant, RegexTimeout);

    /// <summary>Splits a Unity YAML file into its objects.</summary>
    /// <param name="text">File text.</param>
    /// <returns>The objects in file order.</returns>
    /// <exception cref="ToolException">The file has more than <see cref="MaxDocuments"/> objects.</exception>
    public static IReadOnlyList<YamlDoc> Split(string text)
    {
        var docs = new List<YamlDoc>();
        var body = new StringBuilder();
        string? fileId = null;
        var classId = 0;
        foreach (var line in text.Split('\n'))
        {
            var match = Header.Match(line);
            if (match.Success)
            {
                Flush(docs, fileId, classId, body);
                classId = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                fileId = match.Groups[2].Value;
                if (docs.Count >= MaxDocuments)
                {
                    throw new ToolException("too-many-objects", "a file has too many objects", 3);
                }
            }
            else if (fileId is not null)
            {
                body.Append(line).Append('\n');
            }
        }
        Flush(docs, fileId, classId, body);
        return docs;
    }

    /// <summary>Returns the value of the first line "key: value" of the text, or null.</summary>
    /// <param name="body">Text to search.</param>
    /// <param name="key">Field name.</param>
    /// <returns>The trimmed value or null.</returns>
    public static string? Field(string body, string key)
    {
        var match = Regex.Match(body, @"^[ \t-]*" + Regex.Escape(key) + @":[ \t]*([^\r\n]*)", RegexOptions.Multiline | RegexOptions.CultureInvariant, RegexTimeout);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    /// <summary>Returns the text inside the braces of "key: {...}", or null.</summary>
    /// <param name="body">Text to search.</param>
    /// <param name="key">Field name.</param>
    /// <returns>The inner text or null.</returns>
    public static string? Flow(string body, string key)
    {
        var match = Regex.Match(body, Regex.Escape(key) + @":[ \t]*\{([^}\r\n]*)\}", RegexOptions.CultureInvariant, RegexTimeout);
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>Reads an object reference "key: {fileID: N, guid: G, type: T}".</summary>
    /// <param name="body">Text to search.</param>
    /// <param name="key">Field name.</param>
    /// <returns>Whether the field exists, and its GUID (null when the reference is empty).</returns>
    public static (bool Present, string? Guid) RefGuid(string body, string key)
    {
        var flow = Flow(body, key);
        if (flow is null)
        {
            return (false, null);
        }
        var match = GuidAny.Match(flow);
        if (!match.Success || match.Groups[1].Value == new string('0', 32))
        {
            return (true, null);
        }
        return (true, match.Groups[1].Value);
    }

    /// <summary>Reads the fileID of "key: {fileID: N, ...}".</summary>
    /// <param name="body">Text to search.</param>
    /// <param name="key">Field name.</param>
    /// <returns>The file id or null.</returns>
    public static string? FlowFileId(string body, string key)
    {
        var match = Regex.Match(body, Regex.Escape(key) + @":[ \t]*\{fileID: (-?\d{1,20})", RegexOptions.CultureInvariant, RegexTimeout);
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>Reads a vector "key: {x: 1, y: 2, z: 3}".</summary>
    /// <param name="body">Text to search.</param>
    /// <param name="key">Field name.</param>
    /// <returns>The three finite components, or null when any is missing or not finite.</returns>
    public static (double X, double Y, double Z)? Vector(string body, string key)
    {
        var flow = Flow(body, key);
        if (flow is null)
        {
            return null;
        }
        double? x = null;
        double? y = null;
        double? z = null;
        foreach (var part in flow.Split(','))
        {
            var pair = part.Split(':');
            if (pair.Length != 2 || !double.TryParse(pair[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number))
            {
                continue;
            }
            switch (pair[0].Trim())
            {
                case "x":
                    x = number;
                    break;
                case "y":
                    y = number;
                    break;
                case "z":
                    z = number;
                    break;
            }
        }
        if (x is null || y is null || z is null)
        {
            return null;
        }
        return (x.Value, y.Value, z.Value);
    }

    /// <summary>Reads the shadow type of a Light object (0 none, 1 hard, 2 soft).</summary>
    /// <param name="body">Light object text.</param>
    /// <returns>The type or null when the field is absent.</returns>
    public static int? ShadowType(string body)
    {
        var match = Shadows.Match(body);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var type))
        {
            return null;
        }
        return type;
    }

    /// <summary>Lists the distinct GUIDs that appear in a text, in order.</summary>
    /// <param name="text">Text to search.</param>
    /// <returns>The GUIDs.</returns>
    public static IReadOnlyList<string> AllGuids(string text)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<string>();
        foreach (Match match in GuidAny.Matches(text))
        {
            if (seen.Add(match.Groups[1].Value))
            {
                list.Add(match.Groups[1].Value);
            }
        }
        return list;
    }

    /// <summary>Reads the name declared by a ShaderLab file.</summary>
    /// <param name="text">Shader file text.</param>
    /// <returns>The name or null.</returns>
    public static string? ShaderName(string text)
    {
        var match = ShaderDeclaration.Match(text);
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>Reads the asset GUID of a .meta file.</summary>
    /// <param name="metaText">Text of the .meta file.</param>
    /// <returns>The GUID or null.</returns>
    public static string? MetaGuidOf(string metaText)
    {
        var match = MetaGuid.Match(metaText);
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>Splits QualitySettings.asset into one text block per quality level.</summary>
    /// <param name="text">File text.</param>
    /// <returns>The blocks in file order.</returns>
    public static IReadOnlyList<string> QualityLevels(string text)
    {
        var levels = new List<string>();
        StringBuilder? current = null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("  - serializedVersion:", StringComparison.Ordinal))
            {
                if (current is not null)
                {
                    levels.Add(current.ToString());
                }
                current = new StringBuilder();
                current.Append(line).Append('\n');
            }
            else if (current is not null && line.StartsWith("    ", StringComparison.Ordinal))
            {
                current.Append(line).Append('\n');
            }
            else if (current is not null && line.Trim().Length > 0)
            {
                levels.Add(current.ToString());
                current = null;
            }
        }
        if (current is not null)
        {
            levels.Add(current.ToString());
        }
        return levels;
    }

    private static void Flush(List<YamlDoc> docs, string? fileId, int classId, StringBuilder body)
    {
        if (fileId is not null)
        {
            docs.Add(new YamlDoc(classId, fileId, body.ToString()));
        }
        body.Clear();
    }
}
