# unity-scene-light-rules

> **Status: L1. This tool has not yet been run on a project saved by Unity.** Its fixtures are synthetic and hand written (no game content).

A Unity rules checker for URP quality levels, shadows, colour space, materials, textures, GUID references and colliders. It reads the project text files (Force Text serialization) without opening the editor, and explains every rule in [docs/rules.md](docs/rules.md).

It answers a problem seen late in a real game: all quality levels used the mobile profile, with limited shadows and no HDR.

## Install

The package is not published yet. Install from the repository:

```
git clone https://github.com/Trysac/u811-unity-scene-light-rules
dotnet build u811-unity-scene-light-rules/Library.sln
```

## Usage

The command logic is `Cli.Run` in the library; there is no separate console project in this version, so call it from your own host:

```csharp
var code = Trysac.UnitySceneLightRules.Cli.Run(
    new[] { "MyProject", "--rules", "rules.json", "--json", "report.json" },
    Console.Out, Console.Error, new Trysac.UnitySceneLightRules.SystemProcessRunner(), DateTimeOffset.UtcNow);
Console.WriteLine(code);
```

Arguments: `<project root> --rules <file> [--scene-validator <exe>] [--json <file>]`. No option takes another option as its value.

Exit codes: 0 pass or advisory, 1 findings with severity error, 2 usage or configuration, 3 not measured (empty input, binary scene, a failed scene validator).

The rules file holds every limit (`platform`, `quality_levels`, `hdr_required`, `shadow_distance_min/max`, `shadow_cascades_min/max`, `allow_light_shadows`, `colour_space`, `collider_min_size_m`, `allowed_shader_prefixes`, `known_external_guids`, `scene_validator_args`). A missing limit is reported as `no-limit` and fails. The tool never modifies or deletes anything in the project.

## Report

The report follows contract C5 `tool-report.v1` ([schema copy](docs/schemas/c5-tool-report.v1.schema.json)); the tool validates its own output before writing it. Paths are relative to the project root.

## Scene structure

With `--scene-validator <exe>` the tool runs the separate `unity-scene-validator` command as an external process and adds its findings unchanged. Without the option those rules are not run and the summary says so.

## Security

See [docs/SECURITY.md](docs/SECURITY.md).

## Documentation

- [Rules](docs/rules.md)
- [Architecture](docs/ARCHITECTURE.md)
