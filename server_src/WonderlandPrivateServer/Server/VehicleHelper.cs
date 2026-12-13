using System;
using DataFiles;
using Game;
using Game.Code;
using Game.Maps;
using Network;

namespace Server
{
	public static class VehicleHelper
	{
		private static bool IsInBattleOrTrade(Player p)
		{
			if (p == null) return true;
			if (p.MyBattle != null) return true;
			if (p.CharID > 0 && BattleManager.IsInBattle(p.CharID)) return true;
			if (p.CharID > 0 && TradeManager.IsInTrade(p.CharID)) return true;
			return false;
		}

		public static ushort ResolveVehicleId(ushort itemId)
		{
			if (itemId == 0) return 0;
			ushort resolved = (Player.ResolveVehicleIdFunc != null) ? Player.ResolveVehicleIdFunc(itemId) : (ushort)0;
			if (resolved == 0 && TrafficDatLoader.Loaded)
			{
				resolved = TrafficDatLoader.ResolveVehicleId(itemId);
			}
			return resolved;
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

		public static bool UseVehicleItem(Player p, byte invSlot, ushort itemId)
		{
			if (p == null || p.Inv == null || itemId == 0 || invSlot > 50) return false;
			if (IsInBattleOrTrade(p)) return false;

			ushort resolved = ResolveVehicleId(itemId);
			if (resolved == 0) return false;

			byte targetSlot = (invSlot >= 1) ? ResolveAnchorInvSlot(p, invSlot) : (byte)0;
			bool hasItem = false;
			if (targetSlot >= 1 && targetSlot <= 50 && p.MatchesVehicleItem(targetSlot, resolved))
			{
				hasItem = true;
			}
			else
			{
				for (byte s = 1; s <= 50; s++)
				{
					if (p.MatchesVehicleItem(s, resolved))
					{
						targetSlot = s;
						hasItem = true;
						break;
					}
				}
			}
			if (!hasItem) return false;

			if (p.ActiveVehicleId != 0 && (p.ActiveVehicleId == resolved || p.MatchesVehicleItem(targetSlot, p.ActiveVehicleId)))
			{
				p.DismountVehicle(true, targetSlot);
				return true;
			}
			return p.MountVehicle(resolved, true, targetSlot);
		}

		public static uint ResolveMaxFuelTicks(ushort itemId)
		{
			if (itemId == 0) return 10800u;
			ItemPriceInfo info = ItemDatLoader.Loaded ? ItemDatLoader.Get(itemId) : null;
			if (info == null || info.Rank == 0)
			{
				ushort resolved = ResolveVehicleId(itemId);
				if (resolved != 0 && resolved != itemId && ItemDatLoader.Loaded)
				{
					info = ItemDatLoader.Get(resolved);
				}
			}
			int rank = (info != null && info.Rank > 0) ? (int)info.Rank : 5;
			int units = (int)Math.Round(rank * 1.3, MidpointRounding.ToEven);
			if (units < 1) units = 1;
			return (uint)(units * 1800);
		}

		public static uint ComputeFuelTicks(ushort itemId, byte damage)
		{
			if (damage > 100) damage = 100;
			uint maxFuel = ResolveMaxFuelTicks(itemId);
			return (uint)((ulong)damage * (ulong)maxFuel / 100UL);
		}

		public static SendPacket BuildDurabilityPacket(byte invSlot, uint charId, uint fuelTicks, ushort damage)
		{
			return Tools.FromFormat("bbbDDW", 15, 14, invSlot, charId, fuelTicks, damage);
		}

		public static bool IsDisposableRaft(ushort itemId)
		{
			ushort resolved = ResolveVehicleId(itemId);
			if (resolved != 0) itemId = resolved;
			return itemId == 48016 || itemId == 48010;
		}

		public static bool IsSeaMap(ushort mapId)
		{
			return mapId == 10003 || mapId == 11000 || mapId == 10000 ||
				mapId == 20000 || mapId == 30000 || mapId == 40000 ||
				mapId == 50000 || mapId == 60000;
		}

		public static WarpData ResolveSeaBreakWarp(Player p, ushort curMapId)
		{
			if (curMapId == 0 || !IsSeaMap(curMapId))
			{
				return null;
			}
			if (curMapId == 10003)
			{
				WarpData w = EveWarpLoader.GetWarp(10003, 1);
				if (w != null) return w;
				WarpData fb = new WarpData();
				fb.DstMap = 11016;
				fb.DstX_Axis = 134;
				fb.DstY_Axis = 1126;
				return fb;
			}
			if (p != null && p.PrevMap != null && p.PrevMap.DstMap != 0 && !IsSeaMap(p.PrevMap.DstMap))
			{
				return p.PrevMap;
			}
			WarpData mapW = EveWarpLoader.GetWarp(curMapId, 1);
			if (mapW != null) return mapW;
			WarpData defW = new WarpData();
			defW.DstMap = 11016;
			defW.DstX_Axis = 134;
			defW.DstY_Axis = 1126;
			return defW;
		}

		public static void OnVehicleBroken(Player p, byte invSlot, ushort vehId)
		{
			if (p == null) return;
			ushort resolvedVehId = ResolveVehicleId(vehId);
			if (resolvedVehId == 0) resolvedVehId = vehId;
			bool disposable = IsDisposableRaft(resolvedVehId);
			if (disposable && p.Inv != null && invSlot >= 1 && invSlot <= 50)
			{
				byte targetSlot = ResolveAnchorInvSlot(p, invSlot);
				if (targetSlot >= 1 && p.MatchesVehicleItem(targetSlot, resolvedVehId))
				{
					ushort removedId = p.Inv[targetSlot].ItemID;
					SendPacket toast = new SendPacket(17652);
					toast.Pack8(23);
					toast.Pack8(26);
					toast.Pack16(removedId);
					toast.Pack8(1);
					p.Send(toast);
					p.Inv.RemoveItem(targetSlot, 1, true);
				}
			}

			ushort curMapId = (p.CurMap != null) ? (ushort)p.CurMap.MapID : (ushort)0;
			WarpData dst = ResolveSeaBreakWarp(p, curMapId);
			if (dst != null)
			{
				SendChatNotice(p, disposable
					? "[載具] 木筏在海上損毀了，已將你送回附近的海岸！"
					: "[載具] 載具在海上耗盡耐久或燃料，已自動下船並保留於背包中，請使用修復扳手維修，已送回附近的岸邊！");
				if (p.CurMap is GameMap)
				{
					try
					{
						((GameMap)p.CurMap).Teleport(TeleportType.CmD, p, 0, dst);
					}
					catch
					{
					}
				}
			}
			else
			{
				SendChatNotice(p, disposable
					? "[載具] 木筏已損毀！"
					: "[載具] 載具耐久度或燃料已耗盡，已自動下船並保留於背包中，請使用修復扳手維修！");
			}
		}

		private static void SendChatNotice(Player p, string msg)
		{
			if (p == null || string.IsNullOrEmpty(msg)) return;
			try
			{
				SendPacket sp = new SendPacket(17652);
				sp.Pack8(2);
				sp.Pack8(2);
				sp.Pack32(0);
				byte[] bytes = global::System.Text.Encoding.GetEncoding(950).GetBytes(msg);
				if (bytes.Length > 0) sp.PackArray(bytes);
				p.Send(sp);
			}
			catch
			{
			}
		}
	}
}
