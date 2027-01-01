using System.Globalization;

namespace Trysac.UnitySceneLightRules.Tests;

/// <summary>A synthetic Unity project written into a temporary folder (hand written, never saved by Unity).</summary>
internal sealed class FixtureProject : IDisposable
{
    public const string Header = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n";

    public const string BuiltinMesh = "0000000000000000e000000000000000";

    public const string BaseRules = """{"platform":"Standalone","quality_levels":{"Low":{"Standalone":"Low_RPAsset"},"Medium":{"Standalone":"Medium_RPAsset"},"High":{"Standalone":"High_RPAsset"}},"hdr_required":true,"shadow_distance_min":20,"shadow_distance_max":150,"shadow_cascades_min":2,"shadow_cascades_max":4,"allow_light_shadows":false,"colour_space":"Linear","collider_min_size_m":1.0,"allowed_shader_prefixes":["Universal Render Pipeline/"],"scene_validator_args":["{project}","--json","{report}"]}""";

    public static readonly string DefaultBody = Go("1", "Sun") + Light("2", "1", "0") + Go("10", "Floor") + Xform("11", "10", "3") + Mesh("12", "10", "10202", BuiltinMesh) + Box("13", "10");

    public FixtureProject()
    {
        Root = Directory.CreateTempSubdirectory("usl-").FullName;
    }

    public string Root { get; }

    public string RulesPath => Path.Combine(Root, "rules.json");

    public static string Guid32(int n) => new string('a', 31) + n.ToString("x", CultureInfo.InvariantCulture);

    public static string Meta(string guid) => "fileFormatVersion: 2\nguid: " + guid + "\n";

    public static string Go(string id, string name) => "--- !u!1 &" + id + "\nGameObject:\n  m_Name: " + name + "\n";

    public static string Light(string id, string go, string shadows) => "--- !u!108 &" + id + "\nLight:\n  m_GameObject: {fileID: " + go + "}\n  m_Shadows:\n    m_Type: " + shadows + "\n    m_Resolution: -1\n";

    public static string LightWithoutShadows(string id, string go) => "--- !u!108 &" + id + "\nLight:\n  m_GameObject: {fileID: " + go + "}\n";

    public static string Xform(string id, string go, string scale) => "--- !u!4 &" + id + "\nTransform:\n  m_GameObject: {fileID: " + go + "}\n  m_LocalScale: {x: " + scale + ", y: " + scale + ", z: " + scale + "}\n";

    public static string Mesh(string id, string go, string fileId, string guid) => "--- !u!33 &" + id + "\nMeshFilter:\n  m_GameObject: {fileID: " + go + "}\n  m_Mesh: {fileID: " + fileId + ", guid: " + guid + ", type: 0}\n";

    public static string Box(string id, string go) => "--- !u!65 &" + id + "\nBoxCollider:\n  m_GameObject: {fileID: " + go + "}\n";

    public static string Scene(string body) => Header + body;

    public static string Mat(string shaderGuid) => Header + "--- !u!21 &2100000\nMaterial:\n  m_Name: M\n  m_Shader: {fileID: 4800000, guid: " + shaderGuid + ", type: 3}\n";

    public static string Urp(string hdr, string distance, string cascades) => Header + "--- !u!114 &11400000\nMonoBehaviour:\n  m_SupportsHDR: " + hdr + "\n  m_ShadowDistance: " + distance + "\n  m_ShadowCascadeCount: " + cascades + "\n";

    public static string Level(string name, string guid) => "  - serializedVersion: 5\n    name: " + name + "\n    pixelLightCount: 2\n    customRenderPipeline: {fileID: 11400000, guid: " + guid + ", type: 2}\n";

    public static FixtureProject Create(bool before = false)
    {
        var p = new FixtureProject();
        p.Write("rules.json", BaseRules);
        p.Write("ProjectSettings/ProjectSettings.asset", Header + "--- !u!129 &1\nPlayerSettings:\n  m_ActiveColorSpace: 1\n");
        var low = before ? 4 : 1;
        var medium = before ? 4 : 2;
        var high = before ? 4 : 3;
        p.Write(
            "ProjectSettings/QualitySettings.asset",
            Header + "--- !u!47 &1\nQualitySettings:\n  serializedVersion: 5\n  m_QualitySettings:\n" + Level("Low", Guid32(low)) + Level("Medium", Guid32(medium)) + Level("High", Guid32(high)) + "  m_TextureMipmapLimitGroupNames: []\n");
        p.Asset("Assets/Settings/Low_RPAsset.asset", Urp("1", "50", "4"), 1);
        p.Asset("Assets/Settings/Medium_RPAsset.asset", Urp("1", "50", "4"), 2);
        p.Asset("Assets/Settings/High_RPAsset.asset", Urp("1", "50", "4"), 3);
        p.Asset("Assets/Settings/Mobile_RPAsset.asset", Urp("0", "25", "1"), 4);
        p.Asset("Assets/Shaders/Lit.shader", "Shader \"Universal Render Pipeline/Lit\" {}\n", 5);
        p.Write("Assets/Materials/Ok.mat", Mat(Guid32(5)));
        p.Write("Assets/Scenes/Main.unity", Scene(DefaultBody));
        p.Write("Assets/Textures/T.png", "png");
        p.Write("Assets/Textures/T.png.meta", Meta(Guid32(7)) + "TextureImporter:\n  textureCompression: 1\n");
        return p;
    }

    public void Write(string rel, string content)
    {
        var full = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    public void WriteBytes(string rel, byte[] content)
    {
        var full = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
    }

    public void Asset(string rel, string content, int guid)
    {
        Write(rel, content);
        Write(rel + ".meta", Meta(Guid32(guid)));
    }

    public CheckResult Check()
    {
        return ProjectChecker.Run(Root, Rules.Load(RulesPath));
    }

    public void Dispose()
    {
        Directory.Delete(Root, true);
    }
}
