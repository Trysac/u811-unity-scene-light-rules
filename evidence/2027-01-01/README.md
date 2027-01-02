# Engine evidence, 2027-01-01

- Level: **L2**
- Engine: Unity 6000.3.27f1 with URP
- System: Windows 11
- Tool commit: `80609f7c`, or the last commit before it for the cases run earlier that day

The level holds only for this engine and version.

| Case | Expected | Observed |
|---|---|---|
| Project with every quality level on the mobile profile and other seeded defects | fail | the 13 expected errors, exit 1 |
| Corrected project | pass | no finding, exit 0 |
| Merge with a report of `u612-unity-scene-validator` | one report with both | merged correctly |

## Reports

Reports written by the tool in these runs:

- [broken.report.json](broken.report.json)

## Limits

- The project is generated. No production game was checked.
- There is no editor window: the tool reads project files from the command line.
