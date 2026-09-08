using System;

namespace TpacTool.Lib
{
	public class PhysicsShape : AssetItem
	{
		public static readonly Guid TYPE_GUID = Guid.Parse("e8528e0e-64b6-4e61-bae0-7569c0452aea");

		public PhysicsShape() : base(TYPE_GUID)
		{
		}

		// Version 1 stores the source Geometry GUID after the version and five opaque bytes.
		public Guid SourceGeometry { get; private set; }

		public override void ReadMetadata(System.IO.BinaryReader stream, int totalSize)
		{
			var start = stream.BaseStream.Position;
			base.ReadMetadata(stream, totalSize);
			SourceGeometry = Guid.Empty;
			if (totalSize >= 25)
			{
				stream.BaseStream.Position = start;
				if (stream.ReadUInt32() == 1)
				{
					stream.BaseStream.Position = start + 9;
					SourceGeometry = stream.ReadGuid();
				}
			}
			stream.BaseStream.Position = start + totalSize;
		}
	}
}
