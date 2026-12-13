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
						string.Format("[{0}] RECV AC19 char={1} sub={2} pkt={3}\r\n", DateTime.Now.ToString("HH:mm:ss"), p.CharID, sub, r.ToString()));
				}
				catch
				{
				}

				if (sub == 1)
				{
					if (r.GetPtr() + 4 > r.Count) return;
					uint npcId = r.Unpack32();
					PetData pet = p.GetPetByNpcId((ushort)npcId);
					if (pet != null)
					{
						if (BattleManager.IsInBattle(p.CharID))
						{
							if (!pet.IsDead && BattleManager.OnPlayerPetSwitch(p, pet))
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
				}
				else if (sub == 2)
				{
					if (BattleManager.IsInBattle(p.CharID))
					{
						if (BattleManager.OnPlayerPetSwitch(p, null))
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
					if (r.GetPtr() >= r.Count) return;
					byte slot = r.Unpack8();
					if (slot >= 1 && slot <= 4)
					{
						PetData pet = p.GetPet(slot);
						if (BattleManager.IsInBattle(p.CharID))
						{
							if (pet != null && !pet.IsDead && BattleManager.OnPlayerPetSwitch(p, pet))
							{
								p.SetActivePet(slot, true);
							}
						}
						else if (pet != null)
						{
							p.SetActivePet(slot, true);
							if (pet.IsDead)
							{
								p.SendPetStat(pet.Slot, 25, 0, 0);
							}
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
