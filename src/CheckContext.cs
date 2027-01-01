using System.Text;
using System.Text.RegularExpressions;

namespace Trysac.UnitySceneLightRules;

/// <summary>A project file that was read, with its hash.</summary>
public sealed class InputFile
{
    /// <summary>Creates an input record.</summary>
    /// <param name="path">Path relative to the project root.</param>
    /// <param name="sha256">SHA-256 in 64 lower-case hex characters.</param>
    public InputFile(string path, string sha256)
    {
        Path = path.Length <= 300 ? path : path.Substring(0, 300);
        Sha256 = sha256;
    }

    /// <summary>Path relative to the project root.</summary>
    public string Path { get; }

    /// <summary>SHA-256 of the file.</summary>
    public string Sha256 { get; }
}

/// <summary>State of one checker run: files read, findings, GUID index.</summary>
internal sealed class CheckContext
{
    internal const int MaxFiles = 50000;
    internal const int MaxGuids = 200000;
    private const long MaxMetaBytes = 1024 * 1024;
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);
    private static readonly Regex BuiltinGuid = new(@"\A0{16}[0ef]0{15}\z", RegexOptions.CultureInvariant, RegexTimeout);

    public CheckContext(string root, Rules rules)
    {
        Root = root;
        Rules = rules;
        Linked = PackageFolders.Linked(root);
        Guids = BuildGuids(root, Linked);
        PackagesNotUnpacked = PackageFolders.NotUnpacked(root);
        External = new HashSet<string>(rules.GetStringList("known_external_guids") ?? new List<string>(), StringComparer.Ordinal);
    }

    public string Root { get; }

    public Rules Rules { get; }

    public Dictionary<string, string> Guids { get; }

    public HashSet<string> External { get; }

    /// <summary>True when the manifest asks for registry packages but Library/PackageCache does not exist.</summary>
    public bool PackagesNotUnpacked { get; }

    private List<(string Name, string Full)> Linked { get; }

    public List<Finding> Findings { get; } = new();

    public List<InputFile> Inputs { get; } = new();

    private HashSet<string> Seen { get; } = new(StringComparer.Ordinal);

    private HashSet<string> Reported { get; } = new(StringComparer.Ordinal);

    public static bool IsBuiltin(string guid)
    {
        return BuiltinGuid.IsMatch(guid);
    }

    public bool IsKnown(string guid)
    {
        return Guids.ContainsKey(guid) || External.Contains(guid) || IsBuiltin(guid);
    }

    public void Add(string rule, string severity, string subject, object? value, object? limit, string message)
    {
        Findings.Add(new Finding(rule, severity, subject, value, limit, message));
    }

    public void Unreadable(string subject, string field, string why)
    {
        Add(RuleCodes.UnreadableField, "error", subject, null, null, "Field " + field + " could not be read: " + why + ", because a rule that cannot read its data does not pass.");
    }

    /// <summary>Explains an unknown GUID: a deleted asset, or a package that is not on disk yet.</summary>
    /// <param name="deleted">The explanation when every package is on disk.</param>
    /// <returns>The end of the finding message.</returns>
    public string WhyUnknown(string deleted)
    {
        return PackagesNotUnpacked
            ? "because the asset was deleted, or because it belongs to a package and Library/PackageCache does not exist: open the project in Unity once and run the check again."
            : deleted;
    }

    public void NoLimit(string key)
    {
        if (Reported.Add(key))
        {
            Add(RuleCodes.NoLimit, "error", key, null, null, "The rules file has no limit for " + key + ", because a rule without a limit cannot pass.");
        }
    }

    public string? ReadYaml(string rel)
    {
        var full = FullPath(rel);
        if (!File.Exists(full))
        {
            return null;
        }
        var bytes = SafeFile.ReadAllBytes(full, rel, SafeFile.MaxBytes, 3);
        if (!IsYaml(bytes))
        {
            throw new ToolException("binary-asset", "use Force Text: " + rel, 3);
        }
        Record(rel, bytes);
        return Decode(bytes);
    }

    public string? ReadPlain(string rel)
    {
        var full = FullPath(rel);
        if (!File.Exists(full))
        {
            return null;
        }
        var bytes = SafeFile.ReadAllBytes(full, rel, SafeFile.MaxBytes, 3);
        Record(rel, bytes);
        return Decode(bytes);
    }

    public List<string> Files(string dir, string extension)
    {
        var full = System.IO.Path.Combine(Root, dir);
        var list = new List<string>();
        if (!Directory.Exists(full))
        {
            return list;
        }
        foreach (var path in Directory.EnumerateFiles(full, "*" + extension, SearchOption.AllDirectories))
        {
            if (path.EndsWith(extension, StringComparison.Ordinal))
            {
                list.Add(Rel(path));
            }
            if (list.Count > MaxFiles)
            {
                throw new ToolException("too-many-files", "the project has too many files", 3);
            }
        }
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    private static string Decode(byte[] bytes)
    {
        var start = HasBom(bytes) ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }

    private static bool HasBom(byte[] bytes)
    {
        return bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    }

    private static bool IsYaml(byte[] bytes)
    {
        var start = HasBom(bytes) ? 3 : 0;
        var count = Math.Min(5, bytes.Length - start);
        return string.Equals(Encoding.UTF8.GetString(bytes, start, count), "%YAML", StringComparison.Ordinal);
    }

    private static Dictionary<string, string> BuildGuids(string root, List<(string Name, string Full)> linked)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var folders = new List<(string Name, string Full)>();
        foreach (var name in new[] { "Library/PackageCache", "Packages", "Assets" })
        {
            folders.Add((name, System.IO.Path.Combine(root, name)));
        }
        folders.InsertRange(1, linked);
        foreach (var (dir, full) in folders)
        {
            if (!Directory.Exists(full))
            {
                continue;
            }
            var metas = new List<string>(Directory.EnumerateFiles(full, "*.meta", SearchOption.AllDirectories));
            metas.Sort(StringComparer.Ordinal);
            foreach (var meta in metas)
            {
                var rel = dir + "/" + RelativeTo(full, meta);
                var guid = UnityYaml.MetaGuidOf(Decode(SafeFile.ReadAllBytes(meta, rel, MaxMetaBytes, 3)));
                if (guid is null)
                {
                    continue;
                }
                if (map.Count >= MaxGuids)
                {
                    throw new ToolException("too-many-assets", "the project has too many assets", 3);
                }
                map[guid] = rel.Substring(0, rel.Length - ".meta".Length);
            }
        }
        return map;
    }

    private static string RelativeTo(string root, string full)
    {
        return System.IO.Path.GetRelativePath(root, full).Replace('\\', '/');
    }

    private string FullPath(string rel)
    {
        foreach (var (name, full) in Linked)
        {
            if (rel.StartsWith(name + "/", StringComparison.Ordinal))
            {
                return System.IO.Path.Combine(full, rel.Substring(name.Length + 1));
            }
        }
        return System.IO.Path.Combine(Root, rel);
    }

    private string Rel(string full)
    {
        return RelativeTo(Root, full);
    }

    private void Record(string rel, byte[] bytes)
    {
        if (Seen.Add(rel))
        {
            Inputs.Add(new InputFile(rel, Hashing.Sha256Hex(bytes)));
        }
    }
}
