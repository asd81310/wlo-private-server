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

		public virtual bool HasPortal(byte portalID)
		{
			return Portals != null && Portals.ContainsKey(portalID);
		}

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
			ItemsDropped = new List<Item>(256);
			for (int i = 0; i < 256; i++) ItemsDropped.Add(new DroppedItem());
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
			ItemsDropped = new List<Item>(256);
			for (int i = 0; i < 256; i++) ItemsDropped.Add(new DroppedItem());
			DisconnectedQueue = new Queue<Player>(50);
			WaitingtoLogin = new Queue<KeyValuePair<DateTime, Action>>(105);
			Tents = new ConcurrentDictionary<uint, Tent>();
			Destinations = new Dictionary<byte, WarpDest>();
			Portals = new Dictionary<byte, WarpPortal>();
			LoadData();
		}

		public Player[] GetPlayersSnapshot()
		{
			lock (mlock)
			{
				return m_playerlist.ToArray();
			}
		}

		public void RemovePlayer(Player src)
		{
			if (src == null) return;
			lock (mlock)
			{
				m_playerlist.Remove(src);
				for (int i = m_playerlist.Count - 1; i >= 0; i--)
				{
					Player existing = m_playerlist[i];
					if (existing == null || existing.CharID == src.CharID || existing.isDisconnected())
					{
						m_playerlist.RemoveAt(i);
					}
				}
			}
			if (src.CharID > 0)
			{
				// Client RECV AC=1 sub=1 (0x006d273d): remove disconnected/logged-out player from map
				SendPacket leavePkt = new SendPacket(17652);
				leavePkt.Pack8(1);
				leavePkt.Pack8(1);
				leavePkt.Pack32(src.CharID);
				Broadcast(leavePkt, "Ex", src.CharID);
			}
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
					DebugSystem.Write("failed to load Warp Destination " + item.Name);
				}
				if (warpDest != null && !Destinations.ContainsKey((byte)warpDest.clickID))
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
					DebugSystem.Write("failed to load Warp Portal " + item2.Name);
				}
				if (warpPortal != null && !Portals.ContainsKey((byte)warpPortal.CickID))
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
				RemovePlayer(item);
			}
		}

		public void onItemDrop(Player src, byte loc, byte ammt)
		{
			if (src == null || src.Inv == null) return;
			if (loc < 1 || loc > 50 || ammt == 0) return;
			InvItem invSlot = src.Inv[loc];
			if (invSlot == null || invSlot.ItemID == 0 || invSlot.Ammt == 0) return;
			byte toDrop = Math.Min(ammt, invSlot.Ammt);
			int freeSlots = 0;
			lock (mlock)
			{
				for (int i = 0; i < ItemsDropped.Count; i++)
				{
					if (ItemsDropped[i].ItemID == 0)
					{
						freeSlots++;
						if (freeSlots >= toDrop) break;
					}
				}
			}
			if (freeSlots <= 0) return;
			byte actualReq = (byte)Math.Min((int)toDrop, freeSlots);
			InvItem removed = src.Inv.RemoveItem(loc, actualReq, true);
			if (removed == null || removed.ItemID == 0 || removed.Ammt == 0) return;
			byte removedAmt = removed.Ammt;
			int spawned = 0;
			lock (mlock)
			{
				for (int i = 0; i < ItemsDropped.Count && spawned < removedAmt; i++)
				{
					if (ItemsDropped[i].ItemID == 0)
					{
						DroppedItem droppedItem = new DroppedItem();
						droppedItem.CopyFrom(removed);
						droppedItem.Ammt = 1;
						droppedItem.X = src.CurX;
						droppedItem.Y = src.CurY;
						ItemsDropped[i] = droppedItem;
						spawned++;
					}
				}
			}
			if (spawned < removedAmt)
			{
				InvItem refund = new InvItem();
				refund.CopyFrom(removed);
				refund.Ammt = (byte)(removedAmt - spawned);
				src.Inv.AddItem(refund, 0, true);
			}
		}

		public void onItemPickup(Player src, byte pos)
		{
			if (src == null || src.Inv == null) return;
			if (pos < 1 || pos > ItemsDropped.Count) return;
			Item item2 = null;
			lock (mlock)
			{
				if (ItemsDropped[pos - 1].ItemID > 0)
				{
					item2 = new Item();
					item2.CopyFrom(ItemsDropped[pos - 1]);
					ItemsDropped[pos - 1].Clear();
				}
			}
			if (item2 != null)
			{
				if (src.Inv.onItemPickedUp_fromMap(item2))
				{
					SendPacket spSelf = new SendPacket(17652);
					spSelf.Pack8(23); spSelf.Pack8(2); spSelf.Pack16((ushort)pos); spSelf.Pack8(1);
					src.Send(spSelf);
					SendPacket spOther = new SendPacket(17652);
					spOther.Pack8(23); spOther.Pack8(2); spOther.Pack16((ushort)pos); spOther.Pack8(0);
					Broadcast(spOther, "Ex", src.CharID);
				}
				else
				{
					lock (mlock)
					{
						if (ItemsDropped[pos - 1].ItemID == 0)
						{
							ItemsDropped[pos - 1].CopyFrom(item2);
						}
					}
				}
			}
		}

		private static void SendPlayerAppearanceExtras(Player receiver, Player target)
		{
			if (receiver == null || target == null || receiver.isDisconnected()) return;
			if (target.ActiveVehicleId != 0)
			{
				SendPacket vehPkt = new SendPacket(17652);
				vehPkt.Pack8(15);
				vehPkt.Pack8(10);
				vehPkt.Pack8(target.ActiveVehicleSlot);
				vehPkt.Pack32(target.CharID);
				vehPkt.Pack16(target.ActiveVehicleId);
				receiver.Send(vehPkt);
			}
			else if (target.MountedPetSlot != 0)
			{
				PetData mp = target.GetPet(target.MountedPetSlot);
				if (mp != null && mp.NpcID > 0)
				{
					SendPacket mpPkt = target.BuildMountPetPacket(target.MountedPetSlot, mp.NpcID);
					if (mpPkt != null) receiver.Send(mpPkt);
				}
			}
			if (target.TransformNpcId != 0)
			{
				SendPacket trPkt = new SendPacket(17652);
				trPkt.Pack8(5);
				trPkt.Pack8(5);
				trPkt.Pack32(target.CharID);
				trPkt.Pack16(target.TransformNpcId);
				receiver.Send(trPkt);
			}
			if (target.ActivePetSlot != 0 && target.MountedPetSlot != target.ActivePetSlot)
			{
				PetData ap = target.GetActivePet();
				if (ap != null && ap.NpcID > 0)
				{
					receiver.Send(Network.Packets.PetPackets.Add(target.CharID, ap));
				}
			}
		}

		public virtual void Warp_In(TeleportType teletype, Player src, WarpData from = null, byte portalID = 0)
		{
			DebugSystem.Write(DebugItemType.Info_Heavy, "{0} warping into {1}", src.CharName, MapName);
			src.CurMap = this;
			if (from != null)
			{
				src.CurX = from.DstX_Axis;
				src.CurY = from.DstY_Axis;
			}
			Player[] snapshot;
			lock (mlock)
			{
				for (int i = m_playerlist.Count - 1; i >= 0; i--)
				{
					Player existing = m_playerlist[i];
					if (existing == null || existing.isDisconnected() || (existing != src && existing.CharID == src.CharID))
					{
						m_playerlist.RemoveAt(i);
					}
				}
				if (!m_playerlist.Contains(src))
				{
					m_playerlist.Add(src);
				}
				snapshot = m_playerlist.ToArray();
			}
			Broadcast(src.ToAC3Packet(), "Ex", src.CharID);
			if (teletype != TeleportType.Login && teletype != TeleportType.Tent && from != null)
			{
				SendAc12(src, portalID, from, Type == MapType.Tent, true);
			}
			SendPacket loginShow = new SendPacket(17652);
			loginShow.Pack8(5);
			loginShow.Pack8(8);
			loginShow.Pack32(src.CharID);
			loginShow.Pack8(0);
			if (teletype == TeleportType.Login)
			{
				Broadcast(loginShow);
			}
			else
			{
				Broadcast(loginShow, "Ex", src.CharID);
			}
			foreach (Player item in snapshot)
			{
				if (item != null && item != src && !item.isDisconnected())
				{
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
					src.Send(item.ToAC3Packet());
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(5);
					sendPacket.Pack8(8);
					sendPacket.Pack32(item.CharID);
					sendPacket.Pack8(0);
					src.Send(sendPacket);
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(7);
					sendPacket.Pack32(item.CharID);
					sendPacket.Pack16((ushort)(Type == MapType.Tent ? 63507u : MapID));
					sendPacket.Pack16(item.CurX);
					sendPacket.Pack16(item.CurY);
					src.Send(sendPacket);
					sendPacket = new SendPacket(17652);
					sendPacket.Pack8(5);
					sendPacket.Pack8(0);
					sendPacket.Pack32(item.CharID);
					sendPacket.PackArray(item.Worn_Equips);
					src.Send(sendPacket);
					SendPlayerAppearanceExtras(item, src);
					SendPlayerAppearanceExtras(src, item);
				}
			}
			SendMapInfo(src);
			if (src != null && src.TransformNpcId != 0)
			{
				SendPacket selfTrPkt = new SendPacket(17652);
				selfTrPkt.Pack8(5);
				selfTrPkt.Pack8(5);
				selfTrPkt.Pack32(src.CharID);
				selfTrPkt.Pack16(src.TransformNpcId);
				src.Send(selfTrPkt);
			}
			if (MapID != 10003 && src != null && src.Inv != null)
			{
				CleanupRobinsonRaft(src);
			}
		}

		private static void CleanupRobinsonRaft(Player src)
		{
			if (src == null || src.Inv == null) return;
			bool removedAny = false;
			if (src.ActiveVehicleId == 48016)
			{
				src.DismountVehicle(true, src.ActiveVehicleSlot);
			}
			for (byte s = 1; s <= 50; s++)
			{
				InvItem cell = src.Inv[s];
				if (cell != null && cell.ItemID == 48016)
				{
					SendPacket toast = new SendPacket(17652);
					toast.Pack8(23);
					toast.Pack8(26);
					toast.Pack16(48016);
					toast.Pack8(1);
					src.Send(toast);
					src.Inv.RemoveItem(s, (byte)Math.Max(1, (int)cell.Ammt), true);
					removedAny = true;
				}
			}
			if (removedAny)
			{
				SendPacket notice = new SendPacket(17652);
				notice.Pack8(2);
				notice.Pack8(2);
				notice.Pack32(0);
				notice.PackString("[載具] 抵達岸邊，魯賓遜的木筏已自動解體消失。");
				src.Send(notice);
			}
		}

		protected static void AbortTeleport(Player sender)
		{
			if (sender == null) return;
			if (sender.Flags != null)
			{
				sender.Flags.Remove(PlayerFlag.Warping);
				sender.Flags.Add(PlayerFlag.InMap);
			}
			try { sender.Send(Tools.FromFormat("bb", 20, 8)); } catch { }
			try { sender.Send(Tools.FromFormat("bb", 5, 4)); } catch { }
		}

		public virtual void Warp_Out(byte portalID, Player src, WarpData To, bool toTent = false)
		{
			if (Type != MapType.Tent && !(this is Tent))
			{
				src.PrevMap = new WarpData();
				src.PrevMap.DstMap = (ushort)MapID;
				src.PrevMap.DstX_Axis = src.CurX;
				src.PrevMap.DstY_Axis = src.CurY;
			}
			byte tentSizeLevel = 1;
			if (toTent && To != null && To.DstMap == 63507)
			{
				foreach (Tent t in Tents.Values)
				{
					if (t != null && t.Owner == src)
					{
						tentSizeLevel = t.Enlarged ? (byte)3 : (byte)1;
						t.SetPlayerFloor(src, 0);
						break;
					}
				}
			}
			SendAc12(src, portalID, To, toTent, false, 0, tentSizeLevel);
			lock (mlock)
			{
				m_playerlist.Remove(src);
			}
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
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Teleport Regular NO portal {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), portalID));
					}
					catch
					{
					}
					AbortTeleport(sender);
					return false;
				}
				WarpDest warpDest = null;
				try
				{
					warpDest = Destinations[(byte)Portals[portalID].DstID];
				}
				catch (Exception ex)
				{
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] Teleport Regular dst EX: {1}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message));
					}
					catch
					{
					}
					AbortTeleport(sender);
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
				if (gameMap == null)
				{
					AbortTeleport(sender);
					return false;
				}
				if (Type != 0 && portalID == 1)
				{
					Warp_Out(portalID, sender, sender.PrevMap);
					gameMap.Warp_In(teletype, sender, new WarpData
					{
						DstMap = (ushort)warpDest.DstID,
						DstX_Axis = (ushort)warpDest.DstX,
						DstY_Axis = (ushort)warpDest.DstY
					}, portalID);
					break;
				}
				if (!Portals.ContainsKey(portalID))
				{
					AbortTeleport(sender);
					return false;
				}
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
				break;
			}
			case TeleportType.Tent:
			{
				Tent targetTent;
				uint tentId = (warp != null && warp.DstMap != 0) ? (uint)warp.DstMap : sender.CharID;
				if (!Tents.TryGetValue(tentId, out targetTent))
				{
					AbortTeleport(sender);
					return false;
				}
				Warp_Out(portalID, sender, warp, true);
				targetTent.Warp_In(TeleportType.Tent, sender, warp, 0);
				break;
			}
			case TeleportType.CmD:
			{
				if (warp == null)
				{
					AbortTeleport(sender);
					return false;
				}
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
				AbortTeleport(sender);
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
			if (teletype != TeleportType.Login && sender != null && sender.CurMap != null && OnLeaderWarped != null)
			{
				try
				{
					OnLeaderWarped(sender, (ushort)sender.CurMap.MapID, sender.CurX, sender.CurY);
				}
				catch
				{
				}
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

		public static Action<Player, ushort, ushort, ushort> OnLeaderWarped;

		protected virtual void SendMapInfo(Player t, bool login = false)
		{
			t.Send(Tools.FromFormat("bb", 23, 138));
			PacketBuilder objBuilder = new PacketBuilder();
			objBuilder.Begin(null);
			SendMapObjects(objBuilder);
			byte[] objBytes = objBuilder.End();
			if (objBytes != null && objBytes.Length > 0)
			{
				t.Send(objBytes);
			}
			Player[] snapshot = GetPlayersSnapshot();
			foreach (Player item in snapshot)
			{
				if (item == null) continue;
				t.Send(Tools.FromFormat("bbd", 23, 122, item.CharID));
				t.Send(Tools.FromFormat("bbdb", 10, 3, item.CharID, 255));
				if (item.CharID != t.CharID && item.Emote != 0)
				{
					t.Send(Tools.FromFormat("bbdb", 32, 2, item.CharID, item.Emote));
				}
				t.Send(Tools.FromFormat("bbd", 23, 76, item.CharID));
			}
			SendOpenTents(t);
			t.Send(Tools.FromFormat("bb", 23, 102));
			t.Send(Tools.FromFormat("bb", 20, 8));
			t.Flags.Add(PlayerFlag.InMap);
		}

		protected virtual void SendMapObjects(PacketBuilder tmp)
		{
		}

		public void onTentOpened(Tent Tentsrc)
		{
			if (Tents.TryAdd(Tentsrc.MapID, Tentsrc))
			{
				ushort tentType = (Tentsrc.TentType > 0) ? Tentsrc.TentType : (ushort)36002;
				Broadcast(Tools.FromFormat("bbdWddW", 65, 1, Tentsrc.MapID, tentType, Tentsrc.X, Tentsrc.Y, 0));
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
			Tent targetTent;
			if (!Tents.TryGetValue(ID, out targetTent))
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			if (targetTent.Locked && targetTent.Owner != p)
			{
				p.Send(Tools.FromFormat("bb", 20, 8));
				return;
			}
			targetTent.SetPlayerFloor(p, 0);
			WarpData warpData = new WarpData();
			warpData.DstMap = 63507;
			warpData.DstX_Axis = 460;
			warpData.DstY_Axis = 700;
			p.Flags.Add(PlayerFlag.Warping);
			SendAc12(p, 0, warpData, true, false, 0, targetTent.Enlarged ? (byte)3 : (byte)1);
			lock (mlock)
			{
				m_playerlist.Remove(p);
			}
			targetTent.Warp_In(TeleportType.Tent, p, warpData, 0);
		}

		private void SendOpenTents(Player p)
		{
			if (Tents.Count > 0)
			{
				SendPacket tmp = new SendPacket(17652);
				tmp.Pack8(65);
				tmp.Pack8(3);
				foreach (Tent r in Tents.Values)
				{
					ushort tentType = (r.TentType > 0) ? r.TentType : (ushort)36002;
					tmp.Pack32(r.MapID);
					tmp.Pack16(tentType);
					tmp.Pack32(r.X);
					tmp.Pack32(r.Y);
					tmp.Pack8(0);
					tmp.Pack8(0);
				}
				p.Send(tmp);
			}
		}

		protected static HashSet<uint> CollectBroadcastTargetIds(object[] targets)
		{
			if (targets == null || targets.Length == 0)
			{
				return null;
			}
			HashSet<uint> ids = new HashSet<uint>();
			for (int i = 0; i < targets.Length; i++)
			{
				object item = targets[i];
				if (item == null) continue;
				Player pl = item as Player;
				if (pl != null)
				{
					ids.Add(pl.CharID);
					continue;
				}
				try
				{
					ids.Add(Convert.ToUInt32(item));
				}
				catch
				{
				}
			}
			return ids;
		}

		public virtual void Broadcast(SendPacket pkt)
		{
			Broadcast(pkt, "ALL");
		}

		public virtual void Broadcast(SendPacket pkt, string parameter, params object[] To)
		{
			if (pkt == null || string.IsNullOrEmpty(parameter)) return;
			Player[] snapshot = GetPlayersSnapshot();
			if (snapshot == null || snapshot.Length == 0) return;
			switch (parameter)
			{
			case "ALL":
				for (int i = 0; i < snapshot.Length; i++)
				{
					Player c = snapshot[i];
					if (c == null || c.isDisconnected()) continue;
					try { c.Send(pkt); } catch { }
				}
				break;
			case "Ex":
			{
				HashSet<uint> excluded = CollectBroadcastTargetIds(To);
				for (int i = 0; i < snapshot.Length; i++)
				{
					Player c = snapshot[i];
					if (c == null || c.isDisconnected()) continue;
					if (excluded != null && excluded.Contains(c.CharID)) continue;
					try { c.Send(pkt); } catch { }
				}
				break;
			}
			case "To":
			{
				HashSet<uint> targets = CollectBroadcastTargetIds(To);
				if (targets == null || targets.Count == 0) return;
				for (int i = 0; i < snapshot.Length; i++)
				{
					Player c = snapshot[i];
					if (c == null || c.isDisconnected()) continue;
					if (!targets.Contains(c.CharID)) continue;
					try { c.Send(pkt); } catch { }
				}
				break;
			}
			}
		}

		protected void SendAc12(Player target, byte portalID, WarpData To, bool toTent = false, bool excludeSelf = false, byte tentFloor = 0, byte tentSizeLevel = 1)
		{
			SendPacket sendPacket = new SendPacket(17652);
			sendPacket.Pack8(12);
			sendPacket.Pack32(target.CharID);
			sendPacket.Pack16((ushort)(toTent ? 63507 : To.DstMap));
			sendPacket.Pack16(To.DstX_Axis);
			sendPacket.Pack16(To.DstY_Axis);
			sendPacket.Pack16(portalID);
			sendPacket.Pack8(toTent ? tentFloor : (byte)0);
			if (toTent)
			{
				byte sz = (tentSizeLevel > 0) ? tentSizeLevel : (byte)1;
				sendPacket.Pack8(sz);
				sendPacket.Pack8(0);
				sendPacket.Pack8(sz);
				sendPacket.Pack8(1);
			}
			if (excludeSelf)
			{
				Broadcast(sendPacket, "Ex", target.CharID);
			}
			else
			{
				Broadcast(sendPacket);
			}
		}
	}
}
