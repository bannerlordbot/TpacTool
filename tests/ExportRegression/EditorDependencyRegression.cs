using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TpacTool.IO;
using TpacTool.Lib;

static class EditorDependencyRegression
{
    public static void Run(Action<bool, string> check)
    {
        var source = new Geometry { Guid = Guid.NewGuid(), Name = "source.fbx" };
        byte[] metadata;
        using (var buffer = new MemoryStream())
        {
            using (var writer = new BinaryWriter(buffer, System.Text.Encoding.UTF8, true))
            {
                writer.Write(1u);
                writer.Write(new byte[5]);
                writer.Write(source.Guid.ToByteArray());
                writer.Write(new byte[] { 17, 23, 42 });
            }
            metadata = buffer.ToArray();
        }
        var shape = new PhysicsShape { Guid = Guid.NewGuid(), Name = "body" };
        using (var reader = new BinaryReader(new MemoryStream(metadata)))
            shape.ReadMetadata(reader, metadata.Length);
        check(shape.SourceGeometry == source.Guid, "Physics source GUID is read at byte 9");
        check(shape.WriteMetadata().SequenceEqual(metadata), "Physics metadata remains byte-identical after source lookup");
        var warnings = new List<string>();
        var result = AssetExport.CollectDependencies(new[] { shape }, new AssetItem[] { shape, source }, null, warnings, false);
        check(result.Count == 2 && result.Contains(source) && warnings.Count == 0,
            "Physics editor source is collected even without materials");
        result = AssetExport.CollectDependencies(new[] { shape }, new AssetItem[] { shape }, null, warnings);
        var recovered = result.OfType<Geometry>().Single();
        check(result.Count == 2 && recovered.Guid == source.Guid && recovered.ResourceFile == "" &&
            recovered.AssetsUsingThis.Single().Item2 == shape.Guid, "Missing physics source is reconstructed without inventing an FBX path");
        check(warnings.Count == 1, "Reconstruction is disclosed");
        var secondPass = AssetExport.CollectDependencies(result, result, null, warnings);
        check(secondPass.OfType<Geometry>().Count() == 1 && warnings.Count == 1,
            "Collecting an already repaired selection does not duplicate the source or warning");
        var output = Path.Combine(Path.GetTempPath(), "PhysicsExport-" + Guid.NewGuid().ToString("N"));
        try
        {
            var companion = new PhysicsShape { Guid = Guid.NewGuid(), Name = "companion" };
            using (var reader = new BinaryReader(new MemoryStream(metadata))) companion.ReadMetadata(reader, metadata.Length);
            AssetExport.Export(new AssetItem[] { shape, companion }, output, "", new List<string>());
            var records = Directory.GetFiles(output, "*.tpac").SelectMany(file => new AssetPackage(file).Items).ToList();
            var shared = records.OfType<Geometry>().Single();
            check(shared.Guid == source.Guid && shared.AssetsUsingThis.Count == 2, "Shared physics source is exported once with both shapes");
            check(records.OfType<PhysicsShape>().All(body => body.WriteMetadata().SequenceEqual(metadata)), "Physics repair preserves cooked metadata");
            var recoveredCombined = Path.Combine(output, "recovered_combined.tpac");
            AssetExport.Export(new AssetItem[] { shape, companion }, output, "", new List<string>(), recoveredCombined);
            var combinedRecords = new AssetPackage(recoveredCombined).Items;
            check(combinedRecords.OfType<Geometry>().Single().AssetsUsingThis.Count == 2 &&
                combinedRecords.OfType<PhysicsShape>().All(body => body.SourceGeometry == source.Guid && body.WriteMetadata().SequenceEqual(metadata)),
                "Combined physics export supplies the shared editor record without clearing source GUIDs");
            var combined = Path.Combine(output, "combined.tpac");
            AssetExport.Export(new AssetItem[] { shape, source }, output, "", new List<string>(), combined);
            check(new AssetPackage(combined).Items.OfType<Geometry>().Single().Name == source.Name, "Existing source record is preserved in combined exports");
        }
        finally { if (Directory.Exists(output)) Directory.Delete(output, true); }
        metadata[0] = 2;
        using (var reader = new BinaryReader(new MemoryStream(metadata))) shape.ReadMetadata(reader, metadata.Length);
        check(shape.SourceGeometry == Guid.Empty && shape.WriteMetadata().SequenceEqual(metadata),
            "Unknown physics versions are preserved without guessing their source layout");

        var model = new Metamesh { Guid = Guid.NewGuid(), Name = "horse" };
        var mesh = new Mesh();
        mesh.ClothingMaterial.Gravity = 1;
        mesh.ClothingMaterial.Wind = 1;
        mesh.ClothingMaterial.BendingStiffness = 0.5f;
        model.Meshes.Add(mesh);
        check(!model.HasClothFlags && !model.HasClothMapping && model.ClothSetupStatus == "No cloth setup recorded",
            "Nonzero Clothing Material values do not claim a simulation setup");
        mesh.Flags.Add("force_enable_cloth");
        warnings.Clear();
        AssetExport.CollectDependencies(new[] { model }, new[] { model }, null, warnings);
        check(model.HasClothFlags && warnings.Single().Contains("without a cloth mesh reference"),
            "Enabled cloth without a reference is reported");
        mesh.Flags.Clear();
        model.TypelessDataSegments.Add(new ExternalLoader<ClothMappingData>(new ClothMappingData()));
        check(model.HasClothMapping && model.ClothSetupStatus.Contains("no cloth mesh reference"),
            "Mapping data is detected even without simulation flags");
        model.ClothMetamesh = Guid.NewGuid();
        warnings.Clear();
        AssetExport.CollectDependencies(new[] { model }, new[] { model }, null, warnings);
        check(warnings.Single().Contains(model.ClothMetamesh.ToString()), "Unresolved cloth reference is reported by GUID");
    }
}
