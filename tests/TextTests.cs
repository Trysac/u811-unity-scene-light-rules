using System.Runtime.CompilerServices;
using Xunit;

namespace Trysac.UnitySceneLightRules.Tests;

/// <summary>Tests of the rules over generated projects.</summary>
public sealed class CheckerTests
{
    private static List<Finding> Of(CheckResult result, string rule)
    {
        return result.Findings.Where(f => f.Rule == rule).ToList();
    }

    private static string Verdict(CheckResult result)
    {
        return Report.Verdict(false, result.Inputs.Count, result.Findings);
    }

    private static string Here([CallerFilePath] string path = "")
    {
        return path;
    }

    [Fact]
    public void EveryLevelOnMobileProfileIsAnErrorPerLevel()
    {
        using var p = FixtureProject.Create(before: true);
        var result = p.Check();
        var found = Of(result, "quality-level-profile");
        Assert.Equal(3, found.Count);
        Assert.All(found, f => Assert.Equal("error", f.Severity));
        Assert.All(found, f => Assert.Equal("Mobile_RPAsset", f.Value));
        Assert.Equal("fail", Verdict(result));
    }

    [Fact]
    public void TheCorrectedProjectPasses()
    {
        using var p = FixtureProject.Create();
        var result = p.Check();
        Assert.Empty(result.Findings);
        Assert.NotEmpty(result.Inputs);
        Assert.Equal("pass", Verdict(result));
    }

    [Fact]
    public void UrpValuesOutsideTheRulesReportValueAndLimit()
    {
        using var p = FixtureProject.Create();
        p.Asset("Assets/Settings/Low_RPAsset.asset", FixtureProject.Urp("0", "500", "8"), 1);
        p.Asset("Assets/Settings/Medium_RPAsset.asset", FixtureProject.Urp("1", "5", "1"), 2);
        var result = p.Check();
        var hdr = Assert.Single(Of(result, "hdr-off"));
        Assert.Equal(false, hdr.Value);
        Assert.Equal(true, hdr.Limit);
        var distance = Of(result, "shadow-distance");
        Assert.Contains(distance, f => (double)f.Value! == 500 && (double)f.Limit! == 150);
        Assert.Contains(distance, f => (double)f.Value! == 5 && (double)f.Limit! == 20);
        var cascades = Of(result, "shadow-cascades");
        Assert.Contains(cascades, f => (double)f.Value! == 8 && (double)f.Limit! == 4);
        Assert.Contains(cascades, f => (double)f.Value! == 1 && (double)f.Limit! == 2);
        Assert.Equal("fail", Verdict(result));
    }

    [Fact]
    public void ALightThatCastsShadowsIsNamed()
    {
        using var p = FixtureProject.Create();
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.Go("1", "Sun") + FixtureProject.Light("2", "1", "2")));
        var found = Assert.Single(Of(p.Check(), "light-shadows"));
        Assert.Contains("Sun", found.Subject, StringComparison.Ordinal);
        Assert.Equal("soft", found.Value);
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.Go("1", "Lamp") + FixtureProject.Light("2", "1", "1")));
        Assert.Equal("hard", Assert.Single(Of(p.Check(), "light-shadows")).Value);
        p.Write("rules.json", FixtureProject.BaseRules.Replace("\"allow_light_shadows\":false", "\"allow_light_shadows\":true", StringComparison.Ordinal));
        Assert.Empty(Of(p.Check(), "light-shadows"));
    }

    [Fact]
    public void ALightWithoutShadowFieldIsUnreadable()
    {
        using var p = FixtureProject.Create();
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.Go("1", "Sun") + FixtureProject.LightWithoutShadows("2", "1")));
        var result = p.Check();
        Assert.Single(Of(result, "unreadable-field"));
        Assert.NotEqual("pass", Verdict(result));
    }

    [Fact]
    public void GammaColourSpaceIsAnError()
    {
        using var p = FixtureProject.Create();
        p.Write("ProjectSettings/ProjectSettings.asset", FixtureProject.Header + "--- !u!129 &1\nPlayerSettings:\n  m_ActiveColorSpace: 0\n");
        var found = Assert.Single(Of(p.Check(), "colour-space-linear"));
        Assert.Equal("error", found.Severity);
        Assert.Equal("Gamma", found.Value);
    }

    [Fact]
    public void UnknownColourSpaceValueIsUnreadable()
    {
        using var p = FixtureProject.Create();
        p.Write("ProjectSettings/ProjectSettings.asset", FixtureProject.Header + "--- !u!129 &1\nPlayerSettings:\n  m_ActiveColorSpace: 7\n");
        Assert.Single(Of(p.Check(), "unreadable-field"));
    }

    [Fact]
    public void MaterialsWithMissingOrForeignShadersAreNamed()
    {
        using var p = FixtureProject.Create();
        p.Write("Assets/Materials/Gone.mat", FixtureProject.Mat(FixtureProject.Guid32(9)));
        p.Asset("Assets/Shaders/Legacy.shader", "Shader \"Legacy Shaders/Diffuse\" {}\n", 6);
        p.Write("Assets/Materials/Old.mat", FixtureProject.Mat(FixtureProject.Guid32(6)));
        p.Write("Assets/Materials/Builtin.mat", FixtureProject.Mat("0000000000000000f000000000000000"));
        p.Write("Assets/Materials/None.mat", FixtureProject.Header + "--- !u!21 &1\nMaterial:\n  m_Shader: {fileID: 0}\n");
        p.Write("Assets/Materials/NoField.mat", FixtureProject.Header + "--- !u!21 &1\nMaterial:\n  m_Name: X\n");
        var result = p.Check();
        var missing = Of(result, "material-shader-missing");
        Assert.Contains(missing, f => f.Subject == "Assets/Materials/Gone.mat" && (string?)f.Value == FixtureProject.Guid32(9));
        Assert.Contains(missing, f => f.Subject == "Assets/Materials/None.mat");
        var mismatch = Of(result, "material-pipeline-mismatch");
        Assert.Contains(mismatch, f => f.Subject == "Assets/Materials/Old.mat" && (string?)f.Value == "Legacy Shaders/Diffuse");
        Assert.Contains(mismatch, f => f.Subject == "Assets/Materials/Builtin.mat");
        Assert.Contains(Of(result, "unreadable-field"), f => f.Subject == "Assets/Materials/NoField.mat");
    }

    [Fact]
    public void ShaderGraphExternalGuidsAndUnreadableShaderNames()
    {
        using var p = FixtureProject.Create();
        p.Asset("Assets/Shaders/Fancy.shadergraph", "{}", 6);
        p.Write("Assets/Materials/Graph.mat", FixtureProject.Mat(FixtureProject.Guid32(6)));
        p.Asset("Assets/Shaders/Odd.txt", "x", 8);
        p.Write("Assets/Materials/Odd.mat", FixtureProject.Mat(FixtureProject.Guid32(8)));
        p.Asset("Assets/Shaders/Bare.shader", "nothing here", 10);
        p.Write("Assets/Materials/Bare.mat", FixtureProject.Mat(FixtureProject.Guid32(10)));
        p.Write("Assets/Materials/Package.mat", FixtureProject.Mat(FixtureProject.Guid32(11)));
        var first = p.Check();
        Assert.Contains(Of(first, "material-pipeline-mismatch"), f => f.Subject == "Assets/Materials/Graph.mat");
        Assert.Contains(Of(first, "material-shader-missing"), f => f.Subject == "Assets/Materials/Package.mat");
        Assert.Contains(Of(first, "unreadable-field"), f => f.Subject == "Assets/Materials/Odd.mat");
        Assert.Contains(Of(first, "unreadable-field"), f => f.Subject == "Assets/Materials/Bare.mat");
        p.Write("rules.json", FixtureProject.BaseRules.Replace("\"colour_space\"", "\"known_external_guids\":[\"" + FixtureProject.Guid32(11) + "\"],\"colour_space\"", StringComparison.Ordinal));
        Assert.DoesNotContain(Of(p.Check(), "material-shader-missing"), f => f.Subject == "Assets/Materials/Package.mat");
    }

    [Fact]
    public void MissingAllowedPrefixesIsNoLimit()
    {
        using var p = FixtureProject.Create();
        p.Write("rules.json", FixtureProject.BaseRules.Replace(",\"allowed_shader_prefixes\":[\"Universal Render Pipeline/\"]", string.Empty, StringComparison.Ordinal));
        Assert.Contains(Of(p.Check(), "no-limit"), f => f.Subject == "allowed_shader_prefixes");
    }

    [Fact]
    public void UncompressedTexturesAreNamed()
    {
        using var p = FixtureProject.Create();
        p.Write("Assets/Textures/Big.png", "png");
        p.Write("Assets/Textures/Big.png.meta", FixtureProject.Meta(FixtureProject.Guid32(8)) + "TextureImporter:\n  textureCompression: 0\n");
        p.Write("Assets/Textures/Odd.jpg", "jpg");
        p.Write("Assets/Textures/Odd.jpg.meta", FixtureProject.Meta(FixtureProject.Guid32(9)) + "NativeFormatImporter:\n  x: 1\n");
        p.Write("Assets/Textures/NoField.tga", "tga");
        p.Write("Assets/Textures/NoField.tga.meta", FixtureProject.Meta(FixtureProject.Guid32(10)) + "TextureImporter:\n  x: 1\n");
        var result = p.Check();
        Assert.Equal("Assets/Textures/Big.png", Assert.Single(Of(result, "texture-uncompressed")).Subject);
        var unreadable = Of(result, "unreadable-field");
        Assert.Contains(unreadable, f => f.Subject == "Assets/Textures/Odd.jpg");
        Assert.Contains(unreadable, f => f.Subject == "Assets/Textures/NoField.tga");
    }

    [Fact]
    public void ABrokenGuidNamesSceneAndGuid()
    {
        using var p = FixtureProject.Create();
        var bad = FixtureProject.Guid32(12);
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.DefaultBody + "--- !u!114 &50\nMonoBehaviour:\n  m_Script: {fileID: 11500000, guid: " + bad + ", type: 3}\n  m_Other: {fileID: 1, guid: " + bad + ", type: 3}\n"));
        var found = Assert.Single(Of(p.Check(), "broken-reference"));
        Assert.Equal("Assets/Scenes/Main.unity", found.Subject);
        Assert.Equal(bad, found.Value);
        Assert.Contains(bad, found.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LargeObjectsWithoutColliderAreNamed()
    {
        using var p = FixtureProject.Create();
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.Go("10", "Floor") + FixtureProject.Xform("11", "10", "3") + FixtureProject.Mesh("12", "10", "10202", FixtureProject.BuiltinMesh) + FixtureProject.Go("20", "Pebble") + FixtureProject.Xform("21", "20", "0.5") + FixtureProject.Mesh("22", "20", "10207", FixtureProject.BuiltinMesh)));
        var found = Assert.Single(Of(p.Check(), "missing-collider"));
        Assert.Contains("Floor", found.Subject, StringComparison.Ordinal);
        Assert.Equal(3.0, found.Value);
        Assert.Equal(1.0, found.Limit);
    }

    [Fact]
    public void AnUnreadableSizeIsReportedNotPassed()
    {
        using var p = FixtureProject.Create();
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.Go("10", "Statue") + FixtureProject.Xform("11", "10", "3") + FixtureProject.Mesh("12", "10", "1", FixtureProject.Guid32(5)) + FixtureProject.Go("20", "NoScale") + FixtureProject.Mesh("22", "20", "10202", FixtureProject.BuiltinMesh)));
        var result = p.Check();
        Assert.Empty(Of(result, "missing-collider"));
        Assert.Equal(2, Of(result, "unreadable-field").Count);
        Assert.NotEqual("pass", Verdict(result));
    }

    [Fact]
    public void AMissingLimitIsANoLimitError()
    {
        using var p = FixtureProject.Create();
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.Go("1", "Sun") + FixtureProject.Light("2", "1", "0") + FixtureProject.Go("10", "Floor") + FixtureProject.Xform("11", "10", "3") + FixtureProject.Mesh("12", "10", "10202", FixtureProject.BuiltinMesh)));
        var rules = FixtureProject.BaseRules
            .Replace("\"collider_min_size_m\":1.0,", string.Empty, StringComparison.Ordinal)
            .Replace("\"hdr_required\":true,", string.Empty, StringComparison.Ordinal)
            .Replace("\"shadow_distance_min\":20,", string.Empty, StringComparison.Ordinal)
            .Replace("\"allow_light_shadows\":false,", string.Empty, StringComparison.Ordinal)
            .Replace("\"colour_space\":\"Linear\",", string.Empty, StringComparison.Ordinal)
            .Replace("\"Standalone\":\"Low_RPAsset\"", "\"Other\":\"Low_RPAsset\"", StringComparison.Ordinal);
        p.Write("rules.json", rules);
        var result = p.Check();
        var subjects = Of(result, "no-limit").Select(f => f.Subject).ToList();
        Assert.Contains("collider_min_size_m", subjects);
        Assert.Contains("hdr_required", subjects);
        Assert.Contains("shadow_distance_min", subjects);
        Assert.Contains("allow_light_shadows", subjects);
        Assert.Contains("colour_space", subjects);
        Assert.Contains("quality_levels.Low.Standalone", subjects);
        Assert.All(Of(result, "no-limit"), f => Assert.Equal("error", f.Severity));
        Assert.Equal("fail", Verdict(result));
    }

    [Fact]
    public void AMissingPlatformIsNoLimit()
    {
        using var p = FixtureProject.Create();
        p.Write("rules.json", FixtureProject.BaseRules.Replace("\"platform\":\"Standalone\",", string.Empty, StringComparison.Ordinal));
        Assert.Contains(Of(p.Check(), "no-limit"), f => f.Subject == "platform");
    }

    [Fact]
    public void AnAbsentUrpFieldIsUnreadableAndNeverPasses()
    {
        using var p = FixtureProject.Create();
        p.Asset("Assets/Settings/High_RPAsset.asset", FixtureProject.Header + "--- !u!114 &1\nMonoBehaviour:\n  m_SupportsHDR: 1\n  m_ShadowDistance: 50\n", 3);
        var result = p.Check();
        var found = Assert.Single(Of(result, "unreadable-field"));
        Assert.Contains("m_ShadowCascadeCount", found.Message, StringComparison.Ordinal);
        Assert.Null(found.Value);
        Assert.Equal("fail", Verdict(result));
    }

    [Fact]
    public void MissingProjectFilesAreUnreadable()
    {
        using var p = FixtureProject.Create();
        File.Delete(Path.Combine(p.Root, "ProjectSettings/QualitySettings.asset"));
        File.Delete(Path.Combine(p.Root, "ProjectSettings/ProjectSettings.asset"));
        var result = p.Check();
        Assert.Equal(2, Of(result, "unreadable-field").Count);
    }

    [Fact]
    public void QualityFileWithoutLevelsOrReferencesIsUnreadable()
    {
        using var p = FixtureProject.Create();
        p.Write("ProjectSettings/QualitySettings.asset", FixtureProject.Header + "--- !u!47 &1\nQualitySettings:\n  serializedVersion: 5\n");
        Assert.Single(Of(p.Check(), "unreadable-field"));
        p.Write("ProjectSettings/QualitySettings.asset", FixtureProject.Header + "--- !u!47 &1\nQualitySettings:\n  m_QualitySettings:\n  - serializedVersion: 5\n    pixelLightCount: 2\n  - serializedVersion: 5\n    name: NoPipeline\n  - serializedVersion: 5\n    name: Empty\n    customRenderPipeline: {fileID: 0}\n  - serializedVersion: 5\n    name: Ghost\n    customRenderPipeline: {fileID: 1, guid: " + FixtureProject.Guid32(14) + ", type: 2}\n");
        var result = p.Check();
        Assert.Equal(3, Of(result, "unreadable-field").Count);
        Assert.Contains(Of(result, "no-limit"), f => f.Subject == "quality_levels.Empty.Standalone");
    }

    [Fact]
    public void AMissingPipelineAssetFileIsUnreadable()
    {
        using var p = FixtureProject.Create();
        File.Delete(Path.Combine(p.Root, "Assets/Settings/High_RPAsset.asset"));
        Assert.Single(Of(p.Check(), "unreadable-field"));
    }

    [Fact]
    public void EveryMessageStatesItsReasonAndEveryCodeIsDocumented()
    {
        using var p = FixtureProject.Create(before: true);
        p.Write("ProjectSettings/ProjectSettings.asset", FixtureProject.Header + "--- !u!129 &1\nPlayerSettings:\n  m_ActiveColorSpace: 0\n");
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.Go("1", "Sun") + FixtureProject.Light("2", "1", "2") + FixtureProject.Go("10", "Floor") + FixtureProject.Xform("11", "10", "3") + FixtureProject.Mesh("12", "10", "10202", FixtureProject.BuiltinMesh) + "--- !u!114 &50\nMonoBehaviour:\n  m_Script: {guid: " + FixtureProject.Guid32(12) + "}\n"));
        p.Write("Assets/Materials/Gone.mat", FixtureProject.Mat(FixtureProject.Guid32(9)));
        p.Asset("Assets/Shaders/Legacy.shader", "Shader \"Legacy Shaders/Diffuse\" {}\n", 6);
        p.Write("Assets/Materials/Old.mat", FixtureProject.Mat(FixtureProject.Guid32(6)));
        p.Asset("Assets/Settings/Mobile_RPAsset.asset", FixtureProject.Urp("0", "5", "1"), 4);
        p.Write("Assets/Textures/Big.png", "png");
        p.Write("Assets/Textures/Big.png.meta", FixtureProject.Meta(FixtureProject.Guid32(8)) + "TextureImporter:\n  textureCompression: 0\n");
        var result = p.Check();
        Assert.All(result.Findings, f => Assert.Contains("because", f.Message, StringComparison.Ordinal));
        var docs = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "docs", "rules.md"));
        foreach (var code in RuleCodes.All)
        {
            var at = docs.IndexOf("## `" + code + "`", StringComparison.Ordinal);
            Assert.True(at >= 0, code);
            var end = docs.IndexOf("\n## ", at + 1, StringComparison.Ordinal);
            var section = end < 0 ? docs.Substring(at) : docs.Substring(at, end - at);
            Assert.Contains("Reason:", section, StringComparison.Ordinal);
            Assert.Contains("https://", section, StringComparison.Ordinal);
        }
        Assert.All(result.Findings, f => Assert.Contains(f.Rule, RuleCodes.All));
        Assert.Equal(11, result.Findings.Select(f => f.Rule).Distinct().Count());
    }

    [Fact]
    public void FindingsCarryAMessageAndRulesAreInDocsRulesMd()
    {
        using var p = FixtureProject.Create(before: true);
        var docs = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Here())!, "..", "docs/rules.md"));
        var finding = p.Check().Findings[0];
        Assert.Contains(finding.Rule, docs, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(finding.Message), "message");
    }

    [Fact]
    public void TheCoreDoesNotReferenceProjectAuditor()
    {
        var names = typeof(ProjectChecker).Assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty);
        Assert.DoesNotContain(names, n => n.Contains("Unity.ProjectAuditor", StringComparison.Ordinal));
    }

    [Fact]
    public void ABinarySceneIsRefused()
    {
        using var p = FixtureProject.Create();
        p.WriteBytes("Assets/Scenes/Bin.unity", new byte[] { 0x55, 0x6E, 0x69, 0x74, 0x79, 0x46, 0x53, 0x00, 0x01 });
        var error = Assert.Throws<ToolException>(() => p.Check());
        Assert.Contains("use Force Text", error.Message, StringComparison.Ordinal);
        Assert.Equal(3, error.ExitCode);
    }

    [Fact]
    public void AByteOrderMarkIsAccepted()
    {
        using var p = FixtureProject.Create();
        var bom = new byte[] { 0xEF, 0xBB, 0xBF };
        var text = System.Text.Encoding.UTF8.GetBytes(FixtureProject.Scene(FixtureProject.DefaultBody));
        p.WriteBytes("Assets/Scenes/Main.unity", bom.Concat(text).ToArray());
        Assert.Empty(p.Check().Findings);
    }

    [Fact]
    public void ArgumentsAndRootAreChecked()
    {
        var rules = Rules.Parse(System.Text.Encoding.UTF8.GetBytes(FixtureProject.BaseRules));
        Assert.Throws<ArgumentNullException>(() => ProjectChecker.Run(null!, rules));
        Assert.Throws<ArgumentNullException>(() => ProjectChecker.Run("x", null!));
        var error = Assert.Throws<ToolException>(() => ProjectChecker.Run(Path.Combine(Path.GetTempPath(), "usl-does-not-exist"), rules));
        Assert.Equal("root-missing", error.Code);
    }

    [Fact]
    public void AnEmptyProjectIsNotMeasured()
    {
        using var p = new FixtureProject();
        p.Write("rules.json", FixtureProject.BaseRules);
        var result = p.Check();
        Assert.Empty(result.Inputs);
        Assert.Equal("not_measured", Verdict(result));
    }
}
