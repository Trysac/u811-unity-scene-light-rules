# unity-scene-light-rules

> **Level: L2.** Tested on 2027-01-01 with Unity 6000.3.27f1 with URP, on Windows. It was run on a generated project: the broken version gave the 13 expected errors and the corrected version passed. It has not been run on a production game, and the unit test fixtures are synthetic and hand written (no game content). CI does not run the engine. Cases, results and limits: [evidence/2027-01-01](evidence/2027-01-01/README.md).

A Unity rules checker for URP quality levels, shadows, colour space, materials, textures, GUID references and colliders. It reads the project text files (Force Text serialization) without opening the editor, and explains every rule in [docs/rules.md](docs/rules.md).

It answers a problem seen late in a real game: all quality levels used the mobile profile, with limited shadows and no HDR.

## Install

The package is not published yet. Install from the repository:

```
git clone https://github.com/Trysac/u811-unity-scene-light-rules
dotnet build u811-unity-scene-light-rules/Library.sln
```

## Usage

```
dotnet run --project cli -- MyProject --rules rules.json --json report.json
```

`dotnet publish cli -c Release` writes the `unity-scene-light-rules` executable. The same logic is available to a .NET host as `Trysac.UnitySceneLightRules.Cli.Run`.

Open the project in Unity once before the check, so that `Library/PackageCache` holds the registry packages its materials and scenes use.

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
