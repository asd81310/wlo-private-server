using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC15 : AC
	{
		public override int ID
		{
			get { return 15; }
		}

		public override void ProcessPkt(Player p, RecievePacket r)
		{
			if (p == null || r == null) return;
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
					if (r.GetPtr() >= r.Count) return;
					byte slot = r.Unpack8();
					if (!BattleManager.IsInBattle(p.CharID) && slot >= 1 && slot <= 4)
					{
						PetData pet = p.GetPet(slot);
						bool hasEquip = false;
						if (pet != null && pet.EquipIds != null)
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
						if (!hasEquip)
						{
							p.RemovePet(slot, true);
						}
					}
				}
				else if (sub == 9)
				{
					// Client mount/use vehicle from inventory (SEND AC=15, sub=9, invSlot, itemId[2])
					if (!BattleManager.IsInBattle(p.CharID))
					{
						byte invSlot = (r.Count >= 3) ? r.Unpack8() : (byte)0;
						ushort itemId = (r.Count >= 5) ? r.Unpack16() : (ushort)0;
						if (p.Inv != null && invSlot >= 1 && invSlot <= 50 && p.Inv[invSlot] != null)
						{
							if (p.Inv[invSlot].ItemID == 0 && p.Inv[invSlot].Parent >= 1 && p.Inv[invSlot].Parent <= 50)
							{
								invSlot = p.Inv[invSlot].Parent;
							}
							if (itemId == 0)
							{
								itemId = p.Inv[invSlot].ItemID;
							}
						}
						if (itemId > 0)
						{
							ushort vehId = DataFiles.TrafficDatLoader.ResolveVehicleId(itemId);
							if (vehId == 0 && itemId >= 48000 && itemId < 49000)
							{
								vehId = itemId;
							}
							bool hasItem = false;
							if (p.Inv != null && vehId > 0)
							{
								if (p.MatchesVehicleItem(invSlot, vehId))
								{
									hasItem = true;
								}
								else
								{
									for (byte s = 1; s <= 50; s++)
									{
										if (p.MatchesVehicleItem(s, vehId))
										{
											invSlot = s;
											hasItem = true;
											break;
										}
									}
								}
							}
							if (hasItem && vehId > 0)
							{
								if (p.ActiveVehicleId == vehId)
								{
									p.DismountVehicle(true, invSlot);
								}
								else
								{
									p.MountVehicle(vehId, true, invSlot);
								}
							}
						}
					}
				}
				else if (sub == 10)
				{
					// Recall / dismount vehicle
					if (!BattleManager.IsInBattle(p.CharID))
					{
						byte invSlot = (r.Count >= 3) ? r.Unpack8() : (byte)0;
						p.DismountVehicle(true, invSlot);
					}
				}
				else if (sub == 11)
				{
					// Client mount pet (send15[11]: AC=15, sub=11, slot, npcId)
					if (r.GetPtr() >= r.Count) return;
					byte slot = r.Unpack8();
					uint npcId = (r.GetPtr() + 4 <= r.Count) ? r.Unpack32() : 0u;
					if (!BattleManager.IsInBattle(p.CharID))
					{
						PetData bySlot = (slot >= 1 && slot <= 4) ? p.GetPet(slot) : null;
						if (npcId > 0 && (bySlot == null || bySlot.NpcID != npcId))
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
						if (slot >= 1 && slot <= 4)
						{
							PetData mountTarget = p.GetPet(slot);
							if (mountTarget != null && !mountTarget.IsDead)
							{
								p.MountPet(slot, true);
							}
						}
					}
				}
				else if (sub == 12)
				{
					// Client dismount pet (send15[12]: AC=15, sub=12)
					if (!BattleManager.IsInBattle(p.CharID))
					{
						p.DismountPet(true);
					}
				}
				else if (sub == 14)
				{
					// Dismount vehicle (SEND AC=15, sub=14, invSlot, itemId[2])
					if (!BattleManager.IsInBattle(p.CharID))
					{
						byte invSlot = (r.Count >= 3) ? r.Unpack8() : (byte)0;
						p.DismountVehicle(true, invSlot);
					}
				}
				else if (sub == 15)
				{
					// Mount vehicle by item ID or inventory slot
					if (!BattleManager.IsInBattle(p.CharID))
					{
						byte invSlot = 0;
						ushort itemId = (r.Count >= 4) ? r.Unpack16() : (ushort)0;
						if (itemId == 0 && r.Count >= 3)
						{
							invSlot = r.Unpack8();
							if (p.Inv != null && invSlot >= 1 && invSlot <= 50 && p.Inv[invSlot] != null)
							{
								if (p.Inv[invSlot].ItemID == 0 && p.Inv[invSlot].Parent >= 1 && p.Inv[invSlot].Parent <= 50)
								{
									invSlot = p.Inv[invSlot].Parent;
								}
								itemId = p.Inv[invSlot].ItemID;
							}
						}
						if (itemId > 0)
						{
							ushort vehId = DataFiles.TrafficDatLoader.ResolveVehicleId(itemId);
							if (vehId == 0 && itemId >= 48000 && itemId < 49000)
							{
								vehId = itemId;
							}
							bool hasItem = false;
							if (p.Inv != null && vehId > 0)
							{
								if (p.MatchesVehicleItem(invSlot, vehId))
								{
									hasItem = true;
								}
								else
								{
									for (byte s = 1; s <= 50; s++)
									{
										if (p.MatchesVehicleItem(s, vehId))
										{
											invSlot = s;
											hasItem = true;
											break;
										}
									}
								}
							}
							if (hasItem && vehId > 0)
							{
								p.MountVehicle(vehId, true, invSlot);
							}
						}
						else if (p.ActiveVehicleId != 0)
						{
							p.DismountVehicle(true, invSlot);
						}
					}
				}
			}
			catch
			{
			}
		}
	}
}
