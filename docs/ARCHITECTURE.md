# Architecture

`Trysac.UnitySceneLightRules` is an engine-free checker of Unity project text files. It needs no editor, no UnityEngine and no network, and it never modifies a project.

## Flow

1. `Rules` loads the per-game rules file (JSON, at most 1 MiB) and hashes it (`config_sha256`).
2. `CheckContext` builds a GUID index from every `.meta` file under `Assets` and `Packages`, and reads files with a size limit. A file that is not Unity text YAML is refused with "use Force Text" (exit 3).
3. `ProjectChecker` applies the rules in order: quality levels and the URP assets they reference, colour space, scenes (lights, colliders, GUID references), materials and textures. `UnityYaml` is a small reader of the text serialization (objects, fields, flow maps).
4. With `--scene-validator <exe>`, `SceneValidatorClient` runs the separate `unity-scene-validator` command through `IProcessRunner` with the argument list from the rules key `scene_validator_args` (placeholders `{project}` and `{report}`), validates its C5 report with `ReportValidator` and appends its findings unchanged. A failed run, a timeout, exit 2 or 3, or an invalid report makes the verdict `not_measured`.
5. `Report` computes the verdict and writes a `tool-report.v1` report, which `ReportValidator` checks before it is written.

## Exit codes

0 pass or advisory, 1 findings with severity error, 2 usage or configuration, 3 not measured. A missing measure is `null` in a finding, never 0. A missing limit is a `no-limit` finding with severity error. An empty project is exit 3.

## Entry point

`Cli.Run` is the command logic. The `cli/` project only passes the arguments, the console and a real process runner to it.

## Limits

Files are limited to 32 MiB, the rules file to 1 MiB, the project to 50 000 files of one kind and 200 000 GUIDs, a YAML file to 200 000 objects, and JSON nesting to 16 levels. Regular expressions have a two second timeout.

## Known limits of the reader

The reader was written from the documented Unity text format and from hand written fixtures. On 2027-01-01 it was run on a generated Unity 6000.3.27f1 URP project, once broken and once corrected, with the expected verdict both times. Per-platform texture overrides, prefab variants, parent transforms and packages kept in an archive that Unity has not unpacked are not read. The C5 schema copy is in `docs/schemas/c5-tool-report.v1.schema.json`.
