using System.Collections.Generic;
using Game.Code;

namespace Network.Packets
{
	/// <summary>Typed S->C packet builders for AC 62 (Tent Furniture, Tools, Floor/Wall Style).</summary>
	public static class TentPackets
	{
		/// <summary>57-byte (0x39) TentFurnitureRecord matching aLogin.exe FUN_007cf598.</summary>
		public static void Pack57BRecord(SendPacket pkt, TentItem ti)
		{
			pkt.Pack16(ti.ItemID);
			pkt.Pack32((uint)ti.tentX);
			pkt.Pack32((uint)ti.tentY);
			pkt.Pack32((uint)((ti.parentSlot == 0 && ti.tentZ == 0) ? 1 : ti.tentZ));
			pkt.Pack8(ti.rotate);
			pkt.Pack16((ushort)ti.parentSlot);
			pkt.PackArray(new byte[30]);
			pkt.Pack8(ti.floor);
			pkt.PackArray(new byte[9]);
		}

		public static SendPacket FurnitureAdd(TentItem ti)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(1);
			pkt.Pack16((ushort)ti.index);
			Pack57BRecord(pkt, ti);
			return pkt;
		}

		public static SendPacket FurnitureRemove(ushort slotIdx)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(2);
			pkt.Pack16(slotIdx);
			return pkt;
		}

		public static SendPacket FurnitureMove(TentItem ti)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(3);
			pkt.Pack16((ushort)ti.index);
			pkt.Pack32((uint)ti.tentX);
			pkt.Pack32((uint)ti.tentY);
			pkt.Pack32((uint)(ti.tentZ == 0 ? 1 : ti.tentZ));
			pkt.Pack8(ti.rotate);
			return pkt;
		}

		public static SendPacket FurnitureList(uint ownerCharId, List<TentItem> items)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(4);
			pkt.Pack32(ownerCharId);
			if (items != null)
			{
				for (int i = 0; i < items.Count; i++)
				{
					TentItem ti = items[i];
					if (ti == null || ti.ItemID == 0 || ti.index == 0 || ti.index > 130 || ti.parentSlot > 0) continue;
					pkt.Pack16((ushort)ti.index);
					Pack57BRecord(pkt, ti);
				}
			}
			return pkt;
		}

		public static SendPacket ToolAttach(TentItem child)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(5);
			pkt.Pack16((ushort)child.index);
			pkt.Pack16(child.ItemID);
			pkt.Pack16((ushort)child.parentSlot);
			return pkt;
		}

		public static SendPacket FloorColor(ushort color)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(14);
			pkt.Pack16(color);
			return pkt;
		}

		public static SendPacket WallColor(ushort color)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(62);
			pkt.Pack8(15);
			pkt.Pack16(color);
			return pkt;
		}
	}
}
