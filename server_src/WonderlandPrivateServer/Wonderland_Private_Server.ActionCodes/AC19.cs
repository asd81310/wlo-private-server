using System;
using System.IO;
using Game;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC19 : AC
	{
		public override int ID
		{
			get { return 19; }
		}

		private static bool HasRemaining(RecievePacket r, int bytes)
		{
			if (r == null || bytes < 0) return false;
			int ptr = r.GetPtr();
			return ptr >= 0 && ptr + bytes <= r.Count;
		}

		private static bool IsInTrade(Player p)
		{
			return p == null || (p.CharID > 0 && TradeManager.IsInTrade(p.CharID));
		}

		private static bool IsInManagedBattle(Player p)
		{
			return p != null && p.CharID > 0 && BattleManager.IsInBattle(p.CharID);
		}

		private static bool IsInAnyBattle(Player p)
		{
			return p != null && (p.MyBattle != null || IsInManagedBattle(p));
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
						string.Format("[{0}] RECV AC19 char={1} sub={2} pkt={3}\r\n", DateTime.Now.ToString("HH:mm:ss"), p.CharID, sub, r.ToString()));
				}
				catch
				{
				}

				if (IsInTrade(p)) return;

				if (sub == 1)
				{
					if (!HasRemaining(r, 4)) return;
					uint npcId = r.Unpack32();
					if (npcId == 0 || npcId > ushort.MaxValue) return;
					PetData pet = p.GetPetByNpcId((ushort)npcId);
					if (pet == null || pet.Slot < 1 || pet.Slot > 4) return;
					if (IsInAnyBattle(p))
					{
						if (IsInManagedBattle(p) && !pet.IsDead && BattleManager.OnPlayerPetSwitch(p, pet))
						{
							p.SetActivePet(pet.Slot, true);
						}
					}
					else
					{
						p.SetActivePet(pet.Slot, true);
						if (pet.IsDead)
						{
							p.SendPetStat(pet.Slot, 25, 0, 0);
						}
					}
				}
				else if (sub == 2)
				{
					if (IsInAnyBattle(p))
					{
						if (IsInManagedBattle(p) && BattleManager.OnPlayerPetSwitch(p, null))
						{
							p.SetActivePet(0, true);
						}
					}
					else
					{
						p.SetActivePet(0, true);
					}
				}
				else if (sub == 4)
				{
					if (!HasRemaining(r, 1)) return;
					byte slot = r.Unpack8();
					if (slot < 1 || slot > 4) return;
					PetData pet = p.GetPet(slot);
					if (pet == null) return;
					if (IsInAnyBattle(p))
					{
						if (IsInManagedBattle(p) && !pet.IsDead && BattleManager.OnPlayerPetSwitch(p, pet))
						{
							p.SetActivePet(slot, true);
						}
					}
					else
					{
						p.SetActivePet(slot, true);
						if (pet.IsDead)
						{
							p.SendPetStat(pet.Slot, 25, 0, 0);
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
