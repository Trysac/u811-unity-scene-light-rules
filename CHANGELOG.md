# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Add the results of the engine run of 2027-01-01 in `evidence/`, and state the tested level and engine in the README.
- Added the Unity scene and lighting rules checker: URP quality levels, shadows, colour space, materials, textures, GUID references and colliders, with a C5 tool-report.v1 report, exit codes 0/1/2/3 and an optional external scene validator.
- Added the `unity-scene-light-rules` command, and an index of the GUIDs of packages in `Library/PackageCache` and of `file:` packages.
- Initial project structure from the factory utility template.

### Fixed

- Write the command line output as UTF-8 on Windows when it is redirected to a file.
