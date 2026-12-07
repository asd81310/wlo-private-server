using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using DataFiles;
using Game.Battle;
using Game.Code;
using Game.Maps;
using Network;
using Network.ActionCodes;
using RCLibrary.Core.Networking;
using log4net;

namespace Game
{
	public class Player : Character, IDisposable, INotifyPropertyChanged
	{
		private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		private readonly object mlock = new object();

		private SocketClient m_socket;

		private Thread net;

		private PlayerFlagManager m_Flags;

		private Queue<SendPacket> QueueData;

		private SendMode m_sendMode;

		private WarpData prevMap;

		private WarpData returnSpawnMap;

		private WarpData recordMap;

		private WarpData gpsMap;

		private int slot;

		private byte emote;

		private User m_useracc;

		private Inventory m_inv;

		private Inventory m_storage;

		private ClientSettings m_settings;

		private BattleScene m_battle;

		private Tent m_tent;

		public TimeSpan TimeIdle
		{
			get
			{
				return m_socket.Elapsed();
			}
		}

		public User UserAcc
		{
			get
			{
				return m_useracc;
			}
		}

		public PlayerFlagManager Flags
		{
			get
			{
				lock (mlock)
				{
					return m_Flags;
				}
			}
			set
			{
				lock (mlock)
				{
					m_Flags = value;
				}
			}
		}

		public override uint CharID
		{
			get
			{
				return (base.Slot == 1) ? UserAcc.Character1ID : UserAcc.Character2ID;
			}
			set
			{
				base.CharID = value;
			}
		}

		public ClientSettings Settings
		{
			get
			{
				return m_settings;
			}
		}

		public Inventory Inv
		{
			get
			{
				return m_inv ?? null;
			}
		}

		public Inventory Storage
		{
			get
			{
				return m_storage ?? null;
			}
		}

		public EquipManager Eqs
		{
			get
			{
				return this ?? null;
			}
		}

		public byte Emote
		{
			get
			{
				lock (mlock)
				{
					return emote;
				}
			}
			set
			{
				lock (mlock)
				{
					emote = value;
				}
			}
		}

		public Tent Tent
		{
			get
			{
				return m_tent;
			}
		}

		public BattleScene MyBattle
		{
			get
			{
				return m_battle;
			}
			set
			{
				m_battle = value;
			}
		}

		public override IMap CurMap
		{
			get
			{
				return base.CurMap;
			}
			set
			{
				if (base.CurMap != null && base.CurMap is GameMap)
				{
					prevMap = new WarpData();
					prevMap.DstMap = (ushort)base.CurMap.MapID;
					prevMap.DstX_Axis = base.CurX;
					prevMap.DstY_Axis = base.CurY;
					(base.CurMap as GameMap).onItemDropped_fromMap = null;
					(base.CurMap as GameMap).onItemPickup_fromMap = null;
				}
				base.CurMap = value;
				if (base.CurMap is GameMap)
				{
					(base.CurMap as GameMap).onItemDropped_fromMap = m_inv.onItemDropped_fromMap;
					(base.CurMap as GameMap).onItemPickup_fromMap = m_inv.onItemPickedUp_fromMap;
				}
			}
		}

		public WarpData PrevMap
		{
			get
			{
				lock (mlock)
				{
					return prevMap;
				}
			}
			set
			{
				lock (mlock)
				{
					prevMap = value;
				}
			}
		}

		public string DisplayName
		{
			get
			{
				return SockAddress() + " ID: " + UserAcc.UserID + " User: " + UserAcc.UserName + " Char: " + base.CharName;
			}
		}

		public event PlayerSocketInfo Disconnected;

		public new event PropertyChangedEventHandler PropertyChanged;

		public Player(SocketClient src, PhxItemDat itemdat)
			: base(src.SendPacket, itemdat)
		{
			m_socket = src;
			SocketClient socket = m_socket;
			socket.onConnectionLost = (Action)Delegate.Combine(socket.onConnectionLost, new Action(m_socket_onConnectionLost));
			m_socket.onPacketRecved = ProcessSocket;
			QueueData = new Queue<SendPacket>(25);
			m_inv = new Inventory(this, itemdat);
			m_storage = new Inventory(this, itemdat);
			onWearEquip = m_inv.onWearEquip;
			onEquip_Remove = m_inv.onUnEquip;
			m_tent = new Tent(this);
			m_useracc = new User();
			Flags = new PlayerFlagManager();
			m_settings = new ClientSettings();
			while (m_socket.m_IncomingPackets.Count > 0)
			{
				IPacket result;
				m_socket.m_IncomingPackets.TryDequeue(out result);
				ProcessSocket(result);
			}
		}

		~Player()
		{
		}

		public void Dispose()
		{
			m_useracc = null;
		}

		public override void Clear()
		{
			m_Flags = new PlayerFlagManager();
			m_inv.RemoveAll(true);
			QueueData = new Queue<SendPacket>(25);
			UserAcc.Clear();
			base.Clear();
		}

		public bool isDisconnected()
		{
			return m_socket.isDisconnected();
		}

		public string SockAddress()
		{
			return m_socket.SockAddress();
		}

		public string LocalPort()
		{
			return m_socket.LocalPort();
		}

		public void Send(SendPacket src)
		{
			if (src.Flags == PacketFlags.Queued || src.Flags == PacketFlags.Queue_Dc)
			{
				src.Flags -= 3;
				QueueData.Enqueue(src);
			}
			else
			{
				Send(src, src.Flags);
			}
		}

		public void Send(byte[] src)
		{
			Send(src, PacketFlags.None);
		}

		public void Send(byte[] src, PacketFlags pFlags)
		{
			SendPacket p = new SendPacket(src);
			Send(p, pFlags);
		}

		public void Send(SendPacket p, PacketFlags pFlags)
		{
			if (pFlags == PacketFlags.Queued || pFlags == PacketFlags.Queue_Dc)
			{
				p.Flags -= 3;
				QueueData.Enqueue(p);
			}
			else
			{
				p.Flags = pFlags;
				m_socket.SendPacket(p);
			}
		}

		public void ProcessSocket(IPacket g)
		{
			try
			{
				RecievePacket recievePacket = new RecievePacket(g.Buffer);
				if (!m_socket.isDisconnected())
				{
					DebugSystem.Write(DebugItemType.Network_Heavy, "Recv Data from {0} Data:{1}", SockAddress(), recievePacket.ToString());
					recievePacket.SetPtr();
					byte b = recievePacket.Unpack8();
					try
					{
						File.AppendAllText(System.ServerLog.LogPath("_ac_dispatch.log"), string.Format("[{0}] AC={1} pkt={2}\r\n", DateTime.Now.ToString("HH:mm:ss"), b, recievePacket.ToString()));
					}
					catch
					{
					}
					AC action = AC.GetAction(b);
					if (action != null)
					{
						action.ProcessPkt(this, recievePacket);
					}
					ProcessSocket(this, recievePacket);
					m_inv.ProcessSocket(recievePacket);
					if (m_settings != null)
					{
						m_settings.ProcessSocket(recievePacket);
					}
					if (m_battle != null)
					{
						m_battle.ProcessSocket(recievePacket);
					}
					if (m_tent != null)
					{
						m_tent.Process(this, recievePacket);
					}
				}
			}
			catch (Exception ex)
			{
				try
				{
					File.AppendAllText(System.ServerLog.LogPath("_ac20_debug.log"), string.Format("[{0}] ProcessSocket EX: {1}\r\n{2}\r\n", DateTime.Now.ToString("HH:mm:ss"), ex.Message, ex.StackTrace));
				}
				catch
				{
				}
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "ProcessSocket", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Game\\Player.cs", 432));
				m_socket.Disconnect();
			}
		}

		public void Disconnect()
		{
			if (!isDisconnected())
			{
				m_socket.Disconnect();
			}
		}

		public void OnBattle_Start(BattleScene battle)
		{
		}

		private void Battle_OnNewRound(List<Fighter> fighters_on_my_side, List<Fighter> fighters_on_other_side)
		{
			PacketBuilder packetBuilder = new PacketBuilder();
			packetBuilder.Begin(null);
			foreach (Fighter item in fighters_on_my_side)
			{
				packetBuilder.Add(Tools.FromFormat("bbbbbwd", 51, 1, item.GridX, item.GridY, 25, item.CurHP, 0));
				packetBuilder.Add(Tools.FromFormat("bbbbbwd", 51, 1, item.GridX, item.GridY, 26, item.CurSP, 0));
			}
			foreach (Fighter item2 in fighters_on_other_side)
			{
				packetBuilder.Add(Tools.FromFormat("bbbbbwd", 51, 1, item2.GridX, item2.GridY, 25, item2.CurHP, 0));
			}
			packetBuilder.Add(Tools.FromFormat("bb", 52, 1));
			Send(packetBuilder.End());
		}

		public bool Load_CharacterInfo(Character data)
		{
			if (data == null)
			{
				return false;
			}
			CharID = data.CharID;
			base.CharName = data.CharName;
			base.Slot = data.Slot;
			base.Head = data.Head;
			base.Body = data.Body;
			base.TotalExp = 0L;
			base.CharName = data.CharName;
			base.NickName = data.NickName;
			base.LoginMap = data.LoginMap;
			CurSP = data.CurSP;
			CurHP = data.CurHP;
			base.CurX = data.CurX;
			base.CurY = data.CurY;
			base.HairColor = data.HairColor;
			base.SkinColor = data.SkinColor;
			base.ClothingColor = data.ClothingColor;
			base.EyeColor = data.EyeColor;
			SetGold((int)data.Gold);
			base.Element = data.Element;
			base.Job = data.Job;
			base.Potential = data.Potential;
			foreach (object[] item in data.GetStatArray())
			{
				SetBaseStat(item[0], item[1]);
			}
			for (byte b = 1; b < 7; b++)
			{
				base[b].CopyFrom(data[b]);
			}
			FillHP();
			FillSP();
			return true;
		}

		public bool ContinueInteraction()
		{
			if (QueueData.Count == 1)
			{
				m_socket.SendPacket(QueueData.Dequeue());
				return false;
			}
			if (QueueData.Count > 1)
			{
				m_socket.SendPacket(QueueData.Dequeue());
				return true;
			}
			return false;
		}

		private void m_socket_onConnectionLost()
		{
			if (net != null && net.IsAlive)
			{
				net.Abort();
			}
			if (this.Disconnected != null)
			{
				this.Disconnected(this);
			}
		}

		public void onTick_Tick()
		{
			OnPropertyChanged("DisplayName");
		}

		protected new void OnPropertyChanged(string propertyName)
		{
			PropertyChangedEventHandler propertyChanged = this.PropertyChanged;
			if (propertyChanged != null)
			{
				propertyChanged(this, new PropertyChangedEventArgs(propertyName));
			}
		}

		protected new bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
		{
			if (EqualityComparer<T>.Default.Equals(field, value))
			{
				return false;
			}
			field = value;
			OnPropertyChanged(propertyName);
			return true;
		}
	}
}
