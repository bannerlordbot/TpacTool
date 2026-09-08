using System.IO;

namespace TpacTool.Lib
{
	/// <summary>A metadata snapshot that retains the original external data segments.</summary>
	public sealed class ExportAssetCopy : AssetItem
	{
		public ExportAssetCopy(AssetItem original, byte[] metadata) : base(original.Type)
		{
			CloneDo(original);
			using (var reader = new BinaryReader(new MemoryStream(metadata)))
				ReadMetadata(reader, metadata.Length);
			TypelessDataSegments.AddRange(original.TypelessDataSegments);
		}
	}
}
