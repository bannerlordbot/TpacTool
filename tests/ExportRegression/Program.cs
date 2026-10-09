using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TpacTool.IO;
using TpacTool.Lib;

class Program
{
    static int checks;
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
    static byte[] Bytes(Action<BinaryWriter> write) {
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){write(w);w.Flush();return m.ToArray();}
    }
    static T Read<T>(byte[] bytes) where T:ExternalData,new() {
        var data=new T();using(var r=new BinaryReader(new MemoryStream(bytes)))data.ReadData(r,new Dictionary<object,object>(),bytes.Length);
        Check(bytes.SequenceEqual(Bytes(w=>data.WriteData(w,new Dictionary<object,object>()))),typeof(T).Name+" roundtrip");return data;
    }
    static Texture Tex(string name,string source,int arrays=1) {
        var t=new Texture{Name=name,Guid=Guid.NewGuid(),Source=source,Width=1,Height=1,ArrayCount=(ushort)arrays,MipmapCount=1,
            Format=TextureFormat.R8G8B8A8_UNORM,Flags=new List<string>(),SystemFlags=new List<string>(),GeneratedAssets=new List<Tuple<Guid,Guid>>()};
        var p=new TexturePixelData{PrimaryRawImage=new byte[]{255,0,0,255},RawImage=Enumerable.Range(0,arrays).Select(i=>new[]{new byte[]{255,0,0,255}}).ToArray()};
        t.ConsumeDataSegments(new AbstractExternalLoader[]{new ExternalLoader<TexturePixelData>(p)});
        var settings=Read<TextureImportSettingsData>(Bytes(w=>{w.WriteSizedString("settings");w.Write(new byte[]{5,6,7});}));
        var info=Read<TextureSourceInfoData>(Bytes(w=>{for(int i=0;i<5;i++)w.Write(1);w.WriteSizedString("png");w.Write((ulong)4);}));
        t.ConsumeDataSegments(new AbstractExternalLoader[]{new ExternalLoader<TextureImportSettingsData>(settings),new ExternalLoader<TextureSourceInfoData>(info)});
        return t;
    }
    static PhysicsShape Shape(string name,PhysicsDescriptionData desc) {
        var s=new PhysicsShape{Name=name,Guid=Guid.NewGuid()};using(var r=new BinaryReader(new MemoryStream(new byte[]{1,2,3,4})))s.ReadMetadata(r,4);
        s.ConsumeDataSegments(new AbstractExternalLoader[]{new ExternalLoader<PhysicsDescriptionData>(desc)});return s;
    }
    static Texture LoadTexture(string path) {return (Texture)new AssetPackage(path).Items.Single();}
    static void Main(string[] args) {
        var dir=Path.Combine(Path.GetTempPath(),"TpacExportTests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        var desc=Read<PhysicsDescriptionData>(Bytes(w=>{w.WriteSizedString("shield");w.Write(0);w.Write(0);w.Write(0);}));
        Read<TextureSourceInfoData>(Bytes(w=>{for(int i=0;i<5;i++)w.Write(1);w.WriteSizedString("png");w.Write((ulong)4);}));
        Read<TextureImportSettingsData>(Bytes(w=>{w.WriteSizedString("settings");w.Write(new byte[]{5,6,7});}));
        var t=Tex("shield_d","$BASE/old/shield.png");var mat=new Material{Name="shield_mat",Guid=Guid.NewGuid()};
        mat.Textures.Add(0,new AssetDependence<Texture>(t));mat.Textures.Add(1,new AssetDependence<Texture>(t));
        var model=new Metamesh{Name="test_shield",Guid=Guid.NewGuid()};
        model.Meshes.Add(new Mesh{Material=new AssetDependence<Material>(mat),SecondMaterial=new AssetDependence<Material>(mat)});
        var body=Shape("bo_test_shield",desc);var cap=Shape("bo_cap_test_shield",desc);var unrelated=Shape("bo_other",desc);
        var loaded=new AssetItem[]{model,mat,t,body,cap,unrelated};var warnings=new List<string>();
        var refs=new Dictionary<string,List<string>>{{model.Name,AssetExport.PhysicsNames(new[]{"<Item><Flags arbitrary='bo_test_shield' ignored='prefix_bo_other'/></Item>"}).ToList()}};
        Check(refs[model.Name].Count==1,"Attribute prefixes");
        Check(AssetExport.CollectDependencies(new[]{model},loaded,null,warnings).Count==3,"No XML, no physics");
        var assets=AssetExport.CollectDependencies(new AssetItem[]{model,mat},loaded,refs,warnings);
        Check(assets.Count==5 && assets.Contains(body) && assets.Contains(cap) && !assets.Contains(unrelated),"Body/cap matching and deduplication");
        Check(AssetExport.CollectDependencies(new[]{mat},loaded,refs,warnings).Count==2,"Standalone material textures");
        refs[model.Name].Add("bo_missing");AssetExport.CollectDependencies(new[]{model},loaded,refs,warnings);
        Check(warnings.Any(w=>w.Contains("bo_missing")),"Missing physics warning");warnings.Clear();
        AssetExport.Export(assets,dir,"$BASE/Modules/Test/AssetSources",warnings, includeTextureSources: true);
        Check(warnings.Count==0,"Export warnings");Check(Directory.GetFiles(dir,"*.tpac").Length==4 && Directory.GetFiles(Path.Combine(dir, AssetExport.TextureImportDirectory), "*.tpac").Length==1,"Separate TPACs");
        var back=LoadTexture(Path.Combine(dir, AssetExport.TextureImportDirectory, "shield_d_tex.tpac"));
        Check(back.Source=="$BASE/Modules/Test/AssetSources/TextureSources/shield.png","Source remap");Check(t.Source=="$BASE/old/shield.png","Original unchanged");
        Check(File.ReadAllBytes(Path.Combine(dir,"TextureSources","shield.png")).Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}),"PNG signature");
        Check(back.TexturePixels.Data.PrimaryRawImage.SequenceEqual(t.TexturePixels.Data.PrimaryRawImage),"Pixel roundtrip");
        foreach(var absent in new[]{TextureImportSettingsData.TYPE_GUID,TextureSourceInfoData.TYPE_GUID}) {
            var cooked=Tex("cooked","$BASE/original/cooked.png");
            cooked.TypelessDataSegments.RemoveAll(s=>s.TypeGuid==absent);
            var cookedWarnings=new List<string>();
            AssetExport.Export(new AssetItem[]{cooked},dir,"$BASE/Modules/Test/AssetSources",cookedWarnings, includeTextureSources: true);
            Check(LoadTexture(Path.Combine(dir, AssetExport.TextureImportDirectory, "cooked_tex.tpac")).Source==cooked.Source,"Incomplete editor data prevents source remap: "+absent);
            Check(cookedWarnings.Count==1&&cookedWarnings[0].Contains("source path kept"),"Unsafe remap warning");
            Check(File.Exists(Path.Combine(dir,"TextureSources","cooked.png")),"Cooked source still exported separately");
            var combinedCooked=Path.Combine(dir,"cooked_combined.tpac");
            AssetExport.Export(new AssetItem[]{cooked},dir,"$BASE/Modules/Test/AssetSources",cookedWarnings,combinedCooked, includeTextureSources: true);
            Check(LoadTexture(combinedCooked).Source==cooked.Source,"Combined cooked texture preserves source");
        }
        var phy=new AssetPackage(Path.Combine(dir,body.Name+"_phy.tpac"),true,true);
        Check(phy.Items.Single().WriteMetadata().SequenceEqual(body.WriteMetadata()),"Physics metadata");phy.Save(Path.Combine(dir,"loaded_physics.tpac"));
        Check(new AssetPackage(Path.Combine(dir,"loaded_physics.tpac"),true,true).Items.Single().TypelessDataSegments.Count==1,"Loaded physics resave");
        var metadata=t.WriteMetadata();metadata[0]=3;metadata=metadata.Concat(Enumerable.Range(0,39).Select(i=>(byte)(i+1))).ToArray();
        var modern=Tex("modern","");using(var r=new BinaryReader(new MemoryStream(metadata)))modern.ReadMetadata(r,metadata.Length);
        Check(modern.CreateExportCopy(modern.Source).WriteMetadata().SequenceEqual(metadata),"Texture unknown fields preserved");
        var remapped=modern.CreateExportCopy("$BASE/new/image.png").WriteMetadata();
        Check(remapped.Skip(remapped.Length-39).SequenceEqual(metadata.Skip(metadata.Length-39)),"Remap preserves unknown tail");
        var array=Tex("array","$BASE/old/array.png",2);AssetExport.Export(new AssetItem[]{array},dir,"$BASE/Modules/Test/AssetSources",warnings, includeTextureSources: true);
        Check(File.ReadAllBytes(Path.Combine(dir,"TextureSources","array.dds")).Take(4).SequenceEqual(new byte[]{68,68,83,32}),"Array DDS signature");
        Check(LoadTexture(Path.Combine(dir, AssetExport.TextureImportDirectory, "array_tex.tpac")).Source.EndsWith("array.dds"),"DDS fallback remap");
        var missing=Tex("missing","$BASE/old.png");missing.TexturePixels=null;missing.TypelessDataSegments.Clear();
        AssetExport.Export(new AssetItem[]{missing},dir,"$BASE/Modules/Test/AssetSources",warnings, includeTextureSources: true);
        Check(LoadTexture(Path.Combine(dir, AssetExport.TextureImportDirectory, "missing_tex.tpac")).Source==missing.Source,"No remap without pixels");
        var dds=Tex("dds","$BASE/original/same.dds");var duplicate=Tex("dds2","$BASE/different/same.dds");
        AssetExport.Export(new AssetItem[]{dds,duplicate},dir,"$BASE/Modules/Test/AssetSources",warnings,Path.Combine(dir,"combined.tpac"), includeTextureSources: true);
        Check(new AssetPackage(Path.Combine(dir,"combined.tpac")).Items.OfType<Texture>().Select(x=>x.Source).Distinct().Count()==2,"Source name collision");
        Check(File.Exists(Path.Combine(dir,"TextureSources","same.dds"))&&File.Exists(Path.Combine(dir,"TextureSources","same_2.dds")),"DDS filenames");
        AssetExport.Export(new AssetItem[]{dds},dir,"$BASE/Modules/Test/AssetSources",warnings, includeTextureSources: true);
        Check(LoadTexture(Path.Combine(dir, AssetExport.TextureImportDirectory, "dds_tex.tpac")).Source=="$BASE/Modules/Test/AssetSources/TextureSources/same.dds","Game-relative path");
        bool invalid=false;
        try {AssetExport.Export(new AssetItem[]{dds},dir,"Z:relative",warnings, includeTextureSources: true);}catch(ArgumentException){invalid=true;}
        Check(invalid,"Reject drive-relative remap");
        var originalPng=File.ReadAllBytes(Path.Combine(dir,"TextureSources","shield.png"));
        var bad=Tex("bad","$BASE/old/shield.png");bad.Format=TextureFormat.UNKNOWN;
        AssetExport.Export(new AssetItem[]{bad},dir,"$BASE/Modules/Test/AssetSources",warnings, includeTextureSources: true);
        Check(File.ReadAllBytes(Path.Combine(dir,"TextureSources","shield.png")).SequenceEqual(originalPng),"Failed image keeps existing source intact");
        Check(LoadTexture(Path.Combine(dir, AssetExport.TextureImportDirectory, "bad_tex.tpac")).Source==bad.Source,"Failed image keeps metadata source");
        var geometry=new Geometry{Name="geometry",Guid=Guid.NewGuid(),ResourceFile="$BASE/old/model.fbx"};
        AssetExport.Export(new AssetItem[]{geometry},dir,"$BASE/Modules/Test/AssetSources",warnings, includeTextureSources: true);
        Check(((Geometry)new AssetPackage(Path.Combine(dir,"geometry_geo.tpac")).Items.Single()).ResourceFile=="$BASE/Modules/Test/AssetSources/model.fbx","Geometry source remap");
        Check(geometry.ResourceFile=="$BASE/old/model.fbx","Geometry original unchanged");
        ClothRegression.Run(Check, Path.Combine(dir, "cloth"));
        EditorDependencyRegression.Run(Check);
        TextureEditorRegression.Run(Check, Path.Combine(dir, "editor"));
        DdsHeaderRegression.Run(Check);
        ExportListRegression.Run(Check, Path.Combine(dir, "lists"));
        Console.WriteLine("PASS: "+checks+" checks.");
        Directory.Delete(dir, true);
    }
}
static class TestStrings
{
    public static void WriteSizedString(this BinaryWriter writer, string value)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }
}
