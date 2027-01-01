using System.Text;
using Xunit;

namespace Trysac.UnitySceneLightRules.Tests;

/// <summary>Tests of the rules reader, the YAML reader and the small value types.</summary>
public sealed class RulesAndYamlTests
{
    private static Rules Parse(string json)
    {
        return Rules.Parse(Encoding.UTF8.GetBytes(json));
    }

    [Fact]
    public void Sha256MatchesThePublishedVector()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Hashing.Sha256Hex(Encoding.ASCII.GetBytes("abc")));
        Assert.Throws<ArgumentNullException>(() => Hashing.Sha256Hex(null!));
    }

    [Fact]
    public void RulesReadTypedValues()
    {
        var rules = Parse("{\"a\":{\"b\":2.5},\"flag\":true,\"name\":\"x\",\"list\":[\"p\",\"q\"],\"nothing\":null}");
        Assert.Equal(2.5, rules.GetNumber("a", "b"));
        Assert.True(rules.GetBool("flag"));
        Assert.Equal("x", rules.GetString("name"));
        Assert.Equal(2, rules.GetStringList("list")!.Count);
        Assert.Null(rules.GetNumber("nothing"));
        Assert.Null(rules.GetNumber("a", "missing"));
        Assert.Null(rules.GetString("name", "deeper"));
        Assert.Null(rules.GetBool("missing"));
        Assert.Null(rules.GetStringList("missing"));
        Assert.Equal(64, rules.Sha256.Length);
    }

    [Fact]
    public void RulesRejectWrongTypes()
    {
        var rules = Parse("{\"s\":\"x\",\"n\":1,\"l\":[1]}");
        Assert.Throws<ToolException>(() => rules.GetNumber("s"));
        Assert.Throws<ToolException>(() => rules.GetBool("n"));
        Assert.Throws<ToolException>(() => rules.GetString("n"));
        Assert.Throws<ToolException>(() => rules.GetStringList("n"));
        Assert.Throws<ToolException>(() => rules.GetStringList("l"));
        Assert.Throws<ArgumentNullException>(() => Rules.Parse(null!));
        var deep = new string('[', 40) + new string(']', 40);
        Assert.Throws<ToolException>(() => Parse("{\"a\":" + deep + "}"));
    }

    [Fact]
    public void YamlSplitsDocumentsAndReadsFields()
    {
        var docs = UnityYaml.Split(FixtureProject.Scene(FixtureProject.Go("1", "Sun") + FixtureProject.Xform("4", "1", "2")));
        Assert.Equal(2, docs.Count);
        Assert.Equal(1, docs[0].ClassId);
        Assert.Equal("1", docs[0].FileId);
        Assert.Equal("Sun", UnityYaml.Field(docs[0].Body, "m_Name"));
        Assert.Null(UnityYaml.Field(docs[0].Body, "m_Other"));
        Assert.Equal("1", UnityYaml.FlowFileId(docs[1].Body, "m_GameObject"));
        Assert.Null(UnityYaml.FlowFileId(docs[1].Body, "m_Nope"));
        var scale = UnityYaml.Vector(docs[1].Body, "m_LocalScale");
        Assert.Equal(2.0, scale!.Value.X);
        Assert.Empty(UnityYaml.Split("no headers here"));
    }

    [Fact]
    public void VectorsNeedThreeFiniteComponents()
    {
        Assert.Null(UnityYaml.Vector("s: {x: 1, y: 2}", "s"));
        Assert.Null(UnityYaml.Vector("s: {x: 1, y: NaN, z: 3}", "s"));
        Assert.Null(UnityYaml.Vector("s: {x: 1, y: 2, z: abc}", "s"));
        Assert.Null(UnityYaml.Vector("nothing", "s"));
        Assert.Equal(-3.0, UnityYaml.Vector("s: {x: 1, y: 2, z: -3}", "s")!.Value.Z);
    }

    [Fact]
    public void ReferencesAndGuidsAreRead()
    {
        var guid = FixtureProject.Guid32(3);
        Assert.Equal((true, guid), UnityYaml.RefGuid("m: {fileID: 1, guid: " + guid + ", type: 2}", "m"));
        Assert.Equal((true, (string?)null), UnityYaml.RefGuid("m: {fileID: 0}", "m"));
        Assert.Equal((true, (string?)null), UnityYaml.RefGuid("m: {fileID: 1, guid: " + new string('0', 32) + ", type: 2}", "m"));
        Assert.Equal((false, (string?)null), UnityYaml.RefGuid("x: 1", "m"));
        var text = "guid: " + guid + " guid: " + guid + " guid: " + guid + "0 guid: " + FixtureProject.Guid32(4);
        Assert.Equal(2, UnityYaml.AllGuids(text).Count);
        Assert.Equal(guid, UnityYaml.MetaGuidOf("fileFormatVersion: 2\nguid: " + guid + "\n"));
        Assert.Null(UnityYaml.MetaGuidOf("nothing"));
        Assert.Equal("A/B", UnityYaml.ShaderName("Shader \"A/B\" {}"));
        Assert.Null(UnityYaml.ShaderName("none"));
        Assert.Equal(1, UnityYaml.ShadowType("m_Shadows:\n  m_Type: 1\n"));
        Assert.Null(UnityYaml.ShadowType("m_Shadows:\n  m_Other: 1\n"));
    }

    [Fact]
    public void QualityBlocksStopAtTheNextTopLevelKey()
    {
        var text = "  m_QualitySettings:\n  - serializedVersion: 5\n    name: A\n\n    x: 1\n  - serializedVersion: 5\n    name: B\n  m_Other: 1\n  - stray\n";
        var levels = UnityYaml.QualityLevels(text);
        Assert.Equal(2, levels.Count);
        Assert.Equal("A", UnityYaml.Field(levels[0], "name"));
        Assert.Equal("B", UnityYaml.Field(levels[1], "name"));
    }

    [Fact]
    public void FindingsValidateTheirArguments()
    {
        var clipped = new Finding("r", "info", new string('s', 400), 3, 1.5, new string('m', 400));
        Assert.Equal(300, clipped.Subject.Length);
        Assert.Equal(300, clipped.Message.Length);
        Assert.Equal(3L, clipped.Value);
        Assert.Null(new Finding("r", "info", "s", double.NaN, null, "m").Value);
        Assert.Throws<ToolException>(() => new Finding("", "info", "s", null, null, "m"));
        Assert.Throws<ToolException>(() => new Finding("r", "fatal", "s", null, null, "m"));
        Assert.Throws<ToolException>(() => new Finding("r", "info", "s", new object(), null, "m"));
    }

    [Fact]
    public void ToolExceptionKeepsCodeExitCodeAndClipsMessages()
    {
        var cause = new InvalidOperationException("cause");
        Assert.Equal("tool-error", new ToolException().Code);
        Assert.Equal("custom", new ToolException("custom").Message);
        Assert.Same(cause, new ToolException("custom", cause).InnerException);
        var error = new ToolException("my-code", new string('x', 500), 3);
        Assert.Equal(200, error.Message.Length);
        Assert.Equal("my-code", error.Code);
        Assert.Equal(3, error.ExitCode);
        Assert.Equal(string.Empty, new ToolException("c", null!, 2).Message.Length == 0 ? string.Empty : "x");
    }

    [Fact]
    public void SafeFileEnforcesExistenceAndSize()
    {
        using var p = new FixtureProject();
        p.Write("a.txt", "12345");
        var path = Path.Combine(p.Root, "a.txt");
        Assert.Equal(5, SafeFile.ReadAllBytes(path, "a.txt", 10, 3).Length);
        Assert.Equal(3, Assert.Throws<ToolException>(() => SafeFile.ReadAllBytes(path, "a.txt", 2, 3)).ExitCode);
        Assert.Equal("file-missing", Assert.Throws<ToolException>(() => SafeFile.ReadAllBytes(path + "x", "a.txt", 10, 3)).Code);
    }
}
