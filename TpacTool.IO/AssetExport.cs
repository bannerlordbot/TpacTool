using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using TpacTool.Lib;

namespace TpacTool.IO
{
	public static class AssetExport
	{
		public static IEnumerable<string> PhysicsNames(IEnumerable<string> definitions)
		{
			return definitions.Select(XElement.Parse).SelectMany(element => element.DescendantsAndSelf().Attributes())
				.Select(attribute => attribute.Value.Trim())
				.Where(value => value.StartsWith("bo_", StringComparison.OrdinalIgnoreCase))
				.Distinct(StringComparer.OrdinalIgnoreCase);
		}

		public static List<AssetItem> CollectDependencies(IEnumerable<AssetItem> roots,
			IEnumerable<AssetItem> loadedAssets, IDictionary<string, List<string>> physicsReferences, IList<string> warnings,
			bool includeMaterialDependencies = true)
		{
			var selected = roots.Where(asset => asset != null).ToList();
			var available = loadedAssets.Concat(selected).ToList();
			var models = available.OfType<Metamesh>().ToLookup(model => model.Guid);
			var geometries = available.OfType<Geometry>().ToLookup(geometry => geometry.Guid);
			var shapes = available.OfType<PhysicsShape>().ToLookup(asset => asset.Name, StringComparer.OrdinalIgnoreCase);
			var result = new List<AssetItem>();
			var seen = new HashSet<AssetItem>();
			var guids = new HashSet<Guid>();
			var pending = new Queue<AssetItem>(selected);
			while (pending.Count > 0)
			{
				var asset = pending.Dequeue();
				if (!seen.Add(asset) || (asset.Guid != Guid.Empty && !guids.Add(asset.Guid))) continue;
				result.Add(asset);
				if (asset is PhysicsShape body && body.SourceGeometry != Guid.Empty)
				{
					var geometry = geometries[body.SourceGeometry].FirstOrDefault();
					if (geometry != null) pending.Enqueue(geometry);
					// Supply an editor record after collection without changing the physics metadata.
				}
				if (asset is Metamesh model)
				{
					// Cloth is essential model data, including for exports without materials.
					if (model.ClothMetamesh != Guid.Empty)
					{
						var cloth = models[model.ClothMetamesh].FirstOrDefault();
						if (cloth != null) pending.Enqueue(cloth);
						else warnings.Add(model.Name + ": cloth simulation mesh not loaded: " + model.ClothMetamesh);
					}
					else if (model.HasClothFlags || model.HasClothMapping)
						warnings.Add(model.Name + ": cloth data is present without a cloth mesh reference; verify the simulation setup.");
					if (includeMaterialDependencies)
						foreach (var mesh in model.Meshes)
						{
							Queue(mesh.Material, pending, warnings, asset.Name);
							Queue(mesh.SecondMaterial, pending, warnings, asset.Name);
						}
				}
				if (includeMaterialDependencies && asset is Material material)
					foreach (var texture in material.Textures.Values)
						Queue(texture, pending, warnings, asset.Name);
				if (includeMaterialDependencies && physicsReferences != null && physicsReferences.TryGetValue(asset.Name, out var names))
					foreach (var name in names)
					{
						if (!shapes.Contains(name)) warnings.Add("Physics shape not loaded: " + name);
						foreach (var shape in shapes[name]) pending.Enqueue(shape);
						var companion = name.StartsWith("bo_cap_", StringComparison.OrdinalIgnoreCase)
							? "bo_" + name.Substring(7) : "bo_cap_" + name.Substring(3);
						foreach (var shape in shapes[companion]) pending.Enqueue(shape);
					}
			}
			return IncludePhysicsSources(result, warnings);
		}

        private static List<AssetItem> IncludePhysicsSources(IEnumerable<AssetItem> assets, IList<string> warnings)
        {
            var result = assets.ToList();
            var sources = new HashSet<Guid>(result.OfType<Geometry>().Select(source => source.Guid));
            foreach (var group in result.OfType<PhysicsShape>().Where(shape => shape.SourceGeometry != Guid.Empty)
                .GroupBy(shape => shape.SourceGeometry).ToList())
            {
                if (!sources.Add(group.Key)) continue;
                // Cooked bodies keep this reference even when the editor source record was stripped.
                // The Body Inspector dereferences this record even for cooked shapes.
                // Never clear the physics source GUID: an empty reference still leaves no record.
                // An empty path is intentional; no FBX or artist import settings were recovered.
                var source = new Geometry { Guid = group.Key, Name = "recovered_source_" + group.Key.ToString("N") };
                foreach (var shape in group.GroupBy(shape => shape.Guid).Select(shapes => shapes.First()))
                    source.AssetsUsingThis.Add(Tuple.Create(shape.Type, shape.Guid));
                result.Add(source);
                warnings.Add("Rebuilt physics editor source record: " + source.Name + ". Original source file is unavailable.");
            }
            return result;
        }

        public const string TextureImportDirectory = "TEXTURES - IMPORT FIRST";

        public const string TextureImportInstructions =
            "Import textures first to avoid Modding Kit startup crashes.\n\n" +
            "1. Copy TextureSources to the source folder under your module's AssetSources.\n" +
            "2. Import the TPACs from TEXTURES - IMPORT FIRST into Assets. Open the Modding Kit and let textures compile.\n" +
            "3. Close the Modding Kit, import the remaining TPACs, then reopen it.\n" +
            "For a combined export, use TEXTURES - IMPORT FIRST/textures.tpac for step 2, then replace it with the combined TPAC in step 3.\n" +
            "Keep sources at their recorded paths, or set Source folder before exporting.\n";

		private static void Queue<T>(AssetDependence<T> dependency, Queue<AssetItem> pending,
			IList<string> warnings, string owner) where T : AssetItem
		{
			if (dependency == null || dependency.IsEmpty()) return;
			if (dependency.TryGetItem(out var item)) pending.Enqueue(item);
			else warnings.Add(owner + ": dependency not loaded: " + dependency.Guid);
		}

		// The typed folder is an intended destination, and need not exist on this computer.
		public static bool Export(IReadOnlyList<AssetItem> assets, string directory, string sourceFolder,
			IList<string> warnings, string singlePackagePath = null, bool includeTextureSources = false)
		{
			assets = IncludePhysicsSources(assets, warnings);
			sourceFolder = sourceFolder?.Trim();
			if (!string.IsNullOrEmpty(sourceFolder))
			{
				var rooted = sourceFolder.StartsWith(@"\\") ||
					(sourceFolder.Length > 2 && char.IsLetter(sourceFolder[0]) && sourceFolder[1] == ':' &&
					(sourceFolder[2] == '\\' || sourceFolder[2] == '/'));
				var gameRelative = sourceFolder.StartsWith("$BASE/", StringComparison.OrdinalIgnoreCase) ||
					sourceFolder.StartsWith(@"$BASE\", StringComparison.OrdinalIgnoreCase);
				if ((!rooted && !gameRelative) || sourceFolder.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
					sourceFolder.IndexOfAny(new[] { '*', '?' }) >= 0)
					throw new ArgumentException("Enter a full source folder path or a $BASE/ path, or leave it blank.");
			}
			if (includeTextureSources && assets.OfType<Texture>().Any() && (string.IsNullOrEmpty(sourceFolder) ||
				sourceFolder.Replace('\\', '/').Split('/').Contains("..") ||
				!sourceFolder.Replace('\\', '/').Split('/').Contains("AssetSources", StringComparer.OrdinalIgnoreCase)))
				throw new ArgumentException("Including texture sources requires a source folder inside AssetSources.");
			Directory.CreateDirectory(directory);
			var packageNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var sourceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var combined = new AssetPackage(Guid.NewGuid());
			var textures = new AssetPackage(Guid.NewGuid());
			var sourcesExported = false;
			foreach (var asset in assets)
			{
				AssetItem copy = asset;
				if (asset is Metamesh model)
					copy = model.CreateExportCopy();
				else if (asset is Texture texture)
				{
					var rebuild = includeTextureSources && TextureEditorData.Supports(texture);
					var sourceName = includeTextureSources ? ExportTextureSource(texture, directory, sourceNames, warnings, rebuild) : null;
					sourcesExported |= sourceName != null;
					// Cooked packages can contain pixels without the editor data needed to
					// recompile them. Pointing those at a real image triggers an unsafe editor rebuild.
					var canRecompile = texture.TypelessDataSegments.Any(s => s.TypeGuid == TextureImportSettingsData.TYPE_GUID) &&
						texture.TypelessDataSegments.Any(s => s.TypeGuid == TextureSourceInfoData.TYPE_GUID);
					if (!string.IsNullOrEmpty(sourceFolder) && sourceName != null && !canRecompile && !rebuild)
						warnings.Add(texture.Name + ": source path kept because editor import settings or source info are missing. " +
							"The exported image is available separately; remapping this cooked texture can crash the Modding Kit during recompilation.");
					copy = texture.CreateExportCopy(!string.IsNullOrEmpty(sourceFolder) && sourceName != null && (canRecompile || rebuild)
						? SourcePath(sourceFolder, Path.Combine("TextureSources", sourceName)) : texture.Source);
					if (rebuild && sourceName != null)
					{
						TextureEditorData.AddMissing(copy, texture, Path.Combine(directory, "TextureSources", sourceName));
						warnings.Add(texture.Name + ": rebuilt texture editor data from DDS with default import options. Original artist settings are unavailable.");
					}
				}
				else if (asset is Geometry geometry && !string.IsNullOrEmpty(sourceFolder) &&
					!string.IsNullOrWhiteSpace(geometry.ResourceFile))
				{
					// Work on a copy so subsequent exports keep the original source location.
					var geometryCopy = new Geometry();
					var metadata = geometry.WriteMetadata();
					using (var reader = new BinaryReader(new MemoryStream(metadata)))
						geometryCopy.ReadMetadata(reader, metadata.Length);
					geometryCopy.ResourceFile = SourcePath(sourceFolder, Path.GetFileName(geometry.ResourceFile));
					copy = new ExportAssetCopy(asset, geometryCopy.WriteMetadata());
				}
				if (asset is Texture) textures.Items.Add(copy);
				if (singlePackagePath != null) combined.Items.Add(copy);
				else
				{
					var name = UniqueName(SafeName(asset.Name) + AssetPackage.GetTypeSuffix(asset.Type), packageNames);
					var package = new AssetPackage(Guid.NewGuid());
					package.Items.Add(copy);
					var packageDirectory = includeTextureSources && asset is Texture
						? Path.Combine(directory, TextureImportDirectory) : directory;
					package.Save(Path.Combine(packageDirectory, name + ".tpac"));
				}
			}
			if (singlePackagePath != null) combined.Save(singlePackagePath);
            if (sourcesExported)
            {
                if (singlePackagePath != null)
                {
                    var textureDirectory = Path.Combine(directory, TextureImportDirectory);
                    Directory.CreateDirectory(textureDirectory);
                    textures.Save(Path.Combine(textureDirectory, "textures.tpac"));
                }
            }
            return sourcesExported;
		}

		private static string ExportTextureSource(Texture texture, string directory, ISet<string> names, IList<string> warnings, bool forceDds = false)
		{
			if (!texture.HasPixelData)
			{
				warnings.Add(texture.Name + ": no embedded pixels; source image was not exported and its path was kept.");
				return null;
			}
			var extension = Path.GetExtension(texture.Source ?? string.Empty).ToLowerInvariant();
			if (forceDds) extension = ".dds";
			if (extension != ".png" && extension != ".dds") extension = ".dds";
			if (extension == ".png" && (!texture.Format.IsSupported() || texture.ArrayCount > 1))
			{
				warnings.Add(texture.Name + ": exported as DDS to preserve unsupported pixels or array/cubemap data.");
				extension = ".dds";
			}
			var baseName = SafeName(Path.GetFileNameWithoutExtension(texture.Source ?? string.Empty));
			if (string.IsNullOrEmpty(baseName)) baseName = SafeName(texture.Name);
			var fileName = UniqueName(baseName + extension, names);
			var folder = Path.Combine(directory, "TextureSources");
			Directory.CreateDirectory(folder);
			var path = Path.Combine(folder, fileName);
			var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
			try
			{
				// DdsExporter keeps all slices and mip levels in a single source file.
				AbstractTextureExporter exporter = extension == ".png" ? (AbstractTextureExporter)new PngExporter() : new DdsExporter();
				exporter.Texture = texture;
				exporter.Export(temporaryPath);
				if (File.Exists(path)) File.Replace(temporaryPath, path, null);
				else File.Move(temporaryPath, path);
				return fileName;
			}
			catch (Exception ex)
			{
				warnings.Add(texture.Name + ": source export failed; source path was kept. " + ex.Message);
				return null;
			}
			finally
			{
				if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
			}
		}

		private static string SourcePath(string folder, string relativePath)
		{
			var path = Path.Combine(folder, relativePath);
			return folder.StartsWith("$BASE/", StringComparison.OrdinalIgnoreCase) ? path.Replace('\\', '/') : path;
		}

		private static string SafeName(string name)
		{
			return new string((name ?? string.Empty).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).TrimEnd('.', ' ');
		}

		private static string UniqueName(string name, ISet<string> used)
		{
			var candidate = name;
			var index = 2;
			while (!used.Add(candidate))
				candidate = Path.GetFileNameWithoutExtension(name) + "_" + index++ + Path.GetExtension(name);
			return candidate;
		}
	}
}
