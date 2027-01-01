# Index the GUIDs of cached and linked packages, and ship a console project

Status: accepted

## Context

The first version read `.meta` files only from `Assets` and `Packages`. A normal URP project keeps its shaders in `Library/PackageCache`, so every material with the URP Lit shader was reported as `material-shader-missing` unless its GUID was listed by hand. The repository also had no executable, although the order asks for a command-line tool.

## Decision

- The GUID index reads, in this order, `Library/PackageCache`, the folders linked with `file:` in `Packages/manifest.json`, `Packages` and `Assets`. A later folder wins, as an embedded package replaces a cached one in Unity.
- A file of a linked package is reported as `Packages/<name>/...`. Its absolute path is never written.
- When a package comes from a registry or an archive and `Library/PackageCache` does not exist, the finding says that the GUID may belong to a package that is not on disk. It is still an error: an unknown reference never passes.
- `cli/` holds the `unity-scene-light-rules` executable and no logic.
- `docs/schemas/c5-tool-report.v1.schema.json` is a byte copy of the shared contract, SHA-256 `f02112787ac614e62a795cd60e159a6399c6a4866e74eb1d4458455fc00cd3a2`.

## Consequences

The tool reads files outside the project root when the manifest links them. It opens them only for reading and never follows a link inside the project.
