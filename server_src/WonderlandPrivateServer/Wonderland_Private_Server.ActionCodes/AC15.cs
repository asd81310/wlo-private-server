using System;
using System.IO;
using System.Text;
using Game;
using Game.Code;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC15 : AC
	{
		private static readonly Encoding Big5 = Encoding.GetEncoding(950);
		public const int MaxPetNameBytes = 10;

		public override int ID
		{
			get { return 15; }
		}

		private static bool HasRemaining(RecievePacket r, int bytes)
		{
			if (r == null || bytes < 0) return false;
			int ptr = r.GetPtr();
			return ptr >= 0 && ptr + bytes <= r.Count;
		}

		private static bool IsInBattleOrTrade(Player p)
		{
			if (p == null) return true;
			if (p.MyBattle != null) return true;
			if (p.CharID > 0 && BattleManager.IsInBattle(p.CharID)) return true;
			if (p.CharID > 0 && TradeManager.IsInTrade(p.CharID)) return true;
			return false;
		}

		public static bool IsValidPetName(string name)
		{
			if (string.IsNullOrWhiteSpace(name))
			{
				return false;
			}
			for (int i = 0; i < name.Length; i++)
			{
				if (char.IsControl(name[i]))
				{
					return false;
				}
			}
			int byteLen = Big5.GetByteCount(name);
			return byteLen >= 1 && byteLen <= MaxPetNameBytes;
		}

		private static byte ResolveAnchorInvSlot(Player p, byte invSlot)
		{
			if (p == null || p.Inv == null || invSlot < 1 || invSlot > 50) return 0;
			InvItem raw = p.Inv[invSlot];
			if (raw == null) return 0;
			if (raw.ItemID == 0 && raw.Parent >= 1 && raw.Parent <= 50)
			{
				invSlot = raw.Parent;
				raw = p.Inv[invSlot];
				if (raw == null) return 0;
			}
			return invSlot;
		}

		private static ushort ResolveVehicleIdSafe(ushort itemId)
		{
			if (itemId == 0) return 0;
			ushort vehId = (Player.ResolveVehicleIdFunc != null) ? Player.ResolveVehicleIdFunc(itemId) : (ushort)0;
			if (vehId == 0)
			{
				vehId = DataFiles.TrafficDatLoader.ResolveVehicleId(itemId);
			}
			if (vehId == 0 && itemId >= 48000 && itemId < 49000)
			{
				vehId = itemId;
			}
			return vehId;
		}

		private static bool TryFindVehicleSlot(Player p, ushort vehId, ref byte invSlot)
		{
			if (p == null || p.Inv == null || vehId == 0) return false;
			if (invSlot >= 1 && invSlot <= 50 && p.MatchesVehicleItem(invSlot, vehId))
			{
				return true;
			}
			for (byte s = 1; s <= 50; s++)
			{
				if (p.MatchesVehicleItem(s, vehId))
				{
					invSlot = s;
					return true;
				}
			}
			return false;
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null || r == null || !HasRemaining(r, 1)) return;
			try
			{
				byte sub = r.Unpack8();
				try
				{
					File.AppendAllText(
						System.ServerLog.LogPath("_pet_debug.log"),
						string.Format("[{0}] RECV AC15 char={1} sub={2} pkt={3}\r\n", DateTime.Now.ToString("HH:mm:ss"), p.CharID, sub, r.ToString()));
				}
				catch
				{
				}

				if (sub == 2)
				{
					// Client release pet (verified send_ac15_subs.asm L2-38: AC=15, sub=2, slot)
					if (IsInBattleOrTrade(p) || !HasRemaining(r, 1)) return;
					byte slot = r.Unpack8();
					if (slot < 1 || slot > 4) return;
					PetData pet = p.GetPet(slot);
					if (pet == null) return;
					bool hasEquip = false;
					if (pet.EquipIds != null)
					{
						for (int i = 0; i < pet.EquipIds.Length; i++)
						{
							if (pet.EquipIds[i] > 0)
							{
								hasEquip = true;
								break;
							}
						}
					}
					if (hasEquip)
					{
						SendPacket noticePkt = new SendPacket(17652);
						noticePkt.Pack8(2);
						noticePkt.Pack8(2);
						noticePkt.Pack32(p.CharID);
						byte[] noticeBytes = Big5.GetBytes("[夥伴] 請先卸下夥伴身上的裝備，再進行驅逐。");
						if (noticeBytes.Length > 0) noticePkt.PackArray(noticeBytes);
						p.Send(noticePkt);
						return;
					}
					if (p.MountedPetSlot == slot)
					{
						p.DismountPet(true);
					}
					if (p.ActivePetSlot == slot)
					{
						p.SetActivePet(0, true);
					}
					p.RemovePet(slot, true);
				}
				else if (sub == 6)
				{
					// Client rename pet (AC=15, sub=6, slot, name[Big5 <= 10 bytes])
					if (IsInBattleOrTrade(p) || !HasRemaining(r, 2)) return;
					byte slot = r.Unpack8();
					if (slot < 1 || slot > 4) return;
					PetData pet = p.GetPet(slot);
					if (pet == null || pet.NpcID == 0) return;
					string newName = r.UnpackStringN();
					if (!IsValidPetName(newName)) return;
					pet.Name = newName;
					p.SavePetsNow();
					SendPacket renamePkt = new SendPacket(17652);
					renamePkt.Pack8(15);
					renamePkt.Pack8(6);
					renamePkt.Pack8(slot);
					renamePkt.PackString(newName);
					p.Send(renamePkt);
				}
				else if (sub == 9)
				{
					// Client mount/use vehicle from inventory (SEND AC=15, sub=9, invSlot, itemId[2])
					if (IsInBattleOrTrade(p) || !HasRemaining(r, 1)) return;
					byte invSlot = r.Unpack8();
					ushort itemId = HasRemaining(r, 2) ? r.Unpack16() : (ushort)0;
					if (invSlot > 50) return;
					if (invSlot >= 1)
					{
						invSlot = ResolveAnchorInvSlot(p, invSlot);
						if (invSlot >= 1 && itemId == 0 && p.Inv != null && p.Inv[invSlot] != null)
						{
							itemId = p.Inv[invSlot].ItemID;
						}
					}
					if (itemId == 0) return;
					ushort vehId = ResolveVehicleIdSafe(itemId);
					if (vehId == 0) return;
					if (TryFindVehicleSlot(p, vehId, ref invSlot))
					{
						bool isSameActive = p.ActiveVehicleId != 0
							&& (p.ActiveVehicleId == vehId || p.MatchesVehicleItem(invSlot, p.ActiveVehicleId));
						if (isSameActive)
						{
							p.DismountVehicle(true, invSlot);
						}
						else
						{
							p.MountVehicle(vehId, true, invSlot);
						}
					}
				}
				else if (sub == 10)
				{
					// Recall / dismount vehicle
					if (IsInBattleOrTrade(p)) return;
					byte invSlot = HasRemaining(r, 1) ? r.Unpack8() : (byte)0;
					if (invSlot > 50) return;
					if (invSlot >= 1)
					{
						invSlot = ResolveAnchorInvSlot(p, invSlot);
					}
					if (p.ActiveVehicleId != 0)
					{
						p.DismountVehicle(true, invSlot);
					}
				}
				else if (sub == 11)
				{
					// Client mount pet (send15[11]: AC=15, sub=11, slot, npcId)
					if (IsInBattleOrTrade(p) || !HasRemaining(r, 1)) return;
					byte slot = r.Unpack8();
					uint npcId = HasRemaining(r, 4) ? r.Unpack32() : 0u;
					if (slot < 1 || slot > 4) return;
					PetData bySlot = p.GetPet(slot);
					if (npcId > 0 && npcId <= ushort.MaxValue && (bySlot == null || bySlot.NpcID != npcId))
					{
						for (byte s = 1; s <= 4; s++)
						{
							PetData cand = p.GetPet(s);
							if (cand != null && cand.NpcID == npcId)
							{
								slot = s;
								break;
							}
						}
					}
					PetData mountTarget = p.GetPet(slot);
					if (mountTarget != null && !mountTarget.IsDead)
					{
						p.MountPet(slot, true);
					}
				}
				else if (sub == 12)
				{
					// Client dismount pet (send15[12]: AC=15, sub=12)
					if (IsInBattleOrTrade(p)) return;
					if (p.MountedPetSlot != 0)
					{
						p.DismountPet(true);
					}
				}
				else if (sub == 14)
				{
					// Dismount vehicle (SEND AC=15, sub=14, invSlot, itemId[2])
					if (IsInBattleOrTrade(p)) return;
					byte invSlot = HasRemaining(r, 1) ? r.Unpack8() : (byte)0;
					if (invSlot > 50) return;
					if (invSlot >= 1)
					{
						invSlot = ResolveAnchorInvSlot(p, invSlot);
					}
					if (p.ActiveVehicleId != 0)
					{
						p.DismountVehicle(true, invSlot);
					}
				}
				else if (sub == 15)
				{
					// Mount vehicle by item ID or inventory slot
					if (IsInBattleOrTrade(p)) return;
					byte invSlot = 0;
					ushort itemId = 0;
					if (HasRemaining(r, 2))
					{
						itemId = r.Unpack16();
					}
					else if (HasRemaining(r, 1))
					{
						invSlot = r.Unpack8();
						if (invSlot < 1 || invSlot > 50) return;
						invSlot = ResolveAnchorInvSlot(p, invSlot);
						if (invSlot >= 1 && p.Inv != null && p.Inv[invSlot] != null)
						{
							itemId = p.Inv[invSlot].ItemID;
						}
					}
					if (itemId > 0)
					{
						ushort vehId = ResolveVehicleIdSafe(itemId);
						if (vehId > 0 && TryFindVehicleSlot(p, vehId, ref invSlot))
						{
							p.MountVehicle(vehId, true, invSlot);
						}
					}
					else if (p.ActiveVehicleId != 0)
					{
						p.DismountVehicle(true, invSlot);
					}
				}
				else
				{
					PacketTrace.Unhandled(p, r, "AC15 unhandled sub=" + sub);
				}
			}
			catch (Exception ex)
			{
				PacketTrace.Unhandled(p, r, "AC15 ProcessPkt EX: " + ex.Message);
			}
		}
	}
}
