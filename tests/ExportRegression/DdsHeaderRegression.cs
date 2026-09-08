using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TpacTool.IO;
using TpacTool.Lib;

static class DdsHeaderRegression
{
    public static void Run(Action<bool, string> check)
    {
        // Expected header values follow Microsoft's DDS_HEADER / DDS_HEADER_DXT10
        // definitions, independently of TpacTool's reader and format helpers.
        foreach (var format in new[] { TextureFormat.DXT1, TextureFormat.DXT5, TextureFormat.BC5, TextureFormat.R8G8B8A8_UNORM })
        {
            var uncompressed = format == TextureFormat.R8G8B8A8_UNORM;
            var payloadSize = uncompressed ? 256 : format == TextureFormat.DXT1 ? 32 : 64;
            var payload = Enumerable.Range(0, payloadSize).Select(i => (byte)i).ToArray();
            var texture = new Texture { Width = 8, Height = 8, MipmapCount = 1, ArrayCount = 1, Format = format,
                Flags = new List<string>(), SystemFlags = new List<string>(), GeneratedAssets = new List<Tuple<Guid, Guid>>() };
            texture.ConsumeDataSegments(new AbstractExternalLoader[] {
                new ExternalLoader<TexturePixelData>(new TexturePixelData { PrimaryRawImage = payload, RawImage = new[] { new[] { payload } } })
            });
            byte[] bytes;
            using (var memory = new MemoryStream())
            {
                new DdsExporter { Texture = texture }.Export(memory);
                bytes = memory.ToArray();
            }
            var flags = BitConverter.ToUInt32(bytes, 8);
            check((flags & (uncompressed ? 0x8u : 0x80000u)) != 0 && (flags & (uncompressed ? 0x80000u : 0x8u)) == 0,
                format + " advertises the correct pitch/linear-size field");
            check(BitConverter.ToUInt32(bytes, 20) == (uncompressed ? 32u : (uint)payloadSize), format + " header size is row pitch or whole top mip as required");
            var fourCC = System.Text.Encoding.ASCII.GetString(bytes, 84, 4);
            if (format == TextureFormat.BC5)
                check(fourCC == "DX10" && BitConverter.ToUInt32(bytes, 128) == 83 && BitConverter.ToUInt32(bytes, 132) == 3 &&
                    BitConverter.ToUInt32(bytes, 140) == 1, "BC5 is explicitly DXGI_FORMAT_BC5_UNORM, 2D, one array element");
            else if (!uncompressed) check(fourCC == (format == TextureFormat.DXT1 ? "DXT1" : "DXT5"), "Legacy compression FourCC");
            var offset = format == TextureFormat.BC5 ? 148 : 128;
            check(bytes.Skip(offset).SequenceEqual(payload), format + " payload is unchanged by header encoding");
        }
    }
}
