using System;
using System.Text;
using DataFiles;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC62 : AC
	{
		public override int ID
		{
			get { return 62; }
		}

		private static void SendNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(2);
				pkt.Pack8(2);
				pkt.Pack32(p.CharID);
				byte[] bytes = Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) pkt.PackArray(bytes);
				p.Send(pkt);
			}
			catch
			{
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null) return;
			try
			{
				byte sub = p.Unpack8();
				Tent tent = (r.CurMap as Tent) ?? r.Tent;
				if (tent == null) return;

				switch (sub)
				{
				case 6:
				{
					if (tent.Owner != r) return;
					byte invSlot = p.Unpack8();
					ushort x = (p.Count >= 5) ? p.Unpack16() : (ushort)400;
					ushort y = (p.Count >= 7) ? p.Unpack16() : (ushort)400;
					ushort z = (p.Count >= 9) ? p.Unpack16() : (ushort)0;
					byte rot = (p.Count >= 10) ? p.Unpack8() : (byte)0;
					byte fl = (p.Count >= 11) ? p.Unpack8() : (byte)1;
					TentItem placed;
					if (tent.PlaceFurniture(r, invSlot, x, y, z, rot, fl, out placed))
					{
						SendPacket ack = new SendPacket(17652);
						ack.Pack8(62);
						ack.Pack8(6);
						ack.Pack16(placed.ItemID);
						ack.Pack8(placed.index);
						ack.Pack16(placed.tentX);
						ack.Pack16(placed.tentY);
						ack.Pack16(placed.tentZ);
						ack.Pack8(placed.rotate);
						ack.Pack8(placed.floor);
						tent.Broadcast(ack);
					}
					break;
				}
				case 7:
				{
					if (tent.Owner != r) return;
					byte idx = p.Unpack8();
					ushort x = (p.Count >= 5) ? p.Unpack16() : (ushort)400;
					ushort y = (p.Count >= 7) ? p.Unpack16() : (ushort)400;
					ushort z = (p.Count >= 9) ? p.Unpack16() : (ushort)0;
					byte rot = (p.Count >= 10) ? p.Unpack8() : (byte)0;
					byte fl = (p.Count >= 11) ? p.Unpack8() : (byte)1;
					if (tent.MoveFurniture(idx, x, y, z, rot, fl))
					{
						SendPacket ack = new SendPacket(17652);
						ack.Pack8(62);
						ack.Pack8(7);
						ack.Pack8(idx);
						ack.Pack16(x);
						ack.Pack16(y);
						ack.Pack16(z);
						ack.Pack8(rot);
						ack.Pack8(fl);
						tent.Broadcast(ack);
					}
					break;
				}
				case 8:
				case 9:
				case 19:
				case 20:
				{
					if (tent.Owner != r) return;
					byte idx = p.Unpack8();
					if (tent.PickupFurniture(r, idx))
					{
						SendPacket ack = new SendPacket(17652);
						ack.Pack8(62);
						ack.Pack8(sub);
						ack.Pack8(idx);
						tent.Broadcast(ack);
					}
					break;
				}
				case 14:
				{
					if (tent.Owner != r) return;
					ushort color = p.Unpack16();
					tent.SetFloorColor(color);
					break;
				}
				case 15:
				{
					if (tent.Owner != r) return;
					ushort color = p.Unpack16();
					tent.SetWallColor(color);
					break;
				}
				case 10:
				case 12:
				case 16:
				case 21:
				case 22:
				{
					if (p.Count >= 4)
					{
						ushort outItemId = p.Unpack16();
						byte qty = (p.Count >= 5) ? p.Unpack8() : (byte)1;
						if (qty == 0) qty = 1;
						string msg;
						bool ok = Compound2DatLoader.TryCraft(r, outItemId, qty, true, out msg);
						SendNotice(r, "[工作台] " + msg);
						SendPacket ack = new SendPacket(17652);
						ack.Pack8(62);
						ack.Pack8(sub);
						ack.Pack8((byte)(ok ? 1 : 0));
						ack.Pack16(outItemId);
						r.Send(ack);
					}
					break;
				}
				}
			}
			catch
			{
			}
		}
	}
}
