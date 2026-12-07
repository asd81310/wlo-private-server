using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Game.Code;
using Game.Maps;
using Network;
using Plugin;
using RCLibrary.Core.Networking;

namespace Game
{
	public class GameMap : PluginObj, IDisposable, IMap
	{
		private readonly object mlock = new object();

		private Queue<Task> QueuedTasks = new Queue<Task>(252);

		protected List<Player> m_playerlist;

		protected List<Item> ItemsDropped;

		protected ConcurrentDictionary<uint, Tent> Tents;

		protected Dictionary<byte, WarpDest> Destinations;

		protected Dictionary<byte, WarpPortal> Portals;

		protected Queue<Player> DisconnectedQueue;

		protected Queue<KeyValuePair<DateTime, Action>> WaitingtoLogin;

		protected uint m_mapid;

		protected string m_name;

		private bool shutdown = false;

		public Action<byte, byte> onItemDropped_fromMap;

		public Func<Item, bool> onItemPickup_fromMap;

		public virtual MapType Type
		{
			get
			{
				return MapType.RegularMap;
			}
		}

		public virtual uint MapID
		{
			get
			{
				lock (mlock)
				{
					return m_mapid;
				}
			}
			set
			{
				lock (mlock)
				{
					m_mapid = value;
				}
			}
		}

		public virtual string MapName
		{
			get
			{
				return "";
			}
		}

		public GameMap()
		{
			m_playerlist = new List<Player>();
			ItemsDropped = new List<Item>(255);
			DisconnectedQueue = new Queue<Player>(50);
			WaitingtoLogin = new Queue<KeyValuePair<DateTime, Action>>(105);
			Tents = new ConcurrentDictionary<uint, Tent>();
			Destinations = new Dictionary<byte, WarpDest>();
			Portals = new Dictionary<byte, WarpPortal>();
		}

		public GameMap(PluginHost host, FileInfo src)
			: base(src)
		{
			myhost = host;
			m_playerlist = new List<Player>();
			ItemsDropped = new List<Item>(255);
			DisconnectedQueue = new Queue<Player>(50);
			WaitingtoLogin = new Queue<KeyValuePair<DateTime, Action>>(105);
			Tents = new ConcurrentDictionary<uint, Tent>();
			Destinations = new Dictionary<byte, WarpDest>();
			Portals = new Dictionary<byte, WarpPortal>();
			LoadData();
		}

		protected virtual void LoadData()
		{
			this.LogInfo("tesT");
			DebugSystem.Write("[" + Assembly.GetAssembly(GetType()).FullName + "] - Initializing Map " + MapID + " - " + MapName);
			Assembly assembly = Assembly.GetAssembly(GetType());
			foreach (Type item in from c in assembly.GetTypes()
				where c.IsClass && c.IsPublic && typeof(WarpDest).IsAssignableFrom(c)
				select c)
			{
				WarpDest warpDest = null;
				try
				{
					warpDest = Activator.CreateInstance(item) as WarpDest;
				}
				catch
				{
					DebugSystem.Write("failed to load Warp Destination " + (Activator.CreateInstance(item) as WarpDest).clickID);
				}
				if (!Destinations.ContainsKey((byte)warpDest.clickID))
				{
					Destinations.Add((byte)warpDest.clickID, warpDest);
				}
			}
			foreach (Type item2 in from c in assembly.GetTypes()
				where c.IsClass && c.IsPublic && typeof(WarpPortal).IsAssignableFrom(c)
				select c)
			{
				WarpPortal warpPortal = null;
				try
				{
					warpPortal = Activator.CreateInstance(item2) as WarpPortal;
				}
				catch
				{
					DebugSystem.Write("failed to load Warp Portal " + (Activator.CreateInstance(item2) as MapObject).CickID);
				}
				if (!Portals.ContainsKey((byte)warpPortal.CickID))
				{
					Portals.Add((byte)warpPortal.CickID, warpPortal);
				}
			}
		}

		public void Dispose()
		{
		}

		public virtual void Process(Player src, RecievePacket data)
		{
			try
			{
			}
			catch
			{
			}
			if (QueuedTasks.Count > 0)
			{
				if (QueuedTasks.Peek().IsCompleted)
				{
					DebugSystem.Write(DebugItemType.Info_Heavy, "Map {0} Task ID: {1} " + ((!QueuedTasks.Peek().IsFaulted) ? "has completed successfully" : ("has faulted with Exception " + string.Join(",", QueuedTasks.Peek().Exception.InnerExceptions))), MapID, QueuedTasks.Peek().Id);
					if (QueuedTasks.Peek().IsFaulted)
					{
						DebugSystem.Write(new ExceptionData(QueuedTasks.Peek().Exception, ExceptionSeverity.Error, "Process", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Game\\Maps\\Map.cs", 191));
					}
					QueuedTasks.Dequeue();
				}
				else if (QueuedTasks.Peek().Status == TaskStatus.Created)
				{
					QueuedTasks.Peek().Start();
				}
				else if (shutdown && QueuedTasks.Peek().Status != 0)
				{
					QueuedTasks.Enqueue(QueuedTasks.Dequeue());
				}
			}
			if (WaitingtoLogin.Count > 0 && WaitingtoLogin.Peek().Key < DateTime.Now)
			{
				WaitingtoLogin.Dequeue().Value();
			}
			while (DisconnectedQueue.Count > 0)
			{
				Player item = DisconnectedQueue.Dequeue();
				m_playerlist.Remove(item);
			}
		}

		public void onItemDrop(Player src, byte loc, byte ammt)
		{
			Task item = new Task(delegate
			{
				byte b = ammt;
				if (src.Inv[loc].ItemID > 0)
				{
					Random random = new Random();
					int num = 0;
					for (int i = 0; i < 256; i++)
					{
						if (num < b && ItemsDropped[i].ItemID == 0)
						{
							DroppedItem droppedItem = new DroppedItem();
							droppedItem.CopyFrom(src.Inv[loc]);
							droppedItem.Ammt = 1;
							droppedItem.X = src.CurX;
							droppedItem.Y = src.CurY;
							num++;
						}
						else if (num >= b)
						{
							break;
						}
					}
					onItemDropped_fromMap(loc, (byte)num);
				}
			}, TaskCreationOptions.PreferFairness);
			QueuedTasks.Enqueue(item);
		}

		public void onItemPickup(Player src, byte pos)
		{
			Task item = new Task(delegate
			{
				byte b = pos;
				if (ItemsDropped[b - 1].ItemID > 0)
				{
					Item item2 = new Item();
					item2.CopyFrom(ItemsDropped[b - 1]);
					ItemsDropped[b - 1].Clear();
					if (onItemPickup_fromMap(item2))
					{
						src.Send(Tools.FromFormat("bbwb", 23, 2, item2.ItemID, 1));
						Broadcast(Tools.FromFormat("bbwb", 23, 2, item2.ItemID, 0), "Ex", src.CharID);
					}
				}
			});
			QueuedTasks.Enqueue(item);
		}

		public virtual void Warp_In(TeleportType teletype, Player src, WarpData from = null, byte portalID = 0)
		{
			DebugSystem.Write(DebugItemType.Info_Heavy, "{0} warping into {1}", src.CharName, MapName);
			src.CurMap = this;
			src.CurX = from.DstX_Axis;
			src.CurY = from.DstY_Axis;
			if (!m_playerlist.Contains(src))
			{
				m_playerlist.Add(src);
			}
			if (teletype != TeleportType.Login)
			{
				SendAc12(src, portalID, from);
			}
			foreach (Player item in m_playerlist)
			{
				if (item != src)
				{
					if (teletype == TeleportType.Login)
					{
						Broadcast(src.ToAC3Packet(), "Ex", src.CharID);
					}
					SendPacket sendPacket = new SendPacket(17652);
					sendPacket.Pack8(5);
					sendPacket.Pack8(0);
					sendPacket.Pack32(src.CharID);
					sendPacket.PackArray(src.Worn_Equips);
					item.Send(sendPacket);
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(10);
					sendPacket.Pack8(3);
					sendPacket.Pack32(src.CharID);
					sendPacket.Pack8(byte.MaxValue);
					item.Send(sendPacket);
					if (teletype == TeleportType.Login)
					{
						sendPacket = new SendPacket(17652);
						sendPacket.Pack8(5);
						sendPacket.Pack8(8);
						sendPacket.Pack32(src.CharID);
						sendPacket.Pack8(0);
						Broadcast(sendPacket);
					}
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(7);
					sendPacket.Pack32(item.CharID);
					sendPacket.Pack16((ushort)MapID);
					sendPacket.Pack16(item.CurX);
					sendPacket.Pack16(item.CurY);
					src.Send(sendPacket);
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(5);
					sendPacket.Pack8(0);
					sendPacket.Pack32(item.CharID);
					sendPacket.PackArray(item.Worn_Equips);
					src.Send(sendPacket);
				}
			}
			SendMapInfo(src);
		}

		public virtual void Warp_Out(byte portalID, Player src, WarpData To, bool toTent = false)
		{
			src.PrevMap = new WarpData();
			src.PrevMap.DstMap = (ushort)MapID;
			src.PrevMap.DstX_Axis = src.CurX;
			src.PrevMap.DstY_Axis = src.CurY;
			SendAc12(src, portalID, To, toTent);
			m_playerlist.Remove(src);
		}

		public virtual bool Teleport(TeleportType teletype, Player sender, byte portalID = 0, WarpData warp = null)
		{
			SendPacket sendPacket = new SendPacket(17652);
			if (teletype != TeleportType.Login)
			{
				if (teletype == TeleportType.Regular || teletype == TeleportType.CmD)
				{
					sender.Send(Tools.FromFormat("bb", 20, 7));
				}
				sendPacket.Pack8(23);
				sendPacket.Pack8(32);
				sendPacket.Pack32(sender.CharID);
				sender.Send(sendPacket);
				sendPacket = new SendPacket(17652);
				sendPacket.Pack8(23);
				sendPacket.Pack8(112);
				sendPacket.Pack32(sender.CharID);
				sender.Send(sendPacket);
				sendPacket = new SendPacket(17652);
				sendPacket.Pack8(23);
				sendPacket.Pack8(132);
				sendPacket.Pack32(sender.CharID);
				sender.Send(sendPacket);
			}
			sender.Flags.Add(PlayerFlag.Warping);
			switch (teletype)
			{
			case TeleportType.Regular:
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Teleport Regular portal={1} map={2} ports={3} dsts={4}\r\n", DateTime.Now.ToString("HH:mm:ss"), portalID, MapID, (Portals == null) ? (-1) : Portals.Count, (Destinations == null) ? (-1) : Destinations.Count));
				}
				catch
				{
				}
				if (!Portals.ContainsKey(portalID))
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Teleport Regular NO portal {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), portalID));
					try
					{
						sender.Send(Tools.FromFormat("bb", 20, 8));
					}
					catch
					{
					}
					return false;
				}
				WarpDest warpDest = null;
				try
				{
					warpDest = Destinations[(byte)Portals[portalID].DstID];
				}
				catch (Exception ex)
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Teleport Regular dst EX: {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
					try
					{
						sender.Send(Tools.FromFormat("bb", 20, 8));
					}
					catch
					{
					}
					return false;
				}
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Teleport Regular portal={1} portalDst={2} targetDstID={3} targetDstMap={4} x={5} y={6}\r\n", DateTime.Now.ToString("HH:mm:ss"), portalID, Portals[portalID].DstID, warpDest.DstID, warpDest.DstID, warpDest.DstX, warpDest.DstY));
				}
				catch
				{
				}
				GameMap gameMap = myhost.gMapManager.GetMap((ushort)warpDest.DstID);
				if (Type != 0 && portalID == 1)
				{
					Warp_Out(portalID, sender, sender.PrevMap);
					if ((gameMap = myhost.gMapManager.GetMap((ushort)warpDest.DstID)) != null)
					{
						gameMap.Warp_In(teletype, sender, new WarpData
						{
							DstMap = (ushort)warpDest.DstID,
							DstX_Axis = (ushort)warpDest.DstX,
							DstY_Axis = (ushort)warpDest.DstY
						}, portalID);
					}
					break;
				}
				if (!Portals.ContainsKey(portalID))
				{
					sendPacket = new SendPacket(17652);
					sendPacket.PackArray(new byte[2] { 20, 8 });
					sender.Send(sendPacket);
					return false;
				}
				if (gameMap != null)
				{
					Warp_Out(portalID, sender, new WarpData
					{
						DstMap = (ushort)warpDest.DstID,
						DstX_Axis = (ushort)warpDest.DstX,
						DstY_Axis = (ushort)warpDest.DstY
					});
					gameMap.Warp_In(teletype, sender, new WarpData
					{
						DstMap = (ushort)warpDest.DstID,
						DstX_Axis = (ushort)warpDest.DstX,
						DstY_Axis = (ushort)warpDest.DstY
					}, portalID);
				}
				break;
			}
			case TeleportType.Tent:
				Warp_Out(portalID, sender, warp, teletype == TeleportType.Tent);
				sender.CurX = warp.DstX_Axis;
				sender.CurY = warp.DstY_Axis;
				Tents[warp.DstMap].Warp_In(TeleportType.Tent, sender, warp, 0);
				break;
			case TeleportType.CmD:
			{
				GameMap gameMap = null;
				if ((gameMap = myhost.gMapManager.GetMap(warp.DstMap)) != null)
				{
					Warp_Out(portalID, sender, warp, gameMap.Type == MapType.Tent);
					gameMap.Warp_In(teletype, sender, new WarpData
					{
						DstMap = warp.DstMap,
						DstX_Axis = warp.DstX_Axis,
						DstY_Axis = warp.DstY_Axis
					}, portalID);
					break;
				}
				sendPacket = new SendPacket(17652);
				sendPacket.PackArray(new byte[2] { 20, 8 });
				sender.Send(sendPacket);
				return false;
			}
			case TeleportType.Login:
				Warp_In(teletype, sender, new WarpData
				{
					DstMap = warp.DstMap,
					DstX_Axis = warp.DstX_Axis,
					DstY_Axis = warp.DstY_Axis
				}, 0);
				break;
			}
			return true;
		}

		public bool TryResolvePortal(byte portalID, out WarpData wd)
		{
			wd = null;
			try
			{
				if (Portals == null || !Portals.ContainsKey(portalID))
				{
					return false;
				}
				if (Destinations == null)
				{
					return false;
				}
				WarpDest warpDest = Destinations[(byte)Portals[portalID].DstID];
				if (warpDest == null)
				{
					return false;
				}
				wd = new WarpData
				{
					DstMap = (ushort)warpDest.DstID,
					DstX_Axis = (ushort)warpDest.DstX,
					DstY_Axis = (ushort)warpDest.DstY
				};
				return true;
			}
			catch
			{
				return false;
			}
		}

		protected virtual void SendMapInfo(Player t, bool login = false)
		{
			PacketBuilder packetBuilder = new PacketBuilder();
			packetBuilder.Begin(null);
			packetBuilder.Add(Tools.FromFormat("bb", 23, 138));
			SendMapObjects(packetBuilder);
			foreach (Player item in m_playerlist)
			{
				packetBuilder.Add(Tools.FromFormat("bbd", 23, 122, item.CharID));
				packetBuilder.Add(Tools.FromFormat("bbdb", 10, 3, item.CharID, 255));
				if (item.CharID != t.CharID && item.Emote != 0)
				{
					packetBuilder.Add(Tools.FromFormat("bbdb", 32, 2, item.CharID, item.Emote));
				}
				packetBuilder.Add(Tools.FromFormat("bbd", 23, 76, item.CharID));
			}
			packetBuilder.Add(Tools.FromFormat("bb", 23, 102));
			packetBuilder.Add(Tools.FromFormat("bb", 20, 8));
			t.Flags.Add(PlayerFlag.InMap);
			t.Send(new SendPacket(packetBuilder.End()));
		}

		protected virtual void SendMapObjects(PacketBuilder tmp)
		{
		}

		public void onTentOpened(Tent Tentsrc)
		{
			if (Tents.TryAdd(Tentsrc.MapID, Tentsrc))
			{
				Broadcast(Tools.FromFormat("bbdWddW", 65, 1, Tentsrc.MapID, 36002, Tentsrc.X, Tentsrc.Y, 0));
			}
		}

		public void onTentClosing(Tent tent)
		{
			if (Tents.TryRemove(tent.MapID, out tent))
			{
				Broadcast(Tools.FromFormat("bbd", 65, 4, tent.MapID));
			}
		}

		public void onEnterTent(uint ID, Player p)
		{
			WarpData warpData = new WarpData();
			warpData.DstMap = (ushort)ID;
			warpData.DstX_Axis = 460;
			warpData.DstY_Axis = 700;
			Teleport(TeleportType.Tent, p, 0, warpData);
		}

		private void SendOpenTents(Player p)
		{
			if (Tents.Count > 0)
			{
				SendPacket tmp = new SendPacket(17652);
				tmp.Pack8(65);
				tmp.Pack8(3);
				Parallel.ForEach(Tents.Values, delegate(Tent r)
				{
					tmp.Pack32(r.MapID);
					tmp.Pack16(36002);
					tmp.Pack32(r.X);
					tmp.Pack32(r.Y);
					tmp.Pack8(0);
					tmp.Pack8(0);
				});
				p.Send(tmp);
			}
		}

		public void Broadcast(SendPacket pkt)
		{
			Broadcast(pkt, "ALL");
		}

		public void Broadcast(SendPacket pkt, string parameter, params object[] To)
		{
			switch (parameter)
			{
			case "ALL":
				m_playerlist.ForEach(delegate(Player c)
				{
					c.Send(pkt);
				});
				break;
			case "Ex":
				m_playerlist.Where((Player c) => To.Count((object d) => Convert.ToUInt32(d) == c.CharID) == 0).ToList().ForEach(delegate(Player c)
				{
					c.Send(pkt);
				});
				break;
			case "To":
				m_playerlist.Where((Player c) => To.Count((object d) => Convert.ToUInt32(d) == c.CharID) > 0).ToList().ForEach(delegate(Player c)
				{
					c.Send(pkt);
				});
				break;
			}
		}

		private void SendAc12(Player target, byte portalID, WarpData To, bool toTent = false)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(12);
			sendPacket.Pack32(target.CharID);
			sendPacket.Pack16((ushort)(toTent ? 63507 : To.DstMap));
			sendPacket.Pack16(To.DstX_Axis);
			sendPacket.Pack16(To.DstY_Axis);
			sendPacket.Pack16(portalID);
			sendPacket.Pack8(0);
			if (toTent)
			{
				sendPacket.Pack16(1);
				sendPacket.Pack8(1);
				sendPacket.Pack8(1);
			}
			Broadcast(sendPacket);
		}
	}
}
