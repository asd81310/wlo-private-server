using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Game;
using Game.Maps;
using Network;
using Network.ActionCodes;
using Server;

namespace Wonderland_Private_Server.ActionCodes
{
	public class AC32 : AC
	{
		public static ConcurrentDictionary<uint, DateTime> _lastDialog = new ConcurrentDictionary<uint, DateTime>();

		public override int ID
		{
			get
			{
				return 32;
			}
		}

		public override void ProcessPkt(Player r, RecievePacket p)
		{
			switch (p.Unpack8())
			{
			case 2:
				Recv2(r, p);
				break;
			case 3:
				Recv3(r, p);
				break;
			}
		}

		private void Recv2(Player p, RecievePacket r)
		{
			try
			{
				_lastDialog[p.CharID] = DateTime.Now;
				if (!QuestEventEngine.OnDialogNext(p))
				{
					p.Send(Tools.FromFormat("bb", 20, 8));
				}
				File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv2 dialog advance\r\n", DateTime.Now.ToString("HH:mm:ss")));
			}
			catch
			{
			}
		}

		private void Recv3(Player p, RecievePacket r)
		{
			try
			{
				QuestEventEngine.ClearSession(p.CharID);
				p.Send(Tools.FromFormat("bb", 32, 3));
				p.Send(Tools.FromFormat("bb", 20, 8));
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac32_debug.log"), string.Format("[{0}] Recv3 EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
				}
				catch
				{
				}
			}
		}
	}
}
