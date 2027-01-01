using System.Text;
using System.Text.Json;

namespace Trysac.UnitySceneLightRules;

/// <summary>Finds the package folders of a project that are not below Assets or Packages.</summary>
internal static class PackageFolders
{
    private const string FilePrefix = "file:";
    private const long MaxManifestBytes = 4 * 1024 * 1024;

    /// <summary>Folders that Packages/manifest.json links with "file:".</summary>
    /// <param name="root">The project root.</param>
    /// <returns>The logical name ("Packages/name") and the full path of each folder.</returns>
    public static List<(string Name, string Full)> Linked(string root)
    {
        var packages = Path.Combine(root, "Packages");
        var linked = new List<(string Name, string Full)>();
        foreach (var (name, source) in Dependencies(root))
        {
            // Unity unpacks a linked archive into Library/PackageCache; a folder inside Packages wins over the link.
            if (!source.StartsWith(FilePrefix, StringComparison.Ordinal) || IsArchive(source) || Directory.Exists(Path.Combine(packages, name)))
            {
                continue;
            }
            linked.Add(("Packages/" + name, Path.GetFullPath(Path.Combine(packages, source.Substring(FilePrefix.Length)))));
        }
        return linked;
    }

    /// <summary>Tells whether the manifest asks for packages that Unity has not unpacked yet.</summary>
    /// <param name="root">The project root.</param>
    /// <returns>True when a package has to be in Library/PackageCache and that folder does not exist.</returns>
    public static bool NotUnpacked(string root)
    {
        return !Directory.Exists(Path.Combine(root, "Library", "PackageCache"))
            && Dependencies(root).Exists(d => !d.Source.StartsWith(FilePrefix, StringComparison.Ordinal) || IsArchive(d.Source));
    }

    private static bool IsArchive(string source)
    {
        return source.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase) || source.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);
    }

    private static List<(string Name, string Source)> Dependencies(string root)
    {
        const string Rel = "Packages/manifest.json";
        var found = new List<(string Name, string Source)>();
        var manifest = Path.Combine(root, "Packages", "manifest.json");
        if (!File.Exists(manifest))
        {
            return found;
        }
        try
        {
            var text = new UTF8Encoding(false).GetString(SafeFile.ReadAllBytes(manifest, Rel, MaxManifestBytes, 3)).TrimStart('\uFEFF');
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("dependencies", out var dependencies)
                || dependencies.ValueKind != JsonValueKind.Object)
            {
                return found;
            }
            foreach (var dependency in dependencies.EnumerateObject())
            {
                if (dependency.Value.ValueKind == JsonValueKind.String)
                {
                    found.Add((dependency.Name, dependency.Value.GetString()!));
                }
            }
        }
        catch (JsonException)
        {
            throw new ToolException("invalid-manifest", Rel + " is not valid JSON", 3);
        }
        return found;
    }
}
