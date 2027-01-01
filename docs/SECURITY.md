# Security notes

## Threat model

`Trysac.UnitySceneLightRules` reads project files and, when asked, starts one external process. It makes no network calls.

Defended:

- **Oversized input**: files are limited to 32 MiB, the rules file to 1 MiB, the project to 50 000 files of one kind and 200 000 GUIDs, a YAML file to 200 000 objects, JSON nesting to 16 levels. Regular expressions have a two second timeout.
- **Command injection**: the scene validator is started with an argument list, never through a shell.
- **Non-text scenes**: binary scenes are refused with exit 3 instead of being guessed.
- **False pass**: a missing measure is `null`, a missing limit is a `no-limit` error, and an unreadable field or a failed or invalid external report yields `not_measured`.
- **Project modification**: the tool writes nothing into the project and deletes nothing.

Not defended:

- The external `unity-scene-validator` executable is trusted: the tool runs the path given on the command line and does not verify its signature.
- The report path given with `--json` is written as given; the tool does not restrict where it writes.
- Hostile but size-valid YAML is parsed by a small hand written reader that has not been fuzzed.
- Paths in outputs are relative to the checked root only when the files lie under it.

## Supply chain

The library depends only on the base class library. Packages are pinned with committed lock files, and the factory gates run vulnerability and secret scanning.

## Reporting

To report a vulnerability, see [SECURITY.md](../SECURITY.md).
