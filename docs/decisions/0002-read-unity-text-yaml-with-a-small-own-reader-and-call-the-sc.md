# Read Unity text YAML with a small own reader and call the scene validator as an external process

Status: accepted (generated, pending human review)

## Context

The checker must run without the Unity editor and must never pass a rule whose data it could not read. Scene structure rules belong to a separate console tool (unity-scene-validator) that this repository may not reference as a package or project. Only text files can be written here, and no dependency is allowed.

## Decision

The core contains a small regex-based reader of Unity Force Text YAML (objects, fields, flow maps) and the rules read it directly. The scene validator is started through an IProcessRunner interface with an argument list taken from the rules file; its C5 report is validated and its findings are appended unchanged. Every unreadable field becomes an unreadable-field error, every missing limit a no-limit error, and a failed validator makes the verdict not_measured. The entry point is Cli.Run in the library because the separate console project cannot be created in this change.

## Consequences

The reader handles only the documented subset of the format and has been run on one generated Unity 6000.3.27f1 URP project (2027-01-01), not on a production game. Rules stay testable with fake runners and generated fixtures. The console project was added by [0003](0003-index-package-guids.md).
