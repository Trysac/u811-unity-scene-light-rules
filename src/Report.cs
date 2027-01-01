using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Trysac.UnitySceneLightRules;

/// <summary>Builds the C5 tool-report.v1 report.</summary>
public static class Report
{
    /// <summary>Tool name written in the report.</summary>
    public const string ToolName = "unity-scene-light-rules";

    /// <summary>Tool version written in the report.</summary>
    public const string ToolVersion = "0.1.0";

    /// <summary>Computes the verdict. Nothing measured is never a pass.</summary>
    /// <param name="notMeasured">Something that had to be measured could not be.</param>
    /// <param name="inputCount">Number of project files read.</param>
    /// <param name="findings">All findings.</param>
    /// <returns>pass, fail, advisory or not_measured.</returns>
    public static string Verdict(bool notMeasured, int inputCount, IReadOnlyList<Finding> findings)
    {
        if (notMeasured || inputCount == 0)
        {
            return "not_measured";
        }
        if (findings.Any(f => f.Severity == "error"))
        {
            return "fail";
        }
        return findings.Any(f => f.Severity == "warning") ? "advisory" : "pass";
    }

    /// <summary>Maps a verdict to the process exit code.</summary>
    /// <param name="verdict">The verdict.</param>
    /// <returns>0 pass or advisory, 1 fail, 3 not measured.</returns>
    public static int ExitCode(string verdict)
    {
        switch (verdict)
        {
            case "pass":
            case "advisory":
                return 0;
            case "fail":
                return 1;
            default:
                return 3;
        }
    }

    /// <summary>Builds the one-line summary (at most 200 characters).</summary>
    /// <param name="verdict">The verdict.</param>
    /// <param name="inputCount">Number of project files read.</param>
    /// <param name="findings">All findings.</param>
    /// <param name="notes">Extra notes (for example that the scene validator was not run).</param>
    /// <returns>The summary.</returns>
    public static string Summary(string verdict, int inputCount, IReadOnlyList<Finding> findings, IReadOnlyList<string> notes)
    {
        var errors = findings.Count(f => f.Severity == "error");
        var warnings = findings.Count(f => f.Severity == "warning");
        var text = verdict + ": " + errors.ToString(CultureInfo.InvariantCulture) + " error(s), " + warnings.ToString(CultureInfo.InvariantCulture) + " warning(s), " + inputCount.ToString(CultureInfo.InvariantCulture) + " input file(s)";
        if (notes.Count > 0)
        {
            text += "; " + string.Join("; ", notes);
        }
        text = text.Replace('\r', ' ').Replace('\n', ' ');
        return text.Length <= 200 ? text : text.Substring(0, 200);
    }

    /// <summary>Writes the report as JSON.</summary>
    /// <param name="date">Report date.</param>
    /// <param name="inputs">Files read.</param>
    /// <param name="configSha256">SHA-256 of the rules file.</param>
    /// <param name="verdict">The verdict.</param>
    /// <param name="findings">The findings.</param>
    /// <param name="summary">One-line summary.</param>
    /// <returns>JSON text.</returns>
    public static string ToJson(DateTimeOffset date, IReadOnlyList<InputFile> inputs, string configSha256, string verdict, IReadOnlyList<Finding> findings, string summary)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("tool", ToolName);
            writer.WriteString("tool_version", ToolVersion);
            writer.WriteString("date", date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            writer.WriteStartArray("inputs");
            foreach (var input in inputs.OrderBy(i => i.Path, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("path", input.Path);
                writer.WriteString("sha256", input.Sha256);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteString("config_sha256", configSha256);
            writer.WriteString("verdict", verdict);
            writer.WriteStartArray("findings");
            foreach (var finding in findings)
            {
                writer.WriteStartObject();
                writer.WriteString("rule", finding.Rule);
                writer.WriteString("severity", finding.Severity);
                writer.WriteString("subject", finding.Subject);
                WriteScalar(writer, "value", finding.Value);
                WriteScalar(writer, "limit", finding.Limit);
                writer.WriteString("message", finding.Message);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteString("summary", summary);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteScalar(Utf8JsonWriter writer, string name, object? value)
    {
        switch (value)
        {
            case string s:
                writer.WriteString(name, s);
                break;
            case bool b:
                writer.WriteBoolean(name, b);
                break;
            case long l:
                writer.WriteNumber(name, l);
                break;
            case double d:
                writer.WriteNumber(name, d);
                break;
            default:
                writer.WriteNull(name);
                break;
        }
    }
}

/// <summary>Checks a report against the structure of the C5 tool-report.v1 schema.</summary>
public static class ReportValidator
{
    private const int MaxChars = 8 * 1024 * 1024;
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);
    private static readonly Regex Sha = new(@"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly string[] TopKeys = { "tool", "tool_version", "date", "inputs", "config_sha256", "verdict", "findings", "summary" };
    private static readonly string[] InputKeys = { "path", "sha256" };
    private static readonly string[] FindingKeys = { "rule", "severity", "subject", "value", "limit", "message" };

    /// <summary>Validates report text.</summary>
    /// <param name="json">Report JSON.</param>
    /// <returns>The problems found; empty when the report is valid.</returns>
    public static IReadOnlyList<string> Validate(string json)
    {
        if (json is null)
        {
            throw new ArgumentNullException(nameof(json));
        }
        var errors = new List<string>();
        if (json.Length > MaxChars)
        {
            errors.Add("report is too large");
            return errors;
        }
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException)
        {
            errors.Add("report is not valid JSON");
            return errors;
        }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errors.Add("report must be an object");
                return errors;
            }
            CheckKeys(root, TopKeys, "report", errors);
            Text(root, "tool", 120, errors);
            Text(root, "tool_version", 60, errors);
            var date = Text(root, "date", int.MaxValue, errors);
            if (date is not null && (!date.Contains('T') || !DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
            {
                errors.Add("date must be an ISO date-time");
            }
            var config = Text(root, "config_sha256", int.MaxValue, errors);
            if (config is not null && !Sha.IsMatch(config))
            {
                errors.Add("config_sha256 must be 64 lower-case hex characters");
            }
            var verdict = Text(root, "verdict", int.MaxValue, errors);
            if (verdict is not null && verdict != "pass" && verdict != "fail" && verdict != "advisory" && verdict != "not_measured")
            {
                errors.Add("verdict is not allowed");
            }
            var summary = Text(root, "summary", 200, errors);
            if (summary is not null && summary.Contains('\n'))
            {
                errors.Add("summary must be one line");
            }
            CheckInputs(root, errors);
            CheckFindings(root, errors);
        }
        return errors;
    }

    private static void CheckInputs(JsonElement root, List<string> errors)
    {
        if (!root.TryGetProperty("inputs", out var inputs) || inputs.ValueKind != JsonValueKind.Array)
        {
            errors.Add("inputs must be an array");
            return;
        }
        foreach (var input in inputs.EnumerateArray())
        {
            if (input.ValueKind != JsonValueKind.Object)
            {
                errors.Add("an input must be an object");
                continue;
            }
            CheckKeys(input, InputKeys, "input", errors);
            Text(input, "path", 300, errors);
            var sha = Text(input, "sha256", int.MaxValue, errors);
            if (sha is not null && !Sha.IsMatch(sha))
            {
                errors.Add("input sha256 must be 64 lower-case hex characters");
            }
        }
    }

    private static void CheckFindings(JsonElement root, List<string> errors)
    {
        if (!root.TryGetProperty("findings", out var findings) || findings.ValueKind != JsonValueKind.Array)
        {
            errors.Add("findings must be an array");
            return;
        }
        foreach (var finding in findings.EnumerateArray())
        {
            if (finding.ValueKind != JsonValueKind.Object)
            {
                errors.Add("a finding must be an object");
                continue;
            }
            CheckKeys(finding, FindingKeys, "finding", errors);
            Text(finding, "rule", 120, errors);
            Text(finding, "subject", 300, errors);
            Text(finding, "message", 300, errors);
            var severity = Text(finding, "severity", int.MaxValue, errors);
            if (severity is not null && severity != "info" && severity != "warning" && severity != "error")
            {
                errors.Add("finding severity is not allowed");
            }
            Scalar(finding, "value", errors);
            Scalar(finding, "limit", errors);
        }
    }

    private static void Scalar(JsonElement parent, string name, List<string> errors)
    {
        if (parent.TryGetProperty(name, out var element) && (element.ValueKind == JsonValueKind.Object || element.ValueKind == JsonValueKind.Array))
        {
            errors.Add(name + " must be a number, string, boolean or null");
        }
    }

    private static void CheckKeys(JsonElement element, string[] keys, string what, List<string> errors)
    {
        foreach (var key in keys)
        {
            if (!element.TryGetProperty(key, out _))
            {
                errors.Add(what + " lacks key " + key);
            }
        }
        foreach (var property in element.EnumerateObject())
        {
            if (Array.IndexOf(keys, property.Name) < 0)
            {
                errors.Add(what + " has unexpected key " + property.Name);
            }
        }
    }

    private static string? Text(JsonElement parent, string name, int max, List<string> errors)
    {
        if (!parent.TryGetProperty(name, out var element))
        {
            return null;
        }
        if (element.ValueKind != JsonValueKind.String)
        {
            errors.Add(name + " must be a string");
            return null;
        }
        var text = element.GetString() ?? string.Empty;
        if (text.Length < 1 || text.Length > max)
        {
            errors.Add(name + " has an invalid length");
        }
        return text;
    }
}
