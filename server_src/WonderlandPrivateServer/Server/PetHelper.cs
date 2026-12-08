using System;
using System.Collections.Generic;
using DataFiles;
using Game;

namespace Server
{
	public static class PetHelper
	{
		public static PetData CreateFromNpc(NpcInfo info, byte overrideLevel = 0)
		{
			if (info == null || info.NpcID == 0)
			{
				return null;
			}
			PetData pet = new PetData();
			pet.NpcID = info.NpcID;
			pet.Name = info.Name ?? "";
			pet.Level = overrideLevel > 0 ? overrideLevel : (info.Level > 0 ? info.Level : (byte)1);
			pet.Str = info.STR > 0 ? info.STR : (ushort)(pet.Level * 2 + 3);
			pet.Con = info.CON > 0 ? info.CON : (ushort)(pet.Level * 2 + 3);
			pet.Int = info.INT > 0 ? info.INT : (ushort)(pet.Level + 2);
			pet.Wis = info.WIS > 0 ? info.WIS : (ushort)(pet.Level + 2);
			pet.Agi = info.AGI > 0 ? info.AGI : (ushort)(pet.Level * 2 + 2);
			pet.Element = (info.Element >= 1 && info.Element <= 4) ? (Affinity)info.Element : Affinity.Normal;
			pet.Amity = 60;
			pet.TotalExp = PetData.ExpForLevel(pet.Level);
			pet.CurHP = pet.FullHP;
			pet.CurSP = pet.FullSP;

			pet.SkillIDs = new ushort[3];
			pet.SkillLvs = new byte[3] { 1, 1, 1 };
			if (info.SkillIDs != null)
			{
				int n = Math.Min(3, info.SkillIDs.Length);
				for (int i = 0; i < n; i++)
				{
					pet.SkillIDs[i] = info.SkillIDs[i];
				}
			}
			return pet;
		}

		public static PetData CreateByNpcId(ushort npcId, byte overrideLevel = 0)
		{
			if (!NpcDatLoader.Loaded || npcId == 0)
			{
				return null;
			}
			NpcInfo info = NpcDatLoader.Get(npcId);
			if (info == null)
			{
				return null;
			}
			return CreateFromNpc(info, overrideLevel);
		}

		public static void HydrateLoadedPets(Player p)
		{
			if (p == null || !NpcDatLoader.Loaded)
			{
				return;
			}
			List<PetData> snap = p.GetPetsSnapshot();
			for (int i = 0; i < snap.Count; i++)
			{
				PetData pet = snap[i];
				if (pet == null || pet.NpcID == 0) continue;
				NpcInfo info = NpcDatLoader.Get(pet.NpcID);
				if (info == null) continue;
				if (string.IsNullOrEmpty(pet.Name) && !string.IsNullOrEmpty(info.Name))
				{
					pet.Name = info.Name;
				}
				if (pet.SkillIDs == null || pet.SkillIDs.Length < 3)
				{
					pet.SkillIDs = new ushort[3];
				}
				if (pet.SkillLvs == null || pet.SkillLvs.Length < 3)
				{
					pet.SkillLvs = new byte[3] { 1, 1, 1 };
				}
				bool allZero = (pet.SkillIDs[0] == 0 && pet.SkillIDs[1] == 0 && pet.SkillIDs[2] == 0);
				if (allZero && info.SkillIDs != null)
				{
					int n = Math.Min(3, info.SkillIDs.Length);
					for (int j = 0; j < n; j++)
					{
						pet.SkillIDs[j] = info.SkillIDs[j];
					}
				}
			}
		}
	}
}
