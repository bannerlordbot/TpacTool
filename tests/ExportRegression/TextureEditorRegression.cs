using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TpacTool.IO;
using TpacTool.Lib;

static class TextureEditorRegression
{
    public static void Run(Action<bool, string> check, string directory)
    {
        var texture = new Texture { Name = "cooked_normal", Guid = Guid.NewGuid(), Source = "$BASE/old/normal.png",
            Width = 4, Height = 4, ArrayCount = 1, MipmapCount = 1, Format = TextureFormat.BC5,
            Flags = new List<string>(), SystemFlags = new List<string>(), GeneratedAssets = new List<Tuple<Guid, Guid>>() };
        var pixels = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        texture.ConsumeDataSegments(new AbstractExternalLoader[] {
            new ExternalLoader<TexturePixelData>(new TexturePixelData { PrimaryRawImage = pixels, RawImage = new[] { new[] { pixels } } })
        });
        var warnings = new List<string>();
        var packagesOnly = Path.Combine(directory, "packages_only");
        check(!AssetExport.Export(new AssetItem[] { texture }, packagesOnly, "", warnings),
            "Texture sources are opt-in and do not request import guidance when disabled");
        var unchanged = (Texture)new AssetPackage(Path.Combine(packagesOnly, "cooked_normal_tex.tpac")).Items.Single();
        check(unchanged.Source == texture.Source && unchanged.TypelessDataSegments.Count == texture.TypelessDataSegments.Count &&
            !Directory.Exists(Path.Combine(packagesOnly, "TextureSources")),
            "Disabling sources preserves texture paths and editor records without writing images");
        var destination = "$BASE/Modules/Test/AssetSources/Textures";
        check(AssetExport.Export(new AssetItem[] { texture }, directory, destination, warnings, includeTextureSources: true),
            "Successful source export requests import guidance");
        var saved = (Texture)new AssetPackage(Path.Combine(directory, AssetExport.TextureImportDirectory, "cooked_normal_tex.tpac"), true, true).Items.Single();
        check(saved.Guid == texture.Guid && saved.Source == destination + "/TextureSources/normal.dds", "Rebuilt texture retains identity and remaps DDS");
        check(saved.TexturePixels.Data.PrimaryRawImage.SequenceEqual(pixels), "Rebuild preserves compressed pixels");
        var settings = saved.TypelessDataSegments.OfType<ExternalLoader<TextureImportSettingsData>>().Single();
        var info = saved.TypelessDataSegments.OfType<ExternalLoader<TextureSourceInfoData>>().Single();
        check(settings.OwnerGuid == texture.Guid && info.OwnerGuid == texture.Guid, "Editor segments owned by texture");
        check(settings.Data.UnknownString == "normalmap" && settings.Data.UnknownBytes.SequenceEqual(new byte[104]), "Observed default normal preset layout");
        check(info.Data.Width == 4 && info.Data.Height == 4 && info.Data.Depth == 1 && info.Data.Array == 1 &&
            info.Data.Mipmap == 1 && info.Data.Format == "BC5" && info.Data.SourceSize == (ulong)new FileInfo(Path.Combine(directory, "TextureSources", "normal.dds")).Length,
            "Source info describes emitted DDS");
        check(texture.TypelessDataSegments.Count == 1 && texture.Source == "$BASE/old/normal.png", "Rebuild leaves original untouched");
        check(warnings.Count == 1 && warnings[0].Contains("default import options"), "Rebuild reports default import options");
        foreach (var badPath in new[] { "", "$BASE/Modules/Test/Assets", "$BASE/Modules/Test/AssetSourcesWrong", "$BASE/Modules/Test/AssetSources/../Assets" }) {
            bool rejected = false;
            try { AssetExport.Export(new AssetItem[] { texture }, directory, badPath, warnings, includeTextureSources: true); }
            catch (ArgumentException) { rejected = true; }
            check(rejected, "Rebuild rejects non-source folder");
        }
        var combined = Path.Combine(directory, "combined.tpac");
        AssetExport.Export(new AssetItem[] { texture }, directory, destination, warnings, combined, true);
        check(((Texture)new AssetPackage(combined).Items.Single()).Source.EndsWith("normal.dds"), "Combined rebuild");
        var firstStage = new AssetPackage(Path.Combine(directory, AssetExport.TextureImportDirectory, "textures.tpac"));
        check(firstStage.Items.Count == 1 && firstStage.Items[0] is Texture && firstStage.Items[0].Guid == texture.Guid,
            "Combined exports supply a texture-only compilation package with the same identity");
        check(!File.Exists(Path.Combine(directory, "ImportInstructions.txt")), "Import guidance is not written to a file");
        check(!AssetExport.Export(new AssetItem[] { new Metamesh { Guid = Guid.NewGuid(), Name = "model" } },
            Path.Combine(directory, "no_sources"), "", warnings), "Exports without source images do not request texture guidance");
        texture.ArrayCount = 2;
        texture.TexturePixels.Data.RawImage = new[] { new[] { pixels }, new[] { pixels } };
        texture.TexturePixels.UserData[TexturePixelData.KEY_ARRAY] = 2;
        AssetExport.Export(new AssetItem[] { texture }, directory, destination, warnings, includeTextureSources: true);
        check(((Texture)new AssetPackage(Path.Combine(directory, AssetExport.TextureImportDirectory, "cooked_normal_tex.tpac")).Items.Single()).Source == texture.Source,
            "Unsupported arrays retain safe fallback");
    }
}
