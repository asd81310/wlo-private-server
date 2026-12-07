using System.Collections.Generic;
using Network;
using RCLibrary.Core.Networking;

namespace Game
{
	public static class charExt
	{
		public static IEnumerable<byte> ToArray(this Character src)
		{
			if (src == null)
			{
				return null;
			}
			global::System.Tools.PacketBuilder packetBuilder = new global::System.Tools.PacketBuilder();
			packetBuilder.Begin(null);
			packetBuilder.Add(src.Slot);
			packetBuilder.Add(src.CharName);
			packetBuilder.Add(src.Level);
			packetBuilder.Add((byte)src.Element);
			packetBuilder.Add(src.FullHP);
			packetBuilder.Add(src.CurHP);
			packetBuilder.Add(src.FullSP);
			packetBuilder.Add(src.CurSP);
			packetBuilder.Add((uint)src.TotalExp);
			packetBuilder.Add(src.Gold);
			packetBuilder.Add((ushort)src.Body);
			packetBuilder.Add((ushort)src.Head);
			packetBuilder.Add(src.HairColor);
			packetBuilder.Add(src.SkinColor);
			packetBuilder.Add(src.ClothingColor);
			packetBuilder.Add(src.EyeColor);
			packetBuilder.Add(src.Reborn);
			packetBuilder.Add((byte)src.Job);
			for (byte b = 1; b < 7; b++)
			{
				packetBuilder.Add(src[b].ItemID);
			}
			return packetBuilder.End();
		}

		public static SendPacket ToAC3Packet(this Character src)
		{
			if (src == null)
			{
				return null;
			}
			global::System.Tools.PacketBuilder packetBuilder = new global::System.Tools.PacketBuilder();
			packetBuilder.Begin(17652);
			packetBuilder.Add((byte)3);
			packetBuilder.Add(src.CharID);
			packetBuilder.Add((byte)src.Body);
			packetBuilder.Add((byte)src.Element);
			packetBuilder.Add(src.Level);
			packetBuilder.Add((src.CurMap != null) ? (ushort)src.CurMap.MapID : src.LoginMap);
			packetBuilder.Add(src.CurX);
			packetBuilder.Add(src.CurY);
			packetBuilder.Add((byte)0);
			packetBuilder.Add((ushort)src.Head);
			packetBuilder.Add(src.HairColor);
			packetBuilder.Add(src.SkinColor);
			packetBuilder.Add(src.ClothingColor);
			packetBuilder.Add(src.EyeColor);
			packetBuilder.Add(src.WornCount);
			packetBuilder.Add(src.Worn_Equips);
			packetBuilder.Add(0);
			packetBuilder.Add((byte)0);
			packetBuilder.Add(src.Reborn);
			packetBuilder.Add((byte)src.Job);
			packetBuilder.Add(src.CharName);
			packetBuilder.Add(src.NickName);
			packetBuilder.Add(255);
			return new SendPacket(packetBuilder.End());
		}
	}
}
