# Stack

## Used

| Tool | Why |
|---|---|
| .NET 10 + C# | `net10.0`, nullable reference types; the SDK version is pinned in `global.json`. |
| dotnet CLI + MSBuild | The standard build; one solution `Library.sln`. |
| System.Text.Json | Reads the rules file and writes the C5 report. |
| xUnit + FsCheck | Example-based and property-based tests. |
| coverlet | Line coverage of the library. |
| NuGet lock files | `packages.lock.json` per project. |
| gitleaks | Secret scanning. |

## Discarded

| Tool | Why not |
|---|---|
| Unity Project Auditor | Not authorised; the checker runs without it and no core assembly references it. |
| Central package management | One library and one test project. |
