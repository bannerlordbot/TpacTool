using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TpacTool.IO;
using TpacTool.Lib;

static class ExportListRegression
{
    public static void Run(Action<bool, string> check, string directory)
    {
        var types = new[] { Metamesh.TYPE_GUID, Material.TYPE_GUID, Texture.TYPE_GUID, PhysicsShape.TYPE_GUID,
            Skeleton.TYPE_GUID, SkeletalAnimation.TYPE_GUID, AnimationClip.TYPE_GUID, OptimizedAnimation.TYPE_GUID,
            Geometry.TYPE_GUID, MeshEditData.TYPE_GUID, MorphAnimation.TYPE_GUID, Particle.TYPE_GUID,
            ParticleEffectData.TYPE_GUID, Shader.TYPE_GUID, ProceduralVectorField.TYPE_GUID, Guid.NewGuid() };
        var assets = types.Select((t, i) => new AssetItem(t) { Name = "asset_" + i, Guid = Guid.NewGuid() }).ToList();
        var issues = new List<string>();
        var text = ExportListLibrary.Format(assets);
        check(ExportListLibrary.Resolve(text, assets, issues).SequenceEqual(assets) && issues.Count == 0, "All known types and unknown type GUID roundtrip");
        check(ExportListLibrary.Resolve("ASSET_0 met\nasset_1,MTL\nasset_2\t_TEX.tpac\nasset_3 PHY\n# comment\n\nasset_0 MET", assets, issues).Count == 4,
            "Mixed types, spaces/tabs/commas, case, suffix, comments and duplicates");
        check(ExportListLibrary.Resolve("asset_0 " + Metamesh.TYPE_GUID + "\nasset_0 MET", assets, issues).Count == 1, "Exact type GUID also resolves known type and deduplicates");
        issues.Clear();
        var found = ExportListLibrary.Resolve("asset_0 TEX\nmissing MET\ninvalid\nasset_1 NOPE\nasset_3 PHY", assets, issues);
        check(found.Count == 1 && found[0] == assets[3] && issues.Count == 4, "Wrong types and missing/malformed lines reported without blocking valid entries");
        check(issues.Any(s => s.Contains("missing MET")) && issues.Any(s => s.Contains("asset_0 TEX")), "Missing report includes name and type");
        var sameName = new AssetItem[] { new Metamesh { Name = "same" }, new Texture { Name = "same" } };
        check(ExportListLibrary.Resolve("same TEX", sameName, new List<string>()).Single() is Texture, "Name matches cannot select wrong category");
        issues.Clear();
        check(ExportListLibrary.Resolve("asset_0 MET, asset_1 MTL, asset_2 TEX\nasset_3,PHY", assets, issues).Count == 4 && issues.Count == 0,
            "Bulk comma-separated paste mixed with newline and CSV entries");
        issues.Clear();
        check(ExportListLibrary.Resolve("asset_0 MET, invalid, asset_1 MTL", assets, issues).Count == 2 && issues.Count == 1,
            "Malformed comma entry does not swallow adjacent valid entries");

        var path = Path.Combine(directory, "ExportLists.xml");
        var library = new ExportListLibrary(path);
        check(library.Lists.Count == 0, "New libraries contain no bundled asset lists");
        library.Lists["Mixed & custom"] = text;
        library.Current = "asset_2 TEX";
        library.Save();
        var loaded = new ExportListLibrary(path);
        check(loaded.Lists["mixed & CUSTOM"] == text && loaded.Current == "asset_2 TEX", "Named lists and current cache survive restart");
        loaded.Lists.Remove("Mixed & custom");
        loaded.Save();
        check(!new ExportListLibrary(path).Lists.ContainsKey("Mixed & custom") && File.Exists(path + ".bak"), "Deletion persisted with previous library backup");
        check(ExportListLibrary.Resolve(loaded.Current, assets, new List<string>()).Single() == assets[2], "Cached list resolves to newly loaded assets");
        var corrupt = Path.Combine(directory, "broken.xml");
        File.WriteAllText(corrupt, "not XML");
        bool rejected = false;
        try { new ExportListLibrary(corrupt); } catch (System.Xml.XmlException) { rejected = true; }
        check(rejected && File.ReadAllText(corrupt) == "not XML", "Corrupt library not overwritten");
    }
}
