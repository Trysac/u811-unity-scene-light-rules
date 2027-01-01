using Xunit;

namespace Trysac.UnitySceneLightRules.Tests;

/// <summary>GUIDs of packages: unpacked by Unity, linked with "file:", or not on disk yet.</summary>
public sealed class PackageFoldersTests
{
    private const string LitShader = "Shader \"Universal Render Pipeline/Lit\" {}\n";

    [Fact]
    public void AShaderAndAScriptInThePackageCacheAreKnown()
    {
        using var p = FixtureProject.Create();
        p.Write("Packages/manifest.json", """{"dependencies":{"com.unity.render-pipelines.universal":"17.3.0"}}""");
        p.Asset("Library/PackageCache/com.unity.render-pipelines.universal@1a2b/Shaders/Lit.shader", LitShader, 11);
        p.Write("Assets/Materials/Package.mat", FixtureProject.Mat(FixtureProject.Guid32(11)));
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.DefaultBody + Script(11)));
        Assert.Empty(p.Check().Findings);
    }

    [Fact]
    public void APackageLinkedWithFileOutsideTheProjectIsRead()
    {
        using var p = FixtureProject.Create();
        using var other = new FixtureProject();
        other.Asset("Shaders/Lit.shader", LitShader, 11);
        other.Asset("Shaders/Old.shader", "Shader \"Old/Diffuse\" {}\n", 12);
        p.Write("Packages/manifest.json", Manifest("file:" + other.Root.Replace('\\', '/')));
        p.Write("Assets/Materials/Package.mat", FixtureProject.Mat(FixtureProject.Guid32(11)));
        p.Write("Assets/Materials/Wrong.mat", FixtureProject.Mat(FixtureProject.Guid32(12)));
        var result = p.Check();
        var finding = Assert.Single(result.Findings);
        Assert.Equal("material-pipeline-mismatch", finding.Rule);
        Assert.Equal("Assets/Materials/Wrong.mat", finding.Subject);
        Assert.Contains(result.Inputs, i => string.Equals(i.Path, "Packages/com.example.look/Shaders/Lit.shader", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Inputs, i => i.Path.Contains(other.Root.Replace('\\', '/'), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("17.3.0", true)]
    [InlineData("file:look.tgz", true)]
    [InlineData("file:../Look", false)]
    public void AnUnknownGuidNamesTheMissingPackageCacheOnlyWhenAPackageNeedsIt(string source, bool named)
    {
        using var p = FixtureProject.Create();
        p.Write("Packages/manifest.json", Manifest(source));
        p.Write("Assets/Materials/Lost.mat", FixtureProject.Mat(FixtureProject.Guid32(11)));
        p.Write("Assets/Scenes/Main.unity", FixtureProject.Scene(FixtureProject.DefaultBody + Script(11)));
        var findings = p.Check().Findings;
        Assert.Equal(2, findings.Count);
        Assert.Contains(findings, f => string.Equals(f.Rule, "broken-reference", StringComparison.Ordinal));
        Assert.Contains(findings, f => string.Equals(f.Rule, "material-shader-missing", StringComparison.Ordinal));
        Assert.All(findings, f => Assert.Equal(named, f.Message.Contains("Library/PackageCache", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"dependencies":[]}""")]
    [InlineData("""{"dependencies":{"com.example.look":3}}""")]
    public void AManifestWithoutUsableDependenciesLinksNothing(string manifest)
    {
        using var p = FixtureProject.Create();
        p.Write("Packages/manifest.json", manifest);
        Assert.Empty(p.Check().Findings);
    }

    [Fact]
    public void AManifestThatIsNotJsonIsNotMeasured()
    {
        using var p = FixtureProject.Create();
        p.Write("Packages/manifest.json", "{");
        var error = Assert.Throws<ToolException>(() => p.Check());
        Assert.Equal(3, error.ExitCode);
    }

    private static string Manifest(string source)
    {
        return "{\"dependencies\":{\"com.example.look\":\"" + source + "\"}}";
    }

    private static string Script(int guid)
    {
        return "--- !u!114 &14\nMonoBehaviour:\n  m_GameObject: {fileID: 10}\n  m_Script: {fileID: 11500000, guid: " + FixtureProject.Guid32(guid) + ", type: 3}\n";
    }
}
