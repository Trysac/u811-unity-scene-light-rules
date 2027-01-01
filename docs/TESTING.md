# Testing

## Running

```sh
dotnet test Library.sln
```

## Files

Tests live in `tests/`, namespace `Trysac.UnitySceneLightRules.Tests`:

- `CliTests.cs`: the command logic `Cli.Run`, its exit codes and its arguments.
- `ReportTests.cs`: the `tool-report.v1` report and its validation before writing.
- `RulesAndYamlTests.cs`: the rules file loading and the Unity text YAML reader.
- `TextPropertiesTests.cs` and `TextTests.cs`: the text helpers used by the checker.
- `FixtureProject.cs`: builds the synthetic fixture projects used by the tests.

The fixtures are hand written and synthetic; they contain no game content.

## Policy

- Tests exercise the public API and assert returned values, thrown exceptions and their messages.
- Property tests (FsCheck) state invariants.
- Tests are deterministic: no network and no wall clock.
- The external scene validator is replaced by a fake process runner behind `IProcessRunner`.
