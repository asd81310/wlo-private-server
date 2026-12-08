using System;
using DataFiles;
using Game;

namespace Server
{
	public static class VehicleHelper
	{
		public static bool UseVehicleItem(Player p, byte invSlot, ushort itemId)
		{
			if (p == null || itemId == 0) return false;
			if (BattleManager.IsInBattle(p.CharID)) return false;

			ushort resolved = TrafficDatLoader.ResolveVehicleId(itemId);
			if (resolved == 0) return false;

			if (p.ActiveVehicleId == resolved)
			{
				p.DismountVehicle(true, invSlot);
				return true;
			}
			return p.MountVehicle(resolved, true, invSlot);
		}
	}
}
