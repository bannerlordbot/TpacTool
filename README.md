# TpacTool

### An unofficial asset explorer for *Mount&Blade II: Bannerlord*

[中文](README.zh-CN.md)

---


<a href="https://github.com/Wuan23/TpacTool/releases/latest">
	<img src="https://img.shields.io/github/v/release/Wuan23/TpacTool.svg?style=flat" />
</a>

<a href="https://github.com/Wuan23/TpacTool/blob/master/LICENSE">
	<img src="https://img.shields.io/github/license/hunharibo/TpacTool.svg?style=flat" />
</a>

-------------------

Fork from [szszss/TpacTool](https://github.com/szszss/TpacTool), maintained by [hunharibo](https://github.com/hunharibo/TpacTool)

-------------------

#### New Features

This fork includes the following enhancements:

##### Single Asset Export
Export any single asset (model, material, texture, skeleton, animation, etc.) as a separate .tpac file directly from the asset detail page.

##### Saved Export Lists
Selected Items caches the current export list and restores matching assets after packages are loaded. Named lists and the cache share one library in the application data folder, with a backup of the previous write.

Expand **Saved lists** to save a selection, paste multiple entries, or import a text, TSV, or simple two-column CSV file. Use `asset_name TYPE`, separating entries with new lines or commas. Matching uses both name and type across all loaded packages. Missing entries are reported and skipped. Supported types include MET, MTL, TEX, PHY, SKL, ANM, GEO, MSH, MRH, PRT, SHD, and PVF; exact type GUIDs also work. Blank lines, comments starting with `#`, and duplicate entries are ignored.

##### Dependencies and Source Images
- **Export with Dependencies** includes model materials and textures. Cloth mesh references are followed in every TPAC export mode; missing references are reported.
- Model metadata, cloth mappings, and physics data are preserved. Clothing Material values alone do not enable simulation; the model page shows the recorded cloth setup.
- Physics exports preserve collision data and source GUIDs, and include the source-geometry editor record. If it is missing, a minimal record is created with links to the exported shapes and no invented FBX path. See [physics export and crash diagnosis](docs/physics-source-export.md).
- Run **Get XML definitions** to find physics references for selected models. Loaded shapes matching those references and their available companion shapes are included in dependency exports.
- **Source folder** optionally remaps texture sources to the destination module's `AssetSources` folder. It starts at `$BASE/Modules/` and remembers the last entered path across restarts. Leave it blank to retain recorded paths. The emitted `TextureSources` folder must be copied to that destination.
- **Include texture sources** exports source images and automatically prepares missing editor data for supported cooked 2D DXT1/DXT3/DXT5/BC4/BC5 textures. It exports DDS sources and supplies missing import records using default settings while retaining existing settings and embedded pixels. It cannot recover original artist settings. Unsupported textures without editor records keep their source paths and report a warning. This option requires a source folder under `AssetSources`. When unchecked, no source images are written and texture paths and editor data remain unchanged.
- Images retain the recorded PNG or DDS extension when supported; other cases use DDS. **Export Image (PNG / DDS)** also allows a manual format choice.

**Import textures first:** place source images under `AssetSources` and import only the texture TPACs into `Assets`. Open the Modding Kit and wait for compilation, then close it. Import the remaining TPACs and reopen the editor. This avoids a material initialization crash during texture compilation. Export completion shows these steps whenever source images are exported. Source exports place texture TPACs in `TEXTURES - IMPORT FIRST`. Combined exports provide `TEXTURES - IMPORT FIRST/textures.tpac` for the first stage; replace it with the combined TPAC for the second stage.

Export notes and missing dependencies are listed in `ExportWarnings.txt`.

##### Skeleton Visualization
View skeleton bones, joints, and colliders directly in the OpenGL preview. Toggle visibility of skeleton structure, joints, and collision bodies.

<img src="assets/skeleton_preview.png" alt="skeleton_preview" width="800" />

##### AnimationClip Viewer
Browse and view AnimationClip assets with detailed information.

<img src="assets/animationclip_viewer.png" alt="animationclip_viewer" width="800" />

#### License

This project is licensed under the MIT License. See [LICENSE](LICENSE) for details.
