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
				case 1:
				{
					// C->S 62, 1: Place floor furniture from bag: invSlot(1), X(4), Y(4), Z(4), rot(1)
					if (tent.Owner != r || p.GetPtr() + 1 > p.Count) return;
					byte invSlot = p.Unpack8();
					uint x = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 35u;
					uint y = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 42u;
					uint z = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 1u;
					byte rot = (p.GetPtr() + 1 <= p.Count) ? p.Unpack8() : (byte)0;
					TentItem placed;
					if (tent.PlaceFurniture(r, invSlot, (ushort)x, (ushort)y, (ushort)z, rot, 0, out placed))
					{
						tent.Broadcast(tent.BuildFurnitureAddPacket(placed));
						if (Player.OnPlayerDirty != null && r.CharID > 0)
						{
							try { Player.OnPlayerDirty(r.CharID, r); } catch { }
						}
					}
					break;
				}
				case 2:
				{
					// C->S 62, 2: Pick up floor furniture: slotIdx(2)
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count) return;
					ushort slotIdx = p.Unpack16();
					if (slotIdx == 0 || slotIdx > 255) return;
					if (tent.HasChildren((byte)slotIdx))
					{
						SendNotice(r, "[小屋] 請先取下工作台上的工具再收納");
						return;
					}
					if (tent.PickupFurniture(r, (byte)slotIdx))
					{
						tent.Broadcast(tent.BuildFurnitureRemovePacket(slotIdx));
						if (Player.OnPlayerDirty != null && r.CharID > 0)
						{
							try { Player.OnPlayerDirty(r.CharID, r); } catch { }
						}
					}
					break;
				}
				case 3:
				{
					// C->S 62, 3: Move/rotate floor furniture: slotIdx(2), X(4), Y(4), Z(4), rot(1)
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count) return;
					ushort slotIdx = p.Unpack16();
					if (slotIdx == 0 || slotIdx > 255) return;
					uint x = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 35u;
					uint y = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 42u;
					uint z = (p.GetPtr() + 4 <= p.Count) ? p.Unpack32() : 1u;
					byte rot = (p.GetPtr() + 1 <= p.Count) ? p.Unpack8() : (byte)0;
					if (tent.MoveFurniture((byte)slotIdx, (ushort)x, (ushort)y, (ushort)z, rot, 255))
					{
						TentItem ti = tent.GetFurnitureByIndex((byte)slotIdx);
						if (ti != null)
						{
							tent.Broadcast(tent.BuildFurnitureMovePacket(ti));
						}
					}
					break;
				}
				case 4:
				{
					// C->S 62, 4: Mount tool from bag onto parent furniture: invSlot(1), parentSlot(2)
					if (tent.Owner != r || p.GetPtr() + 3 > p.Count) return;
					byte invSlot = p.Unpack8();
					ushort parentSlot = p.Unpack16();
					if (parentSlot == 0 || parentSlot > 255) return;
					TentItem child;
					if (tent.AttachTool(r, invSlot, (byte)parentSlot, out child))
					{
						tent.Broadcast(tent.BuildToolAttachPacket(child));
						if (Player.OnPlayerDirty != null && r.CharID > 0)
						{
							try { Player.OnPlayerDirty(r.CharID, r); } catch { }
						}
					}
					else
					{
						SendNotice(r, "[工作台] 無法放置此工具（工作台空間已滿或無效）");
					}
					break;
				}
				case 5:
				{
					// C->S 62, 5: Recycle/trash item into recycling bin: invSlot(1), qty(1), furnSlot(2)
					if (tent.Owner != r || p.GetPtr() + 4 > p.Count) return;
					byte invSlot = p.Unpack8();
					byte qty = p.Unpack8();
					ushort furnSlot = p.Unpack16();
					if (furnSlot == 0 || furnSlot > 255) return;
					TentItem target = tent.GetFurnitureByIndex((byte)furnSlot);
					if (target != null && target.ItemID == 38055 && invSlot >= 1 && invSlot <= 50 && qty > 0 && r.Inv != null)
					{
						InvItem rawSlot = r.Inv[invSlot];
						if (rawSlot != null && rawSlot.ItemID == 0 && rawSlot.Parent >= 1 && rawSlot.Parent <= 50)
						{
							invSlot = rawSlot.Parent;
						}
						InvItem removed = r.Inv.RemoveItem(invSlot, qty, true);
						if (removed != null && removed.ItemID > 0)
						{
							SendNotice(r, "[資源回收桶] 已回收物品");
							if (Player.OnPlayerDirty != null && r.CharID > 0)
							{
								try { Player.OnPlayerDirty(r.CharID, r); } catch { }
							}
						}
					}
					break;
				}
				case 6:
				{
					// C->S 62, 6: Detach child tool from parent furniture: childSlot(2), parentSlot(2)
					if (tent.Owner != r || p.GetPtr() + 4 > p.Count) return;
					ushort childSlot = p.Unpack16();
					ushort parentSlot = p.Unpack16();
					if (childSlot == 0 || childSlot > 255 || parentSlot > 255) return;
					ushort detachedId;
					if (tent.DetachTool(r, (byte)childSlot, (byte)parentSlot, out detachedId))
					{
						tent.Broadcast(tent.BuildFurnitureRemovePacket(childSlot));
						tent.Broadcast(tent.BuildFurnitureListPacket());
						tent.BroadcastAttachedTools();
						if (Player.OnPlayerDirty != null && r.CharID > 0)
						{
							try { Player.OnPlayerDirty(r.CharID, r); } catch { }
						}
					}
					break;
				}
				case 14:
				{
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count) return;
					ushort color = p.Unpack16();
					tent.SetFloorColor(color);
					break;
				}
				case 15:
				{
					if (tent.Owner != r || p.GetPtr() + 2 > p.Count) return;
					ushort color = p.Unpack16();
					tent.SetWallColor(color);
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
