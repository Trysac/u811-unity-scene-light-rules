namespace Trysac.UnitySceneLightRules;

/// <summary>Stable rule codes; each one is explained in docs/rules.md.</summary>
public static class RuleCodes
{
    /// <summary>A quality level uses another pipeline asset than the rules file expects.</summary>
    public const string QualityLevelProfile = "quality-level-profile";

    /// <summary>A URP asset has HDR off.</summary>
    public const string HdrOff = "hdr-off";

    /// <summary>A URP asset shadow distance is outside the rules file range.</summary>
    public const string ShadowDistance = "shadow-distance";

    /// <summary>A URP asset shadow cascade count is outside the rules file range.</summary>
    public const string ShadowCascades = "shadow-cascades";

    /// <summary>A light casts shadows and the rules file does not allow it.</summary>
    public const string LightShadows = "light-shadows";

    /// <summary>The project colour space differs from the expected one.</summary>
    public const string ColourSpaceLinear = "colour-space-linear";

    /// <summary>A material points to a shader that no asset has.</summary>
    public const string MaterialShaderMissing = "material-shader-missing";

    /// <summary>A material uses a shader of another render pipeline.</summary>
    public const string MaterialPipelineMismatch = "material-pipeline-mismatch";

    /// <summary>A texture is imported uncompressed.</summary>
    public const string TextureUncompressed = "texture-uncompressed";

    /// <summary>A scene references a GUID that no asset has.</summary>
    public const string BrokenReference = "broken-reference";

    /// <summary>A large object has no collider.</summary>
    public const string MissingCollider = "missing-collider";

    /// <summary>A field could not be read, so its rule did not pass.</summary>
    public const string UnreadableField = "unreadable-field";

    /// <summary>The rules file has no limit for a rule.</summary>
    public const string NoLimit = "no-limit";

    /// <summary>Every code this tool writes itself.</summary>
    public static IReadOnlyList<string> All { get; } = new List<string>
    {
        QualityLevelProfile,
        HdrOff,
        ShadowDistance,
        ShadowCascades,
        LightShadows,
        ColourSpaceLinear,
        MaterialShaderMissing,
        MaterialPipelineMismatch,
        TextureUncompressed,
        BrokenReference,
        MissingCollider,
        UnreadableField,
        NoLimit,
    };
}

/// <summary>One finding of a report (contract C5 tool-report.v1).</summary>
public sealed class Finding
{
    /// <summary>Creates a finding; text is clipped to the schema limits.</summary>
    /// <param name="rule">Rule code.</param>
    /// <param name="severity">info, warning or error.</param>
    /// <param name="subject">What the finding is about (relative path, level, light).</param>
    /// <param name="value">Value read: null, string, bool, long, int or a finite double.</param>
    /// <param name="limit">Limit applied, same types as the value.</param>
    /// <param name="message">Reason.</param>
    /// <exception cref="ToolException">An argument is empty, the severity is unknown or a value has an unsupported type.</exception>
    public Finding(string rule, string severity, string subject, object? value, object? limit, string message)
    {
        Rule = Require(rule, 120);
        if (severity != "info" && severity != "warning" && severity != "error")
        {
            throw new ToolException("finding-invalid", "unknown severity", 2);
        }
        Severity = severity;
        Subject = Require(subject, 300);
        Value = Normalize(value);
        Limit = Normalize(limit);
        Message = Require(message, 300);
    }

    /// <summary>Rule code.</summary>
    public string Rule { get; }

    /// <summary>info, warning or error.</summary>
    public string Severity { get; }

    /// <summary>What the finding is about.</summary>
    public string Subject { get; }

    /// <summary>Value read (null when it could not be measured).</summary>
    public object? Value { get; }

    /// <summary>Limit applied.</summary>
    public object? Limit { get; }

    /// <summary>Reason.</summary>
    public string Message { get; }

    private static string Require(string text, int max)
    {
        if (string.IsNullOrEmpty(text))
        {
            throw new ToolException("finding-invalid", "finding text must not be empty", 2);
        }
        return text.Length <= max ? text : text.Substring(0, max);
    }

    private static object? Normalize(object? value)
    {
        switch (value)
        {
            case null:
                return null;
            case double d when !double.IsFinite(d):
                return null;
            case int i:
                return (long)i;
            case string or bool or long or double:
                return value;
            default:
                throw new ToolException("finding-invalid", "unsupported value type", 2);
        }
    }
}
