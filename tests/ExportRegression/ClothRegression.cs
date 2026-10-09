using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TpacTool.IO;
using TpacTool.Lib;

static class ClothRegression
{
    static byte[] Bytes(Action<BinaryWriter> write)
    {
        using (var memory = new MemoryStream())
        using (var writer = new BinaryWriter(memory))
        {
            write(writer);
            writer.Flush();
            return memory.ToArray();
        }
    }

    public static void Run(Action<bool, string> check, string directory)
    {
        var cloth = new Metamesh { Name = "cape_simulation", Guid = Guid.NewGuid() };
        var visible = new Metamesh { Name = "cape", Guid = Guid.NewGuid(), ClothMetamesh = cloth.Guid,
            ClothUint = 1, ClothString = "cloth_binding", UnknownString = "cape_body" };
        var mesh = new Mesh { Guid = Guid.NewGuid(), Name = "cape_lod0" };
        mesh.Flags.Add("uses_cloth_simulation");
        mesh.Flags.Add("force_enable_cloth");
        mesh.ClothingMaterial.BendingStiffness = 0.27f;
        mesh.ClothingMaterial.Gravity = 3.5f;
        mesh.ClothingMaterial.Wind = 0.6f;
        mesh.ClothingMaterial.MaxLinearVelocity = 12f;
        visible.Meshes.Add(mesh);
        var mappingBytes = Enumerable.Range(0, 128).Select(i => (byte)i).ToArray();
        var mapping = new ClothMappingData();
        using (var reader = new BinaryReader(new MemoryStream(mappingBytes)))
            mapping.ReadData(reader, new Dictionary<object, object>(), mappingBytes.Length);
        visible.ConsumeDataSegments(new AbstractExternalLoader[] {
            new ExternalLoader<ClothMappingData>(mapping) { OwnerGuid = mesh.Guid }
        });
        var miscBytes = Bytes(w => { w.Write(1); w.WriteSizedString("cape_lod0"); w.WriteSizedString("cape_material"); });
        var misc = new EditmodeMiscData();
        using (var reader = new BinaryReader(new MemoryStream(miscBytes)))
            misc.ReadData(reader, new Dictionary<object, object>(), miscBytes.Length);
        visible.ConsumeDataSegments(new AbstractExternalLoader[] { new ExternalLoader<EditmodeMiscData>(misc) });

        var texture = new Texture { Name = "cloth_texture", Guid = Guid.NewGuid(), Source = "$BASE/original/cloth.png",
            Width = 1, Height = 1, ArrayCount = 1, MipmapCount = 1, Format = TextureFormat.R8G8B8A8_UNORM,
            Flags = new List<string>(), SystemFlags = new List<string>(), GeneratedAssets = new List<Tuple<Guid, Guid>>() };
        texture.ConsumeDataSegments(new AbstractExternalLoader[] {
            new ExternalLoader<TexturePixelData>(new TexturePixelData {
                PrimaryRawImage = new byte[] { 255, 0, 0, 255 }, RawImage = new[] { new[] { new byte[] { 255, 0, 0, 255 } } }
            })
        });
        var material = new Material { Name = "cloth_material", Guid = Guid.NewGuid() };
        material.Textures.Add(0, new AssetDependence<Texture>(texture));
        cloth.Meshes.Add(new Mesh { Material = new AssetDependence<Material>(material) });
        var loaded = new AssetItem[] { visible, cloth, material, texture };
        var warnings = new List<string>();
        var full = AssetExport.CollectDependencies(new[] { visible }, loaded, null, warnings);
        check(full.Count == 4 && full.Contains(cloth) && full.Contains(texture), "Cloth mesh and its material/texture dependencies without XML");
        var minimal = AssetExport.CollectDependencies(new[] { visible }, loaded, null, warnings, false);
        check(minimal.Count == 2 && minimal.Contains(cloth), "Standalone export includes cloth without unrelated materials");
        cloth.ClothMetamesh = visible.Guid;
        check(AssetExport.CollectDependencies(new[] { visible, cloth }, loaded, null, warnings, false).Count == 2,
            "Cloth cycles and multiselection deduplicated");
        cloth.ClothMetamesh = Guid.Empty;
        AssetExport.CollectDependencies(new[] { visible }, new AssetItem[0], null, warnings, false);
        check(warnings.Any(w => w.Contains("cloth simulation mesh not loaded") && w.Contains(cloth.Guid.ToString())), "Missing cloth warning");
        warnings.Clear();

        AssetExport.Export(full, directory, "$BASE/Modules/Test/AssetSources", warnings, includeTextureSources: true);
        var saved = (Metamesh)new AssetPackage(Path.Combine(directory, "cape_met.tpac"), true, true).Items.Single();
        check(saved.ClothMetamesh == cloth.Guid && saved.ClothString == "cloth_binding" && saved.UnknownString == "cape_body",
            "Cloth GUID and semantic strings retained during source remap");
        check(saved.Meshes[0].Flags.SequenceEqual(mesh.Flags) && saved.Meshes[0].ClothingMaterial.BendingStiffness == 0.27f &&
            saved.Meshes[0].ClothingMaterial.Gravity == 3.5f && saved.Meshes[0].ClothingMaterial.Wind == 0.6f &&
            saved.Meshes[0].ClothingMaterial.MaxLinearVelocity == 12f, "Cloth flags and settings retained");
        var opaque = saved.TypelessDataSegments.Single(s => s.TypeGuid == ClothMappingData.TYPE_GUID);
        check(opaque.OwnerGuid == mesh.Guid, "Cloth mapping owner GUID retained");
        var opaqueData = ((ExternalLoader<ExternalData>)opaque).Data;
        check(Bytes(w => opaqueData.WriteData(w, new Dictionary<object, object>())).SequenceEqual(mappingBytes), "Opaque cloth mapping bytes retained");
        check(Bytes(w => saved.EditmodeMisc.Data.WriteData(w, new Dictionary<object, object>())).SequenceEqual(miscBytes),
            "Loaded editor string pairs retained");
        var exportedTexture = (Texture)new AssetPackage(Path.Combine(directory, AssetExport.TextureImportDirectory, "cloth_texture_tex.tpac")).Items.Single();
        check(exportedTexture.Source == texture.Source, "Cooked cloth texture source preserved without editor data");
        check(texture.Source == "$BASE/original/cloth.png", "Original cloth texture source untouched");
        var combinedPath = Path.Combine(directory, "cloth_combined.tpac");
        AssetExport.Export(minimal, directory, "", warnings, combinedPath, includeTextureSources: true);
        check(new AssetPackage(combinedPath).Items.OfType<Metamesh>().Count() == 2, "Single TPAC contains visible and simulation meshes");
        var originalBytes = visible.WriteMetadata().Concat(new byte[] { 65, 66, 67, 68 }).ToArray();
        var future = new Metamesh { Name = "future", Guid = Guid.NewGuid() };
        using (var reader = new BinaryReader(new MemoryStream(originalBytes))) future.ReadMetadata(reader, originalBytes.Length);
        check(future.CreateExportCopy().WriteMetadata().SequenceEqual(originalBytes), "Unknown model metadata retained byte for byte");
        AssetExport.Export(new AssetItem[] { saved }, directory, "", warnings, Path.Combine(directory, "cloth_resaved.tpac"), includeTextureSources: true);
        var resaved = (Metamesh)new AssetPackage(Path.Combine(directory, "cloth_resaved.tpac"), true, true).Items.Single();
        check(resaved.TypelessDataSegments.Count == 2 && resaved.ClothMetamesh == cloth.Guid, "Loaded cloth model resaves successfully");
        check(warnings.Count == 1 && warnings[0].Contains("source path kept"), "Cooked cloth texture warns about unsafe source remap");
    }
}
