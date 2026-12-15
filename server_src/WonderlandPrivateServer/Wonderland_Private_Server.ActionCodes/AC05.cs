using System;
using Game;
using Game.Code;
using Game.Maps;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC05 : AC
	{
		public override int ID
		{
			get { return 5; }
		}

		public static WarpData ResolveRespawnTarget(Player r, byte choice)
		{
			WarpData wd = new WarpData();
			switch (choice)
			{
			case 1:
				wd.DstMap = 11016;
				wd.DstX_Axis = 1181;
				wd.DstY_Axis = 243;
				break;
			case 2:
				if (r != null && r.RecordMap != null && r.RecordMap.DstMap != 0)
				{
					wd.DstMap = r.RecordMap.DstMap;
					wd.DstX_Axis = r.RecordMap.DstX_Axis;
					wd.DstY_Axis = r.RecordMap.DstY_Axis;
				}
				else
				{
					wd.DstMap = 12000;
					wd.DstX_Axis = 892;
					wd.DstY_Axis = 734;
				}
				break;
			case 3:
				wd.DstMap = 11094;
				wd.DstX_Axis = 1141;
				wd.DstY_Axis = 852;
				break;
			default:
				wd.DstMap = 11016;
				wd.DstX_Axis = 1181;
				wd.DstY_Axis = 243;
				break;
			}
			return wd;
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null || p.GetPtr() >= p.Buffer.Length) return;
			try
			{
				byte sub = p.Unpack8();
				switch (sub)
				{
				case 17:
					Recv17(r, p);
					break;
				default:
					PacketTrace.Unhandled(r, p, "AC05 switch has no case for this sub");
					break;
				}
			}
			catch
			{
			}
		}

		private void Recv17(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null || r.CurMap == null) return;
			if (r.IsInActiveBattle() || r.IsInActiveTrade() || (r.CharID > 0 && (BattleManager.IsInBattle(r.CharID) || TradeManager.IsInTrade(r.CharID))))
			{
				r.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}

			byte choice = 1;
			try
			{
				if (p.GetPtr() < p.Buffer.Length && p.GetPtr() < p.Count) choice = p.Unpack8();
			}
			catch
			{
				choice = 1;
			}

			WarpData wd = ResolveRespawnTarget(r, choice);
			if (r.CurMap is Tent)
			{
				GameMap dst = (cGlobal.gWorld != null) ? cGlobal.gWorld.GetMap(wd.DstMap) : null;
				if (dst == null)
				{
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
				if (r.Flags != null) r.Flags.Remove(PlayerFlag.InTent);
				r.Send(Tools.FromFormat("bb", 20, 7));
				SendTransition(r, 32);
				SendTransition(r, 112);
				SendTransition(r, 132);
				if (r.Flags != null) r.Flags.Add(PlayerFlag.Warping);
				((Tent)r.CurMap).Warp_Out(0, r, wd, false);
				dst.Warp_In(TeleportType.Regular, r, wd, 0);
				try
				{
					PartyManager.OnLeaderWarped(r, wd.DstMap, wd.DstX_Axis, wd.DstY_Axis);
				}
				catch
				{
				}
			}
			else
			{
				GameMap dst = (cGlobal.gWorld != null) ? cGlobal.gWorld.GetMap(wd.DstMap) : null;
				if (dst == null)
				{
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
				r.CurMap.Teleport(TeleportType.CmD, r, 0, wd);
				if (r.CurMap == null || r.CurMap.MapID != wd.DstMap)
				{
					r.Send(Tools.FromFormat("bb", 20, 8));
					return;
				}
			}

			AC23._lastTeleport[r.CharID] = DateTime.Now;
			try
			{
				if (cGlobal.gCharacterDataBase != null && r.CharID > 0)
				{
					cGlobal.gCharacterDataBase.UpdatePosition(r.CharID, wd.DstMap, wd.DstX_Axis, wd.DstY_Axis);
				}
			}
			catch
			{
			}
		}

		private static void SendTransition(Player target, byte sub)
		{
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(23);
			pkt.Pack8(sub);
			pkt.Pack32(target.CharID);
			target.Send(pkt);
		}
	}
}
