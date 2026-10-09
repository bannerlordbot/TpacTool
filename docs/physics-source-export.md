# Physics export and crash diagnosis

## Required editor dependency

The Body Inspector looks up the source-geometry record referenced by a physics shape, even when the shape contains usable cooked collision data. A missing record can therefore crash the inspector while it displays the source file.

The validated repair preserves the physics metadata, source GUID, and collision segments. Export collection includes the original geometry record when available. Otherwise, export creates one minimal geometry record per nonempty source GUID, using that same GUID and linking every exported shape that shares it through `AssetsUsingThis` (type GUID, asset GUID).

The reconstructed record intentionally has an empty resource path and no invented FBX settings. It supplies the editor lookup; it does not recover an artist source file or make the collision mesh reimportable. A warning reports the reconstruction. Both separate and combined exports follow this process. Repeating collection on a repaired selection must not duplicate the record.

Do not clear the physics source GUID as a substitute for this record. That was an unsuccessful deviation from the previously validated repair and has been removed. Unknown physics metadata versions must remain untouched rather than guessing a source-reference offset.

## Separate startup failures from inspector failures

A crash before the launcher or editor appears does not by itself establish that a physics TPAC or reconstructed geometry record is defective. Capture the actual exception and inspect the latest engine log before changing collision data.

One investigated startup failure reported `Shader cache version of the external module (...) is invalid.` The debugger traced the access violation to cleanup after rejection of that module's shader cache. Moving the affected module's `Shaders/D3D11/compressed_shader_cache.sack` and `shader_mapping.bin` to a backup outside the module allowed startup to progress beyond the failure. This is a module-cache repair, not a physics serialization fix; the exporter must not delete or rewrite installed shader caches.

For this specific shader-cache error, close the editor, preserve the affected cache files outside the module, then let the editor rebuild its cache. Keep the backup until validation is complete. Do not apply this procedure to unrelated crashes solely because they happen at startup.

## Verification

- Compare physics metadata and all stored collision segments with the original package. A reconstructed source dependency must not change either.
- Check that the exported geometry GUID matches each referring shape, and that shared sources contain the correct distinct reverse links.
- Test separate packages and combined exports, including exports without material dependencies, existing source records, and repeated collection.
- Validate editor startup separately from opening every affected shape in the Body Inspector. Passing package round-trip tests alone does not prove either editor behavior.

The earlier shield repair was confirmed by selecting both shapes successfully. The subsequent cave-troll investigation reproduced an independent shader-cache startup crash and restored the same source-record export procedure. Startup reached the intro screen with all five original physics records and their shared reconstructed geometry installed, after the invalid shader cache was moved aside. All five installed physics assets matched their originals byte-for-byte (excluding regenerated package IDs). Release built successfully and 132 regression checks passed. Body Inspector selection validation remains separate from startup validation.
