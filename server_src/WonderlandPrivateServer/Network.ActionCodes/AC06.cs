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
			if (g.Count > 5)
			{
				byte b = g.Unpack8();
				p.CurX = g.Unpack16();
				p.CurY = g.Unpack16();
				p.CurMap.Broadcast(Tools.FromFormat("bbdbww", 6, 1, p.CharID, b, p.CurX, p.CurY));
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
