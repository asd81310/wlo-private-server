using System;
using Game;

namespace Network.ActionCodes
{
	public class AC06 : AC
	{
		public override int ID
		{
			get
			{
				return 6;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte b = p.Unpack8();
			if (b == 1)
			{
				Recv1(r, p);
			}
		}

		private void Recv1(Player p, RecievePacket g)
		{
			if (Server.BattleManager.IsInBattle(p.CharID))
			{
				return;
			}
			if (p.CurMap != null && g.Count >= 11)
			{
				byte b = g.Unpack8();
				ushort oldX = p.CurX;
				ushort oldY = p.CurY;
				p.CurX = g.Unpack16();
				p.CurY = g.Unpack16();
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
