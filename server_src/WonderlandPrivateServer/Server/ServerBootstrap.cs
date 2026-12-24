using System;
using System.Collections.Generic;
using System.IO;
using DataBase;
using DataFiles;

namespace Server
{
	/// <summary>
	/// Single composition root for static game data loading and static delegate wiring,
	/// shared by both the live server (Form1) and integration/regression tests (Harness).
	/// </summary>
	public static class ServerBootstrap
	{
		public static string ResolveDataFile(string dataDir, string fileName)
		{
			if (!string.IsNullOrEmpty(dataDir))
			{
				string primary = Path.Combine(dataDir, fileName);
				if (File.Exists(primary)) return primary;

				try
				{
					string clientFallback = Path.GetFullPath(Path.Combine(dataDir, "..\\..\\client\\data\\" + fileName));
					if (File.Exists(clientFallback)) return clientFallback;
				}
				catch
				{
				}
			}
			return Path.Combine(dataDir ?? "", fileName);
		}

		public static PhxItemDat LoadStaticData(string dataDir, Action<string> log = null)
		{
			PhxItemDat itemDat = new PhxItemDat();
			if (log != null)
			{
				itemDat.onDebug = delegate(object msg) { if (msg != null) log(msg.ToString()); };
			}
			else
			{
				itemDat.onDebug = delegate(object msg) { };
			}

			string itemDatPath = ResolveDataFile(dataDir, "Item.dat");
			if (File.Exists(itemDatPath))
			{
				itemDat.LoadItemDat(itemDatPath);
			}
			else
			{
				itemDat.Load(ResolveDataFile(dataDir, "itemDat.wpdat")).Wait();
			}
			global::System.cGlobal.ItemDatManager = itemDat;
			Game.Code.Item.ItemResolver = delegate(ushort id) { return itemDat.GetItemByID(id); };
			Game.Code.Item.StackableResolver = delegate(ushort id)
			{
				bool val;
				return itemDat.TryGetStackable(id, out val) ? (bool?)val : null;
			};
			Game.Code.Item.SpecialStatusResolver = delegate(ushort id)
			{
				ItemPriceInfo info = ItemDatLoader.Get(id);
				if (info != null) return info.SpecialStatus;
				return itemDat.GetSpecialStatus(id);
			};

			string evePath = ResolveDataFile(dataDir, "eve.Emg");
			EveWarpLoader.Load(evePath);
			if (log != null) log("[Init] - Eve warp tables loaded: " + EveWarpLoader.MapCount + " maps, " + EveWarpLoader.WarpCount + " warps");

			EveEventLoader.Load(evePath);
			if (log != null) log("[Init] - Eve event tables loaded: " + EveEventLoader.MapCount + " maps");

			ItemDatLoader.Load(itemDatPath);
			if (log != null) log("[Init] - Item.dat prices loaded: " + ItemDatLoader.Count + " items");

			CompoundDatLoader.Load(ResolveDataFile(dataDir, "Compound.dat"));
			if (log != null) log("[Init] - Compound.dat loaded: " + CompoundDatLoader.Count + " rules");

			Compound2DatLoader.Load(ResolveDataFile(dataDir, "Compound2.dat"));
			if (log != null) log("[Init] - Compound2.dat loaded: " + Compound2DatLoader.Count + " recipes");

			TrafficDatLoader.Load(ResolveDataFile(dataDir, "TrafficSetting.txt"));
			if (log != null) log("[Init] - TrafficSetting loaded: " + TrafficDatLoader.Count + " vehicles");

			NpcDatLoader.Load(ResolveDataFile(dataDir, "Npc.dat"));
			if (log != null) log("[Init] - Npc.dat loaded: " + NpcDatLoader.Count + " npcs");

			SkillDatLoader.Load(ResolveDataFile(dataDir, "Skill.dat"));
			if (log != null) log("[Init] - Skill.dat loaded: " + SkillDatLoader.Count + " skills");

			MarkDatLoader.Load(ResolveDataFile(dataDir, "Mark.dat"));
			if (log != null) log("[Init] - Mark.dat loaded: " + MarkDatLoader.Count + " marks");

			int mallCount = Wonderland_Private_Server.ActionCodes.AC75.LoadCatalog(ResolveDataFile(dataDir, "mall.csv"));
			if (log != null) log("[Init] - Mall catalog loaded: " + mallCount + " items");

			SceneDataLoader.Load(ResolveDataFile(dataDir, "SceneData.Dat"));
			if (log != null) log("[Init] - SceneData.Dat loaded: " + SceneDataLoader.Count + " maps");

			int customBoxCount = MallBoxHelper.LoadCustomBoxes(ResolveDataFile(dataDir, "custom_boxes.csv"));
			if (log != null) log("[Init] - Custom boxes loaded: " + customBoxCount + " entries");

			int dailyMallCount = DailyMallManager.Initialize(dataDir, DateTime.Now);
			if (log != null) log("[Init] - Daily mall lucky bags: " + dailyMallCount + " items (pool=" + DailyMallManager.CandidatePoolCount + ")");

			return itemDat;
		}

		public static void WireDelegates(CharacterDataBase cdb)
		{
			Game.Player.OnQuestFlagChanged = MissionHelper.OnQuestFlagChanged;
			Game.Player.OnCharStatesLoaded = delegate(uint cid, Dictionary<string, string> states)
			{
				MallBoxHelper.RestoreCharStates(cid, states);
				Wonderland_Private_Server.ActionCodes.AC40.RestoreCharStates(cid, states);
			};
			Game.Player.IsInBattleChecker = BattleManager.IsInBattle;
			Game.Player.IsInTradeChecker = TradeManager.IsInTrade;
			Game.Player.SkillSlotResolver = SkillDatLoader.GetLearnedSlotIdx;
			Game.Player.OnPlayerDirty = delegate(uint cid, Game.Player pl)
			{
				CharacterDataBase target = cdb ?? global::System.cGlobal.gCharacterDataBase;
				if (target != null && cid > 0 && pl != null)
				{
					target.WritePlayer(cid, pl);
				}
			};
			Game.Player.OnFriendsDirty = delegate(uint cid, Game.Player pl)
			{
				CharacterDataBase target = cdb ?? global::System.cGlobal.gCharacterDataBase;
				if (target != null && cid > 0 && pl != null)
				{
					target.WritePlayer(cid, pl);
				}
			};
			Game.Code.Tent.OnTentDirty = delegate(uint cid, Game.Code.Tent t)
			{
				CharacterDataBase target = cdb ?? global::System.cGlobal.gCharacterDataBase;
				if (target != null && cid > 0 && t != null)
				{
					target.SaveTent(cid, t);
				}
			};
			Game.Player.OnVehicleItemUsed = delegate(Game.Player pl, byte slot, ushort iid)
			{
				VehicleHelper.UseVehicleItem(pl, slot, iid);
			};
			Game.Player.OnSpecialItemUsed = MallBoxHelper.TryOpenBox;
			Game.Player.OnSpecialItemUsedWithTarget = MallBoxHelper.TryOpenBoxWithTarget;
			Game.Player.OnVehicleBroken = delegate(Game.Player pl, byte slot, ushort vid)
			{
				VehicleHelper.OnVehicleBroken(pl, slot, vid);
			};
			Game.Player.ResolveVehicleMaxFuelTicks = VehicleHelper.ResolveMaxFuelTicks;
			Game.Player.ResolveVehicleIdFunc = TrafficDatLoader.ResolveVehicleId;
			Game.PetData.ResolveGrowthWeightsFunc = delegate(ushort npcId, out int wStr, out int wCon, out int wInt, out int wWis, out int wAgi)
			{
				wStr = 0; wCon = 0; wInt = 0; wWis = 0; wAgi = 0;
				NpcInfo info = NpcDatLoader.Get(npcId);
				if (info == null) return false;
				long sum = (long)info.STR + (long)info.CON + (long)info.INT + (long)info.WIS + (long)info.AGI;
				if (sum <= 0L) return false;
				wStr = (int)info.STR;
				wCon = (int)info.CON;
				wInt = (int)info.INT;
				wWis = (int)info.WIS;
				wAgi = (int)info.AGI;
				return true;
			};
			Game.GameMap.OnLeaderWarped = PartyManager.OnLeaderWarped;
			Game.Player.OnSkillSaved = delegate(uint cid, ushort sid, byte lv)
			{
				CharacterDataBase target = cdb ?? global::System.cGlobal.gCharacterDataBase;
				if (target != null && cid > 0)
				{
					target.SaveSkill(cid, sid, lv);
				}
			};
			Game.Player.OnSkillFullSaved = delegate(uint cid, ushort sid, byte lv, uint exp)
			{
				CharacterDataBase target = cdb ?? global::System.cGlobal.gCharacterDataBase;
				if (target != null && cid > 0)
				{
					target.SaveSkill(cid, sid, lv, exp);
				}
			};
			Game.Player.OnPetsSaved = delegate(uint cid, List<Game.PetData> pets)
			{
				CharacterDataBase target = cdb ?? global::System.cGlobal.gCharacterDataBase;
				if (target != null && cid > 0)
				{
					target.SavePets(cid, pets);
				}
			};
			Game.Player.OnPlayerTickHook = delegate(Game.Player pl, DateTime utcNow)
			{
				if (pl == null || pl.CharID == 0)
				{
					return;
				}
				FishingManager.TickPlayer(pl, utcNow);
				if (RemoteControlManager.IsRemoteActive(pl.CharID) || pl.RemoteCloakRemSec > 0)
				{
					if (pl.LastRemoteTickUtc == DateTime.MinValue || pl.LastRemoteTickUtc > utcNow)
					{
						pl.LastRemoteTickUtc = utcNow;
					}
					else
					{
						int elapsedSec = (int)(utcNow - pl.LastRemoteTickUtc).TotalSeconds;
						if (elapsedSec >= 1)
						{
							pl.LastRemoteTickUtc = pl.LastRemoteTickUtc.AddSeconds(elapsedSec);
							RemoteControlManager.TickRemote(pl, elapsedSec);
						}
					}
				}
				else
				{
					pl.LastRemoteTickUtc = utcNow;
				}
			};
		}

		public static PhxItemDat Initialize(string dataDir, CharacterDataBase cdb, GameDataBase gdb, Action<string> log = null)
		{
			PhxItemDat itemDat = LoadStaticData(dataDir, log);
			global::System.cGlobal.gCharacterDataBase = cdb;
			global::System.cGlobal.gGameDataBase = gdb;
			if (cdb != null) cdb.ItemDat = itemDat;
			if (gdb != null) gdb.ItemDat = itemDat;
			WireDelegates(cdb);
			return itemDat;
		}
	}
}
