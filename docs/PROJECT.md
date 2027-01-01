# Project record

## Objective

Give a Unity project a fast check of its URP quality levels, shadows, colour space, materials, textures, GUID references and colliders, reading project text files without opening the editor. The problem: all quality levels of a game used the mobile profile, with limited shadows and no HDR, and this was found late.

## Scope

- In scope: the public API documented in [README.md](../README.md): `Cli.Run`, the rules file, the C5 report and the external scene-validator runner.
- Out of scope: repairing projects, judging whether lighting looks good, Unreal, and any dependency or I/O not accepted by an ADR.

## Timeline

| Date | Event                                                 |
| ---- | ----------------------------------------------------- |
| 2027 | Repository created from the factory utility template. |

## Effort metrics

Measured values only; a value that has not been measured stays "pending measurement".

| Metric                  | Value               |
| ----------------------- | ------------------- |
| Tokens (input / output) | 1800663 / 136130    |
| Hours (human)           | pending measurement |
| Cost (USD)              | 1.0766              |
