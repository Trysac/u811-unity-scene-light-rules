using System.Runtime.CompilerServices;
using System.Text.Json;
using Xunit;

namespace Trysac.UnitySceneLightRules.Tests;

/// <summary>Tests of the C5 report, its validator and the helper types.</summary>
public sealed class ReportTests
{
    private static readonly DateTimeOffset Now = new(2025, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static string Here([CallerFilePath] string path = "")
    {
        return path;
    }

    private static string Good()
    {
        var inputs = new List<InputFile> { new InputFile("b.asset", new string('a', 64)), new InputFile("a.asset", new string('b', 64)) };
        var findings = new List<Finding>
        {
            new Finding("hdr-off", "warning", "x", false, true, "m"),
            new Finding("shadow-distance", "error", "y", 2.5, 1L, "m"),
            new Finding("no-limit", "info", "z", null, null, "m"),
        };
        return Report.ToJson(Now, inputs, new string('c', 64), "pass", findings, "one line");
    }

    [Fact]
    public void AGeneratedReportValidatesAndIsSorted()
    {
        var json = Good();
        Assert.Empty(ReportValidator.Validate(json));
        Assert.True(json.IndexOf("a.asset", StringComparison.Ordinal) < json.IndexOf("b.asset", StringComparison.Ordinal));
        Assert.Contains("2025-01-02T03:04:05Z", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"pass\"", "\"bogus\"")]
    [InlineData("\"tool_version\"", "\"tool_versionx\"")]
    [InlineData("\"warning\"", "\"loud\"")]
    [InlineData("2025-01-02T03:04:05Z", "yesterday")]
    [InlineData("\"one line\"", "\"two\\nlines\"")]
    [InlineData("\"value\": false", "\"value\": {}")]
    [InlineData("\"limit\": true", "\"limit\": []")]
    [InlineData("\"tool\": \"unity-scene-light-rules\"", "\"tool\": 3")]
    [InlineData("\"tool\": \"unity-scene-light-rules\"", "\"tool\": \"\"")]
    [InlineData("\"inputs\": [", "\"inputs\": 3, \"x\": [")]
    [InlineData("\"findings\": [", "\"findings\": 3, \"y\": [")]
    public void InvalidReportsAreRejected(string from, string to)
    {
        var json = Good().Replace(from, to, StringComparison.Ordinal);
        Assert.NotEmpty(ReportValidator.Validate(json));
    }

    [Fact]
    public void BadShapesAreRejected()
    {
        Assert.NotEmpty(ReportValidator.Validate("not json"));
        Assert.NotEmpty(ReportValidator.Validate("[]"));
        Assert.NotEmpty(ReportValidator.Validate(new string(' ', 9 * 1024 * 1024)));
        Assert.NotEmpty(ReportValidator.Validate(Good().Replace(new string('a', 64), "short", StringComparison.Ordinal)));
        Assert.NotEmpty(ReportValidator.Validate(Good().Replace(new string('c', 64), "short", StringComparison.Ordinal)));
        Assert.NotEmpty(ReportValidator.Validate("{\"inputs\":[3],\"findings\":[3]}"));
        Assert.Throws<ArgumentNullException>(() => ReportValidator.Validate(null!));
    }

    [Fact]
    public void VerdictAndExitCodesFollowTheContract()
    {
        var none = new List<Finding>();
        var warning = new List<Finding> { new Finding("r", "warning", "s", null, null, "m") };
        var error = new List<Finding> { new Finding("r", "error", "s", null, null, "m") };
        Assert.Equal("pass", Report.Verdict(false, 1, none));
        Assert.Equal("advisory", Report.Verdict(false, 1, warning));
        Assert.Equal("fail", Report.Verdict(false, 1, error));
        Assert.Equal("not_measured", Report.Verdict(true, 1, none));
        Assert.Equal("not_measured", Report.Verdict(false, 0, none));
        Assert.Equal(0, Report.ExitCode("pass"));
        Assert.Equal(0, Report.ExitCode("advisory"));
        Assert.Equal(1, Report.ExitCode("fail"));
        Assert.Equal(3, Report.ExitCode("not_measured"));
    }

    [Fact]
    public void SummaryIsOneLineAtMostTwoHundredCharacters()
    {
        var notes = new List<string> { new string('n', 300), "line\nbreak" };
        var summary = Report.Summary("fail", 2, new List<Finding>(), notes);
        Assert.Equal(200, summary.Length);
        Assert.DoesNotContain('\n', summary);
        Assert.Equal("pass: 0 error(s), 0 warning(s), 1 input file(s)", Report.Summary("pass", 1, new List<Finding>(), new List<string>()));
    }

    [Fact]
    public void TheSchemaFileListsTheKeysOfTheWrittenReport()
    {
        var path = Path.Combine(Path.GetDirectoryName(Here())!, "..", "docs", "schemas", "c5-tool-report.v1.schema.json");
        using var schema = JsonDocument.Parse(File.ReadAllText(path));
        var required = schema.RootElement.GetProperty("required").EnumerateArray().Select(e => e.GetString() ?? string.Empty).OrderBy(s => s, StringComparer.Ordinal).ToList();
        using var report = JsonDocument.Parse(Good());
        var written = report.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.Equal(required, written);
        Assert.False(schema.RootElement.GetProperty("additionalProperties").GetBoolean());
    }
}
