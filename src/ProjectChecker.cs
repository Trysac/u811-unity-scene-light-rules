using System.Globalization;

namespace Trysac.UnitySceneLightRules;

/// <summary>Outcome of checking a project.</summary>
public sealed class CheckResult
{
    /// <summary>Creates a result.</summary>
    /// <param name="findings">Findings in rule order.</param>
    /// <param name="inputs">Files that were read.</param>
    public CheckResult(IReadOnlyList<Finding> findings, IReadOnlyList<InputFile> inputs)
    {
        Findings = findings;
        Inputs = inputs;
    }

    /// <summary>Findings of the rules.</summary>
    public IReadOnlyList<Finding> Findings { get; }

    /// <summary>Project files that were read.</summary>
    public IReadOnlyList<InputFile> Inputs { get; }
}

/// <summary>Runs the rules over the text files of a Unity project. It never modifies anything.</summary>
public static class ProjectChecker
{
    private const string BuiltinMeshGuid = "0000000000000000e000000000000000";
    private static readonly int[] ColliderClasses = { 64, 65, 135, 136, 58, 60, 61, 68, 70 };
    private static readonly HashSet<string> TextureExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".tga", ".psd", ".tif", ".tiff", ".bmp", ".exr", ".hdr",
    };

    /// <summary>Checks a project.</summary>
    /// <param name="root">Project root (the folder with Assets and ProjectSettings).</param>
    /// <param name="rules">The per-game rules.</param>
    /// <returns>Findings and the files read.</returns>
    /// <exception cref="ToolException">The root is missing, a file is binary ("use Force Text") or a size limit is exceeded.</exception>
    public static CheckResult Run(string root, Rules rules)
    {
        if (root is null)
        {
            throw new ArgumentNullException(nameof(root));
        }
        if (rules is null)
        {
            throw new ArgumentNullException(nameof(rules));
        }
        if (!Directory.Exists(root))
        {
            throw new ToolException("root-missing", "project root not found", 2);
        }
        var ctx = new CheckContext(root, rules);
        var urpAssets = CheckQuality(ctx);
        CheckUrpAssets(ctx, urpAssets);
        CheckColourSpace(ctx);
        foreach (var scene in ctx.Files("Assets", ".unity"))
        {
            CheckScene(ctx, scene);
        }
        CheckMaterials(ctx);
        CheckTextures(ctx);
        return new CheckResult(ctx.Findings, ctx.Inputs);
    }

    private static string Fmt(double value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static List<string> CheckQuality(CheckContext ctx)
    {
        var assets = new List<string>();
        const string path = "ProjectSettings/QualitySettings.asset";
        var text = ctx.ReadYaml(path);
        if (text is null)
        {
            ctx.Unreadable(path, "file", "QualitySettings.asset is missing");
            return assets;
        }
        var levels = UnityYaml.QualityLevels(text);
        if (levels.Count == 0)
        {
            ctx.Unreadable(path, "m_QualitySettings", "no quality level was found");
            return assets;
        }
        var platform = ctx.Rules.GetString("platform");
        if (platform is null)
        {
            ctx.NoLimit("platform");
        }
        foreach (var block in levels)
        {
            var name = UnityYaml.Field(block, "name");
            if (name is null)
            {
                ctx.Unreadable(path, "name", "a quality level has no name");
                continue;
            }
            var subject = "QualitySettings/" + name;
            var reference = UnityYaml.RefGuid(block, "customRenderPipeline");
            if (!reference.Present)
            {
                ctx.Unreadable(subject, "customRenderPipeline", "the level has no render pipeline field");
                continue;
            }
            string actual;
            if (reference.Guid is null)
            {
                actual = "(none)";
            }
            else if (ctx.Guids.TryGetValue(reference.Guid, out var assetPath))
            {
                actual = Path.GetFileNameWithoutExtension(assetPath);
                if (!assets.Contains(assetPath))
                {
                    assets.Add(assetPath);
                }
            }
            else
            {
                ctx.Unreadable(subject, "customRenderPipeline", "its asset GUID is not in the project");
                continue;
            }
            if (platform is null)
            {
                continue;
            }
            var expected = ctx.Rules.GetString("quality_levels", name, platform);
            if (expected is null)
            {
                ctx.NoLimit("quality_levels." + name + "." + platform);
                continue;
            }
            if (actual != expected)
            {
                ctx.Add(
                    RuleCodes.QualityLevelProfile,
                    "error",
                    subject,
                    actual,
                    expected,
                    "Quality level '" + name + "' uses '" + actual + "' but the rules file expects '" + expected + "' for platform " + platform + ", because one shared profile hides the quality difference between levels.");
            }
        }
        return assets;
    }

    private static void CheckUrpAssets(CheckContext ctx, List<string> assets)
    {
        foreach (var path in assets)
        {
            var text = ctx.ReadYaml(path);
            if (text is null)
            {
                ctx.Unreadable(path, "file", "the pipeline asset file is missing");
                continue;
            }
            var raw = UnityYaml.Field(text, "m_SupportsHDR");
            if (raw is null || !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hdr))
            {
                ctx.Unreadable(path, "m_SupportsHDR", "it is absent (another URP version?)");
            }
            else
            {
                var required = ctx.Rules.GetBool("hdr_required");
                if (required is null)
                {
                    ctx.NoLimit("hdr_required");
                }
                else if (required.Value && hdr == 0)
                {
                    ctx.Add(RuleCodes.HdrOff, "error", path, false, true, "HDR is off in this URP asset, because the rules file requires HDR.");
                }
            }
            CheckRange(ctx, path, text, "m_ShadowDistance", RuleCodes.ShadowDistance, "shadow_distance_min", "shadow_distance_max", "Shadow distance");
            CheckRange(ctx, path, text, "m_ShadowCascadeCount", RuleCodes.ShadowCascades, "shadow_cascades_min", "shadow_cascades_max", "Shadow cascade count");
        }
    }

    private static void CheckRange(CheckContext ctx, string path, string text, string field, string rule, string minKey, string maxKey, string what)
    {
        var raw = UnityYaml.Field(text, field);
        double value;
        if (raw is null || !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
        {
            ctx.Unreadable(path, field, "it is absent (another URP version?)");
            return;
        }
        var min = ctx.Rules.GetNumber(minKey);
        var max = ctx.Rules.GetNumber(maxKey);
        if (min is null)
        {
            ctx.NoLimit(minKey);
        }
        if (max is null)
        {
            ctx.NoLimit(maxKey);
        }
        if (min is not null && value < min.Value)
        {
            ctx.Add(rule, "error", path, value, min.Value, what + " " + Fmt(value) + " is below the minimum " + Fmt(min.Value) + ", because the rules file sets that range.");
        }
        else if (max is not null && value > max.Value)
        {
            ctx.Add(rule, "error", path, value, max.Value, what + " " + Fmt(value) + " is above the maximum " + Fmt(max.Value) + ", because the rules file sets that range.");
        }
    }

    private static void CheckColourSpace(CheckContext ctx)
    {
        const string path = "ProjectSettings/ProjectSettings.asset";
        var text = ctx.ReadYaml(path);
        if (text is null)
        {
            ctx.Unreadable(path, "file", "ProjectSettings.asset is missing");
            return;
        }
        var raw = UnityYaml.Field(text, "m_ActiveColorSpace");
        var actual = raw == "0" ? "Gamma" : raw == "1" ? "Linear" : null;
        if (actual is null)
        {
            ctx.Unreadable(path, "m_ActiveColorSpace", "it is absent or has an unknown value");
            return;
        }
        var expected = ctx.Rules.GetString("colour_space");
        if (expected is null)
        {
            ctx.NoLimit("colour_space");
            return;
        }
        if (actual != expected)
        {
            ctx.Add(RuleCodes.ColourSpaceLinear, "error", path, actual, expected, "Colour space is " + actual + " but the rules file expects " + expected + ", because physically based lighting needs linear blending.");
        }
    }

    private static void CheckScene(CheckContext ctx, string scene)
    {
        var text = ctx.ReadYaml(scene);
        if (text is null)
        {
            return;
        }
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var byObject = new Dictionary<string, List<YamlDoc>>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var doc in UnityYaml.Split(text))
        {
            if (doc.ClassId == 1)
            {
                var name = UnityYaml.Field(doc.Body, "m_Name");
                if (name is not null)
                {
                    names[doc.FileId] = name;
                }
                continue;
            }
            var owner = UnityYaml.FlowFileId(doc.Body, "m_GameObject");
            if (owner is null)
            {
                continue;
            }
            if (!byObject.TryGetValue(owner, out var list))
            {
                list = new List<YamlDoc>();
                byObject[owner] = list;
                order.Add(owner);
            }
            list.Add(doc);
        }
        foreach (var owner in order)
        {
            var label = names.TryGetValue(owner, out var found) ? found : "GameObject " + owner;
            var subject = scene + ":" + label;
            CheckLights(ctx, subject, byObject[owner]);
            CheckCollider(ctx, subject, byObject[owner]);
        }
        foreach (var guid in UnityYaml.AllGuids(text))
        {
            if (!ctx.IsKnown(guid))
            {
                ctx.Add(RuleCodes.BrokenReference, "error", scene, guid, null, "Scene references GUID " + guid + " that no asset has, because the asset was deleted or moved without its .meta file.");
            }
        }
    }

    private static void CheckLights(CheckContext ctx, string subject, List<YamlDoc> components)
    {
        foreach (var component in components)
        {
            if (component.ClassId != 108)
            {
                continue;
            }
            var type = UnityYaml.ShadowType(component.Body);
            if (type is null)
            {
                ctx.Unreadable(subject, "m_Shadows", "the light has no shadow type");
                continue;
            }
            var allow = ctx.Rules.GetBool("allow_light_shadows");
            if (allow is null)
            {
                ctx.NoLimit("allow_light_shadows");
                continue;
            }
            if (type.Value != 0 && !allow.Value)
            {
                ctx.Add(RuleCodes.LightShadows, "error", subject, type.Value == 2 ? "soft" : "hard", false, "Light " + subject + " casts shadows, because the rules file does not allow shadow-casting lights.");
            }
        }
    }

    private static void CheckCollider(CheckContext ctx, string subject, List<YamlDoc> components)
    {
        var filter = components.Find(c => c.ClassId == 33);
        if (filter is null || components.Exists(c => Array.IndexOf(ColliderClasses, c.ClassId) >= 0))
        {
            return;
        }
        var limit = ctx.Rules.GetNumber("collider_min_size_m");
        if (limit is null)
        {
            ctx.NoLimit("collider_min_size_m");
            return;
        }
        var mesh = UnityYaml.RefGuid(filter.Body, "m_Mesh");
        var meshId = UnityYaml.FlowFileId(filter.Body, "m_Mesh");
        double? unit = null;
        if (mesh.Guid == BuiltinMeshGuid && (meshId == "10202" || meshId == "10207"))
        {
            unit = 1.0;
        }
        (double X, double Y, double Z)? scale = null;
        var transform = components.Find(c => c.ClassId == 4);
        if (transform is not null)
        {
            scale = UnityYaml.Vector(transform.Body, "m_LocalScale");
        }
        if (unit is null || scale is null)
        {
            ctx.Unreadable(subject, "mesh size", "the size cannot be read from text (custom mesh or no local scale)");
            return;
        }
        var size = unit.Value * Math.Max(Math.Abs(scale.Value.X), Math.Max(Math.Abs(scale.Value.Y), Math.Abs(scale.Value.Z)));
        if (size > limit.Value)
        {
            ctx.Add(RuleCodes.MissingCollider, "error", subject, size, limit.Value, "Object " + subject + " is " + Fmt(size) + " m, larger than collider_min_size_m " + Fmt(limit.Value) + ", and has no collider, because players and bodies would pass through it.");
        }
    }

    private static void CheckMaterials(CheckContext ctx)
    {
        foreach (var material in ctx.Files("Assets", ".mat"))
        {
            var text = ctx.ReadYaml(material);
            if (text is null)
            {
                continue;
            }
            var shader = UnityYaml.RefGuid(text, "m_Shader");
            if (!shader.Present)
            {
                ctx.Unreadable(material, "m_Shader", "the material has no shader field");
                continue;
            }
            if (shader.Guid is null)
            {
                ctx.Add(RuleCodes.MaterialShaderMissing, "error", material, null, null, "Material has no shader, because its shader reference is empty and it renders pink.");
                continue;
            }
            if (CheckContext.IsBuiltin(shader.Guid))
            {
                ctx.Add(RuleCodes.MaterialPipelineMismatch, "error", material, "built-in", null, "Material uses a built-in pipeline shader, because it does not belong to the render pipeline of the project.");
                continue;
            }
            if (!ctx.Guids.TryGetValue(shader.Guid, out var shaderPath))
            {
                if (!ctx.External.Contains(shader.Guid))
                {
                    ctx.Add(RuleCodes.MaterialShaderMissing, "error", material, shader.Guid, null, "Material points to shader GUID " + shader.Guid + " that no asset has, because the shader was deleted or moved.");
                }
                continue;
            }
            var name = ShaderName(ctx, shaderPath);
            if (name is null)
            {
                ctx.Unreadable(material, "shader name", "the shader file has no readable name");
                continue;
            }
            var prefixes = ctx.Rules.GetStringList("allowed_shader_prefixes");
            if (prefixes is null)
            {
                ctx.NoLimit("allowed_shader_prefixes");
                continue;
            }
            if (!prefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal)))
            {
                ctx.Add(RuleCodes.MaterialPipelineMismatch, "error", material, name, string.Join(", ", prefixes), "Material uses shader '" + name + "' of another render pipeline, because it is not in the allowed shader prefixes.");
            }
        }
    }

    private static string? ShaderName(CheckContext ctx, string shaderPath)
    {
        if (shaderPath.EndsWith(".shadergraph", StringComparison.Ordinal))
        {
            return "Shader Graphs/" + Path.GetFileNameWithoutExtension(shaderPath);
        }
        if (!shaderPath.EndsWith(".shader", StringComparison.Ordinal))
        {
            return null;
        }
        var text = ctx.ReadPlain(shaderPath);
        return text is null ? null : UnityYaml.ShaderName(text);
    }

    private static void CheckTextures(CheckContext ctx)
    {
        foreach (var meta in ctx.Files("Assets", ".meta"))
        {
            var asset = meta.Substring(0, meta.Length - ".meta".Length);
            if (!TextureExtensions.Contains(Path.GetExtension(asset)))
            {
                continue;
            }
            var text = ctx.ReadPlain(meta);
            if (text is null || !text.Contains("TextureImporter:", StringComparison.Ordinal))
            {
                ctx.Unreadable(asset, "TextureImporter", "the .meta file has no texture importer");
                continue;
            }
            var compression = UnityYaml.Field(text, "textureCompression");
            if (compression is null)
            {
                ctx.Unreadable(asset, "textureCompression", "it is absent from the importer");
            }
            else if (compression == "0")
            {
                ctx.Add(RuleCodes.TextureUncompressed, "error", asset, 0, null, "Texture is imported uncompressed, because it uses several times the memory of a compressed one.");
            }
        }
    }
}
