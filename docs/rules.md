# Rules

Every finding of this tool carries one of these codes in its `rule` field. The `message` of a finding always states the reason (it contains the word "because"). Findings written by the external scene validator (`--scene-validator`) are copied unchanged; their codes are documented by that tool.

All limits, levels and options come from the per-game rules file. When a limit is missing the tool reports `no-limit` (severity `error`) instead of guessing.

## `quality-level-profile`

Reason: a quality level uses another render pipeline asset than the rules file expects for the level and platform; when all levels share one mobile profile the higher levels lose HDR and shadow quality without anyone noticing.
Link: https://docs.unity3d.com/Manual/class-QualitySettings.html

## `hdr-off`

Reason: a pipeline asset used by a quality level has HDR off while `hdr_required` is true.
Link: https://docs.unity3d.com/Manual/class-QualitySettings.html

## `shadow-distance`

Reason: the shadow distance of a pipeline asset is below `shadow_distance_min` or above `shadow_distance_max`. The finding holds the value read and the violated limit.
Link: https://docs.unity3d.com/Manual/class-QualitySettings.html

## `shadow-cascades`

Reason: the shadow cascade count of a pipeline asset is below `shadow_cascades_min` or above `shadow_cascades_max`. The finding holds the value read and the violated limit.
Link: https://docs.unity3d.com/Manual/class-QualitySettings.html

## `light-shadows`

Reason: a light in a scene casts shadows while `allow_light_shadows` is false. The subject is `<scene>:<GameObject name>`.
Link: https://docs.unity3d.com/Manual/class-Light.html

## `colour-space-linear`

Reason: the project colour space (`m_ActiveColorSpace`) differs from `colour_space` in the rules file (normally `Linear`).
Link: https://docs.unity3d.com/Manual/LinearRendering-LinearOrGammaWorkflow.html

## `material-shader-missing`

Reason: a material has no shader or points to a shader GUID that no asset in `Assets`, `Packages`, `Library/PackageCache` or a package linked with `file:` has (and that is not listed in `known_external_guids`).
Link: https://docs.unity3d.com/Manual/Materials.html

## `material-pipeline-mismatch`

Reason: the shader of a material is a built-in shader or its name does not start with any entry of `allowed_shader_prefixes`, so it belongs to another render pipeline.
Link: https://docs.unity3d.com/Manual/Materials.html

## `texture-uncompressed`

Reason: the texture importer in the `.meta` file has `textureCompression: 0`. Only the top-level importer setting is read, not per-platform overrides.
Link: https://docs.unity3d.com/Manual/class-TextureImporter.html

## `broken-reference`

Reason: a scene references a GUID that no `.meta` file in `Assets`, `Packages`, `Library/PackageCache` or a package linked with `file:` in `Packages/manifest.json` has. GUIDs of built-in resources are accepted. Registry packages are read from `Library/PackageCache`, which Unity fills when it opens the project; on a clean checkout without that folder the finding says so, and the GUIDs can be listed in `known_external_guids` instead.
Link: https://docs.unity3d.com/Manual/AssetDatabase.html

## `missing-collider`

Reason: an object with a MeshFilter has no collider and its size is above `collider_min_size_m`. The size is the largest absolute local scale of the Transform times the size of the built-in cube or sphere (1 m); parent scales are ignored. For any other mesh the size cannot be read from text and `unreadable-field` is reported instead.
Link: https://docs.unity3d.com/Manual/collision-section.html

## `unreadable-field`

Reason: a field or file a rule needs is absent or has an unknown value (for example another URP version renamed it). A rule that could not read its data never passes, so the verdict is never `pass`.
Link: https://docs.unity3d.com/Manual/FormatDescription.html

## `no-limit`

Reason: the rules file has no limit, level or option for a rule that has data to check. Severity is `error`, so the verdict is `fail`.
Link: https://docs.unity3d.com/Manual/FormatDescription.html
