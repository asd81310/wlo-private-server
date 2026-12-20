using System;
using Game;

namespace Network.ActionCodes
{
	public class AC06 : AC
	{
		public const ushort MaxMoveCoord = 30000;

		public override int ID
		{
			get
			{
				return 6;
			}
		}

		public static bool IsValidMoveCoord(ushort x, ushort y)
		{
			if (x == 0 && y == 0)
			{
				return false;
			}
			return x <= MaxMoveCoord && y <= MaxMoveCoord;
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null || p == null || p.Buffer == null || p.GetPtr() >= p.Buffer.Length)
			{
				return;
			}
			byte b = p.Unpack8();
			if (b == 1)
			{
				Recv1(r, p);
			}
		}

		private void Recv1(Player p, RecievePacket g)
		{
			if (p == null || g == null || g.Buffer == null || p.CurMap == null)
			{
				return;
			}
			if (Server.BattleManager.IsInBattle(p.CharID) || p.MyBattle != null)
			{
				return;
			}
			if (Server.QuestEventEngine.HasActiveSession(p.CharID))
			{
				return;
			}
			if (g.Count < 11 || g.Buffer.Length - g.GetPtr() < 5)
			{
				return;
			}
			byte b = g.Unpack8();
			ushort nextX = g.Unpack16();
			ushort nextY = g.Unpack16();
			if (!IsValidMoveCoord(nextX, nextY))
			{
				return;
			}
			ushort oldX = p.CurX;
			ushort oldY = p.CurY;
			p.CurX = nextX;
			p.CurY = nextY;
			if (p.ActiveVehicleId != 0)
			{
				p.OnVehicleMove(oldX, oldY, p.CurX, p.CurY);
			}
			Network.SendPacket move = new Network.SendPacket(17652);
			move.Pack8(6);
			move.Pack8(1);
			move.Pack32(p.CharID);
			move.Pack8(b);
			move.Pack16(p.CurX);
			move.Pack16(p.CurY);
			p.CurMap.Broadcast(move, "Ex", p.CharID);
			if (nextX != oldX || nextY != oldY)
			{
				Server.BattleManager.OnStep(p);
			}
		}

		private void Recv2(Player p, RecievePacket r)
		{
		}

		private void Recv3(Player p, RecievePacket r)
		{
		}
	}
}
