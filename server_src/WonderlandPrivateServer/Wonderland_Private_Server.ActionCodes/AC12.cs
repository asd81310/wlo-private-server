using System;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC12 : AC
	{
		public override int ID
		{
			get
			{
				return 12;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			byte? b = p.B;
			byte valueOrDefault = b.GetValueOrDefault();
			if (b.HasValue && valueOrDefault == 1)
			{
				Recv1(r, p);
			}
		}

		private void Recv1(Player p, RecievePacket r)
		{
			try
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
				if (p.Flags.HasFlag(PlayerFlag.Warping))
				{
					p.Flags.Add(PlayerFlag.InMap);
					p.Send(Tools.FromFormat("bb", 5, 4));
				}
				p.ContinueInteraction();
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Recv1", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC12.cs", 40));
			}
		}
	}
}
