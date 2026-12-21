using System;
using Game;
using Network;
using Network.ActionCodes;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC12 : AC
	{
		private static bool TryReadSub(RecievePacket p, out byte sub)
		{
			sub = 0;
			if (p == null || p.Buffer == null)
			{
				return false;
			}
			int len = p.Buffer.Length;
			int ptr = p.GetPtr();
			if (len <= 5 || p.Count <= 5 || ptr < 0 || ptr > len || ptr > p.Count)
			{
				return false;
			}
			if (ptr == 5 && ptr < len)
			{
				sub = p.Unpack8();
				return true;
			}
			if (ptr == 4)
			{
				sub = p.Buffer[5];
				p.SetPtr(6);
				return true;
			}
			if (ptr < len)
			{
				sub = p.Unpack8();
				return true;
			}
			return false;
		}

		public override int ID
		{
			get
			{
				return 12;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			if (r == null)
			{
				return;
			}
			byte sub;
			if (!TryReadSub(p, out sub))
			{
				return;
			}
			if (sub == 1)
			{
				Recv1(r, p);
				return;
			}
			PacketTrace.Unhandled(r, p, "AC12 unhandled sub");
		}

		private void Recv1(Player p, RecievePacket r)
		{
			if (p == null)
			{
				return;
			}
			try
			{
				if (p.Flags != null)
				{
					p.Flags.Remove(PlayerFlag.Warping);
					p.Flags.Add(PlayerFlag.InMap);
				}
				p.Send(Tools.FromFormat("bb", 5, 4));
				if (Server.QuestEventEngine.TryResumeAfterWarp(p))
				{
					return;
				}
				if (Server.QuestEventEngine.TryFlushPendingPreEventCutscene(p))
				{
					return;
				}
				p.Send(Tools.FromFormat("bb", 20, 8));
				p.ContinueInteraction();
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Recv1", "d:\\Wonderland-Private-Server-Develop\\Src\\Network\\ActionCodes\\AC12.cs", 40));
			}
		}
	}
}
