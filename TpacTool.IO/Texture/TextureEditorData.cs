using System;
using System.IO;
using System.Linq;
using System.Text;
using TpacTool.Lib;

namespace TpacTool.IO
{
	// Observed in editor-created HCAModAssets textures: a sized preset followed by
	// 104 zero bytes for default import options. This is not a recovered artist preset.
	internal static class TextureEditorData
	{
		internal static bool Supports(Texture texture)
		{
			return texture.HasPixelData && texture.ArrayCount == 1 && texture.Width > 0 && texture.Height > 0 &&
				!texture.SystemFlags.Contains("is_cubemap") &&
				texture.MipmapCount > 0 && texture.GeneratedAssets.Count == 0 && texture.BillboardMaterial.IsEmpty() &&
				new[] { "DXT1", "DXT3", "DXT5", "BC4", "BC5" }.Contains(texture.Format.ToString());
		}

		internal static void AddMissing(AssetItem copy, Texture texture, string imagePath)
		{
			if (!copy.TypelessDataSegments.Any(s => s.TypeGuid == TextureImportSettingsData.TYPE_GUID))
			{
				var preset = texture.Format.ToString() == "BC5" || texture.Flags.Contains("is_bumpmap") ? "normalmap" :
					texture.Flags.Contains("is_specularmap") ? "specularmap" : "albedo";
				copy.TypelessDataSegments.Add(Segment(TextureImportSettingsData.TYPE_GUID, texture.Guid, writer =>
				{
					WriteString(writer, preset);
					writer.Write(new byte[104]);
				}));
			}
			// DDS source info must describe the newly written image, even if old info exists.
			copy.TypelessDataSegments.RemoveAll(s => s.TypeGuid == TextureSourceInfoData.TYPE_GUID);
			copy.TypelessDataSegments.Add(Segment(TextureSourceInfoData.TYPE_GUID, texture.Guid, writer =>
			{
				writer.Write(texture.Width);
				writer.Write(texture.Height);
				writer.Write(1); // depth
				writer.Write(1); // array
				writer.Write((int)texture.MipmapCount);
				WriteString(writer, texture.Format.ToString());
				writer.Write((ulong)new FileInfo(imagePath).Length);
			}));
		}

		private static AbstractExternalLoader Segment(Guid type, Guid owner, Action<BinaryWriter> write)
		{
			using (var memory = new MemoryStream())
			using (var writer = new BinaryWriter(memory))
			{
				write(writer);
				writer.Flush();
				memory.Position = 0;
				var data = new ExternalData(type);
				using (var reader = new BinaryReader(memory)) data.ReadData(reader, null, (int)memory.Length);
				return new ExternalLoader<ExternalData>(data) { OwnerGuid = owner };
			}
		}

		private static void WriteString(BinaryWriter writer, string value)
		{
			var bytes = Encoding.UTF8.GetBytes(value);
			writer.Write(bytes.Length);
			writer.Write(bytes);
		}
	}
}
