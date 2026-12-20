using System;
using System.Collections.Concurrent;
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
using Network.Packets;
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

		private ConcurrentQueue<SendPacket> QueueData;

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

		private readonly object _questLock = new object();
		private readonly Dictionary<ushort, int> _questFlags = new Dictionary<ushort, int>();
		private readonly HashSet<uint> _unlocks = new HashSet<uint>();

		public static Func<ushort, ushort> SkillSlotResolver;
		public static Action<uint, ushort, byte> OnSkillSaved;
		public static Action<uint, ushort, byte, uint> OnSkillFullSaved;
		public const byte MaxSkillLevel = 10;
		private readonly object _skillLock = new object();
		private readonly Dictionary<ushort, byte> _skills = new Dictionary<ushort, byte>();
		private readonly Dictionary<ushort, uint> _skillExps = new Dictionary<ushort, uint>();

		public static Action<uint, List<PetData>> OnPetsSaved;
		public static Action<uint, Player> OnPlayerDirty;
		public static Action<uint, Dictionary<string, string>> OnCharStatesLoaded;
		public static Action<Player, byte, ushort> OnVehicleItemUsed;
		public static Func<Player, byte, ushort, bool> OnSpecialItemUsed;
		public static Func<Player, byte, byte, ushort, bool> OnSpecialItemUsedWithTarget;

		public static Action<Player, byte, ushort> OnVehicleBroken;
		public static Action<uint, Player> OnFriendsDirty;
		public static Func<uint, bool> IsInBattleChecker;
		public static Func<uint, bool> IsInTradeChecker;
		private readonly object _petLock = new object();
		private readonly PetData[] _pets = new PetData[4];
		private byte _activePetSlot;
		private byte _mountedPetSlot;
		private readonly object _friendLock = new object();
		private readonly List<uint> _friends = new List<uint>();

		public ushort ActiveVehicleId { get; private set; }

		public ushort ActiveVehicleItemId { get; private set; }

		public byte ActiveVehicleSlot { get; private set; }

		public ushort TransformNpcId { get; set; }

		public static Func<ushort, ushort> ResolveVehicleIdFunc;

		private int _vehicleMoveAccum;

		public uint VehicleFuelTicks { get; private set; }

		public const uint MaxGold = 999999u;
		public const uint MaxBankGold = 9999999u;
		public const int MaxIM = 2000000000;
		public const byte MaxLevel = 199;

		private uint m_bankGold;

		public uint BankGold
		{
			get
			{
				lock (mlock)
				{
					return m_bankGold;
				}
			}
			set
			{
				lock (mlock)
				{
					m_bankGold = (value > MaxBankGold) ? MaxBankGold : value;
				}
			}
		}

		public new bool AddGold(int g)
		{
			if (g <= 0) return false;
			long next = (long)Gold + (long)g;
			if (next > (long)MaxGold) return false;
			return base.AddGold(g);
		}

		public new bool TakeGold(int g)
		{
			if (g <= 0 || (long)Gold < (long)g) return false;
			return base.TakeGold(g);
		}

		public new void SetGold(int g)
		{
			base.SetGold(g);
		}

		public bool AddBankGold(int amount)
		{
			if (amount <= 0) return false;
			lock (mlock)
			{
				long next = (long)m_bankGold + (long)amount;
				if (next > (long)MaxBankGold) return false;
				m_bankGold = (uint)next;
				return true;
			}
		}

		public bool TakeBankGold(int amount)
		{
			if (amount <= 0) return false;
			lock (mlock)
			{
				if ((long)m_bankGold < (long)amount) return false;
				m_bankGold -= (uint)amount;
				return true;
			}
		}

		public int IM
		{
			get
			{
				User acc = m_useracc;
				if (acc == null) return 0;
				int val = acc.IM;
				return (val < 0) ? 0 : val;
			}
			set
			{
				User acc = m_useracc;
				if (acc == null) return;
				if (value < 0) acc.IM = 0;
				else if (value > MaxIM) acc.IM = MaxIM;
				else acc.IM = value;
			}
		}

		public bool AddIM(int amount)
		{
			User acc = m_useracc;
			if (acc == null || amount <= 0) return false;
			lock (acc)
			{
				int cur = acc.IM;
				if (cur < 0) cur = 0;
				long next = (long)cur + (long)amount;
				if (next > (long)MaxIM) return false;
				acc.IM = (int)next;
				return true;
			}
		}

		public bool TakeIM(int amount)
		{
			User acc = m_useracc;
			if (acc == null || amount <= 0) return false;
			lock (acc)
			{
				int cur = acc.IM;
				if (cur < 0 || cur < amount) return false;
				acc.IM = cur - amount;
				return true;
			}
		}

		public bool GainExp(long amount)
		{
			if (amount <= 0L) return false;
			if (TotalExp < 0L) TotalExp = 0L;
			SyncCurExpFromTotalExp();
			if (Level >= MaxLevel) return false;

			long remaining = (TotalExp > long.MaxValue - amount) ? (long.MaxValue - TotalExp) : amount;
			if (remaining <= 0L) return false;

			byte beforeLv = Level;
			long beforeExp = TotalExp;
			while (remaining > 0L && Level < MaxLevel)
			{
				int chunk = (remaining > (long)int.MaxValue) ? int.MaxValue : (int)remaining;
				long expBeforeChunk = TotalExp;
				CurExp = chunk;
				long consumed = TotalExp - expBeforeChunk;
				if (consumed <= 0L) break;
				remaining -= consumed;
			}
			if (CurHP < 0) CurHP = 0;
			if (CurHP > FullHP) CurHP = FullHP;
			if (CurSP < 0) CurSP = 0;
			if (CurSP > FullSP) CurSP = FullSP;
			return (Level > beforeLv) || (TotalExp > beforeExp);
		}

		public void GainExpAndSync(long exp)
		{
			if (exp <= 0L) return;
			GainExp(exp);
			Send8_1(true);
		}

		public double ExpBoostMultiplier { get; set; }
		public DateTime ExpBoostUntil { get; set; }

		public double GetActiveExpMultiplier()
		{
			if (ExpBoostMultiplier > 1.0 && DateTime.Now < ExpBoostUntil)
			{
				return ExpBoostMultiplier;
			}
			return 1.0;
		}

		public DateTime PeaceRamenUntilUtc { get; set; }

		public bool IsPeaceRamenActive()
		{
			return PeaceRamenUntilUtc > DateTime.UtcNow;
		}

		public ushort SavedWarpMapId { get; set; }
		public ushort SavedWarpX { get; set; }
		public ushort SavedWarpY { get; set; }

		private int _remoteRemainingSec = 3600;
		public int RemoteRemainingSec
		{
			get { return _remoteRemainingSec; }
			set { _remoteRemainingSec = value; }
		}
		public int RemoteCloakRemSec { get; set; }
		public DateTime LastRemoteTickUtc { get; set; }
		public bool ExpStopwatchActive { get; set; }
		public long ExpStopwatchGained { get; set; }
		public DateTime ExpStopwatchStartUtc { get; set; }
		public bool IsFishing { get; set; }

		public TimeSpan TimeIdle
		{
			get
			{
				return (m_socket != null) ? m_socket.Elapsed() : TimeSpan.Zero;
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
				User acc = UserAcc;
				if (acc == null) return base.CharID;
				if (base.Slot == 1) return acc.Character1ID;
				if (base.Slot == 2) return acc.Character2ID;
				return 0u;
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

		private bool _isSitting;
		private ushort _sitX;
		private ushort _sitY;
		public const ushort ComfortSaddleItemId = 25214;
		private DateTime _lastSitRegenUtc;
		private DateTime _lastComfortSaddleRegenUtc;

		public bool IsSitting
		{
			get { return _isSitting; }
			set { SetSitting(value); }
		}

		public bool IsInActiveBattle()
		{
			return MyBattle != null || (CharID > 0 && IsInBattleChecker != null && IsInBattleChecker(CharID));
		}

		public bool IsInActiveTrade()
		{
			return CharID > 0 && IsInTradeChecker != null && IsInTradeChecker(CharID);
		}

		public void SetSitting(bool sitting)
		{
			if (sitting && !IsInActiveBattle() && ActiveVehicleId == 0)
			{
				_isSitting = true;
				_sitX = CurX;
				_sitY = CurY;
				_lastSitRegenUtc = DateTime.UtcNow;
			}
			else
			{
				_isSitting = false;
			}
		}

		public bool TickSittingRegen(DateTime utcNow)
		{
			if (!_isSitting)
			{
				return false;
			}
			if (CurX != _sitX || CurY != _sitY || IsInActiveBattle() || ActiveVehicleId != 0)
			{
				_isSitting = false;
				return false;
			}
			if ((utcNow - _lastSitRegenUtc).TotalSeconds < 5.0)
			{
				return false;
			}
			_lastSitRegenUtc = utcNow;
			if (CurHP < FullHP || CurSP < FullSP)
			{
				int addHp = Math.Max(1, (int)((long)FullHP * 5L / 100L));
				int addSp = Math.Max(1, (int)((long)FullSP * 5L / 100L));
				if (CurHP < FullHP)
				{
					long nextHp = (long)CurHP + (long)addHp;
					CurHP = (nextHp > (long)FullHP) ? FullHP : (int)nextHp;
				}
				if (CurSP < FullSP)
				{
					long nextSp = (long)CurSP + (long)addSp;
					CurSP = (nextSp > (long)FullSP) ? FullSP : (int)nextSp;
				}
				Send8_1(false);
				return true;
			}
			return false;
		}

		public bool TickComfortSaddleRegen(DateTime utcNow)
		{
			if (IsInActiveBattle() || ActiveVehicleId != 0)
			{
				return false;
			}
			byte mountedSlot = MountedPetSlot;
			if (mountedSlot < 1 || mountedSlot > 4)
			{
				return false;
			}
			PetData pet = GetPet(mountedSlot);
			if (pet == null || pet.EquipIds == null)
			{
				return false;
			}
			bool hasComfortSaddle = false;
			for (int i = 0; i < pet.EquipIds.Length; i++)
			{
				if (pet.EquipIds[i] == ComfortSaddleItemId)
				{
					if (pet.EquipDamages == null || i >= pet.EquipDamages.Length || pet.EquipDamages[i] < 100)
					{
						hasComfortSaddle = true;
						break;
					}
				}
			}
			if (!hasComfortSaddle)
			{
				return false;
			}
			if ((utcNow - _lastComfortSaddleRegenUtc).TotalSeconds < 3.0)
			{
				return false;
			}
			_lastComfortSaddleRegenUtc = utcNow;
			bool playerChanged = false;
			if (CurHP < FullHP || CurSP < FullSP)
			{
				int addHp = Math.Max(1, (int)((long)FullHP * 5L / 100L));
				int addSp = Math.Max(1, (int)((long)FullSP * 5L / 100L));
				if (CurHP < FullHP)
				{
					long nextHp = (long)CurHP + (long)addHp;
					CurHP = (nextHp > (long)FullHP) ? FullHP : (int)nextHp;
					playerChanged = true;
				}
				if (CurSP < FullSP)
				{
					long nextSp = (long)CurSP + (long)addSp;
					CurSP = (nextSp > (long)FullSP) ? FullSP : (int)nextSp;
					playerChanged = true;
				}
				if (playerChanged)
				{
					Send8_1(false);
				}
			}
			bool petChanged = false;
			int petFullHp = pet.FullHP;
			int petFullSp = pet.FullSP;
			if (pet.CurHP < petFullHp || pet.CurSP < petFullSp)
			{
				int addPetHp = Math.Max(1, (int)((long)petFullHp * 5L / 100L));
				int addPetSp = Math.Max(1, (int)((long)petFullSp * 5L / 100L));
				if (pet.CurHP < petFullHp)
				{
					long nextPetHp = (long)pet.CurHP + (long)addPetHp;
					pet.CurHP = (nextPetHp > (long)petFullHp) ? petFullHp : (int)nextPetHp;
					petChanged = true;
				}
				if (pet.CurSP < petFullSp)
				{
					long nextPetSp = (long)pet.CurSP + (long)addPetSp;
					pet.CurSP = (nextPetSp > (long)petFullSp) ? petFullSp : (int)nextPetSp;
					petChanged = true;
				}
				if (petChanged)
				{
					SendPetAllStats(pet);
				}
			}
			return playerChanged || petChanged;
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
				if (value != null)
				{
					SetSitting(false);
				}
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
				IMap prev = base.CurMap;
				if (prev != null && prev is GameMap && !(prev is Game.Code.Tent))
				{
					lock (mlock)
					{
						prevMap = new WarpData();
						prevMap.DstMap = (ushort)prev.MapID;
						prevMap.DstX_Axis = base.CurX;
						prevMap.DstY_Axis = base.CurY;
					}
				}
				SetSitting(false);
				base.CurMap = value;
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

		public WarpData RecordMap
		{
			get
			{
				lock (mlock)
				{
					return recordMap;
				}
			}
			set
			{
				lock (mlock)
				{
					recordMap = value;
				}
			}
		}

		public void SetRecordPoint(ushort mapId, ushort x, ushort y)
		{
			if (mapId == 0)
			{
				RecordMap = null;
				return;
			}
			WarpData wd = new WarpData();
			wd.DstMap = mapId;
			wd.DstX_Axis = x;
			wd.DstY_Axis = y;
			RecordMap = wd;
		}

		public string DisplayName
		{
			get
			{
				User acc = UserAcc;
				uint uid = (acc != null) ? acc.UserID : 0u;
				string uname = (acc != null && acc.UserName != null) ? acc.UserName : "";
				string cname = (base.CharName != null) ? base.CharName : "";
				return SockAddress() + " ID: " + uid + " User: " + uname + " Char: " + cname;
			}
		}

		public event PlayerSocketInfo Disconnected;

		public new event PropertyChangedEventHandler PropertyChanged;

		public Player(SocketClient src, PhxItemDat itemdat)
			: base((src != null) ? new Action<IPacket>(src.SendPacket) : null, itemdat)
		{
			m_socket = src;
			if (m_socket != null)
			{
				m_socket.onConnectionLost = (Action)Delegate.Combine(m_socket.onConnectionLost, new Action(m_socket_onConnectionLost));
				m_socket.onPacketRecved = ProcessSocket;
			}
			QueueData = new ConcurrentQueue<SendPacket>();
			m_inv = new Inventory(this, itemdat);
			m_storage = new Inventory(this, itemdat);
			onWearEquip = m_inv.onWearEquip;
			onEquip_Remove = m_inv.onUnEquip;
			m_tent = new Tent(this);
			m_useracc = new User();
			Flags = new PlayerFlagManager();
			m_settings = new ClientSettings();
			if (m_socket != null && m_socket.m_IncomingPackets != null)
			{
				IPacket result;
				while (m_socket.m_IncomingPackets.TryDequeue(out result))
				{
					if (result != null)
					{
						ProcessSocket(result);
					}
				}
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
			if (m_inv != null) m_inv.RemoveAll(true);
			if (m_storage != null) m_storage.RemoveAll(true);
			if (m_tent != null) m_tent.ResetToDefaults();
			lock (_questLock)
			{
				_questFlags.Clear();
				_unlocks.Clear();
			}
			lock (_skillLock)
			{
				_skills.Clear();
				_skillExps.Clear();
			}
			lock (_petLock)
			{
				for (int i = 0; i < _pets.Length; i++)
				{
					_pets[i] = null;
				}
				_activePetSlot = 0;
				_mountedPetSlot = 0;
			}
			lock (_friendLock)
			{
				_friends.Clear();
			}
			PrevMap = null;
			RecordMap = null;
			ActiveVehicleId = 0;
			ActiveVehicleItemId = 0;
			ActiveVehicleSlot = 0;
			TransformNpcId = 0;
			_vehicleMoveAccum = 0;
			VehicleFuelTicks = 0u;
			BankGold = 0u;
			ExpBoostMultiplier = 0.0;
			ExpBoostUntil = DateTime.MinValue;
			PeaceRamenUntilUtc = DateTime.MinValue;
			SavedWarpMapId = 0;
			SavedWarpX = 0;
			SavedWarpY = 0;
			RemoteRemainingSec = 3600;
			RemoteCloakRemSec = 0;
			LastRemoteTickUtc = DateTime.MinValue;
			ExpStopwatchActive = false;
			ExpStopwatchGained = 0L;
			ExpStopwatchStartUtc = DateTime.MinValue;
			IsFishing = false;
			QueueData = new ConcurrentQueue<SendPacket>();
			if (UserAcc != null) UserAcc.Clear();
			base.Clear();
		}

		public bool HasQuestFlag(ushort flagId)
		{
			lock (_questLock)
			{
				int val;
				return _questFlags.TryGetValue(flagId, out val) && val != 0;
			}
		}

		public int GetQuestFlag(ushort flagId)
		{
			lock (_questLock)
			{
				int val;
				return _questFlags.TryGetValue(flagId, out val) ? val : 0;
			}
		}

		public static Action<Player, ushort, int, int> OnQuestFlagChanged;
		public static Action<Player, DateTime> OnPlayerTickHook;

		public void SetQuestFlag(ushort flagId, int val)
		{
			int oldVal = 0;
			lock (_questLock)
			{
				_questFlags.TryGetValue(flagId, out oldVal);
				if (val == 0)
				{
					_questFlags.Remove(flagId);
				}
				else
				{
					_questFlags[flagId] = val;
				}
			}
			if (oldVal != val && OnQuestFlagChanged != null)
			{
				try
				{
					OnQuestFlagChanged(this, flagId, oldVal, val);
				}
				catch
				{
				}
			}
		}

		public List<KeyValuePair<ushort, int>> GetQuestFlagsSnapshot()
		{
			lock (_questLock)
			{
				return new List<KeyValuePair<ushort, int>>(_questFlags);
			}
		}

		public void LoadQuestFlags(IEnumerable<KeyValuePair<ushort, int>> flags)
		{
			lock (_questLock)
			{
				_questFlags.Clear();
				if (flags == null) return;
				foreach (KeyValuePair<ushort, int> kv in flags)
				{
					if (kv.Value != 0)
					{
						_questFlags[kv.Key] = kv.Value;
					}
				}
			}
		}

		public bool HasUnlock(ushort mapId, ushort clickId)
		{
			uint key = ((uint)mapId << 16) | clickId;
			lock (_questLock)
			{
				return _unlocks.Contains(key);
			}
		}

		public void AddUnlock(ushort mapId, ushort clickId)
		{
			uint key = ((uint)mapId << 16) | clickId;
			lock (_questLock)
			{
				_unlocks.Add(key);
			}
		}

		public List<KeyValuePair<ushort, ushort>> GetUnlocksSnapshot()
		{
			lock (_questLock)
			{
				List<KeyValuePair<ushort, ushort>> list = new List<KeyValuePair<ushort, ushort>>(_unlocks.Count);
				foreach (uint key in _unlocks)
				{
					list.Add(new KeyValuePair<ushort, ushort>((ushort)(key >> 16), (ushort)(key & 0xFFFF)));
				}
				return list;
			}
		}

		public void LoadUnlocks(IEnumerable<KeyValuePair<ushort, ushort>> unlocks)
		{
			lock (_questLock)
			{
				_unlocks.Clear();
				if (unlocks == null) return;
				foreach (KeyValuePair<ushort, ushort> kv in unlocks)
				{
					_unlocks.Add(((uint)kv.Key << 16) | kv.Value);
				}
			}
		}

		public int SkillCount
		{
			get
			{
				lock (_skillLock)
				{
					return _skills.Count;
				}
			}
		}

		public void SetTransformNpc(ushort npcId, bool broadcast = true)
		{
			TransformNpcId = npcId;
			SendPacket pkt = new SendPacket(17652);
			pkt.Pack8(5);
			pkt.Pack8(5);
			pkt.Pack32(CharID);
			pkt.Pack16(npcId);
			Send(pkt);
			if (broadcast && CurMap != null)
			{
				CurMap.Broadcast(pkt, "Ex", CharID);
			}
		}

		public bool HasSkill(ushort skillId)
		{
			if (skillId == 0) return false;
			lock (_skillLock)
			{
				byte lv;
				return _skills.TryGetValue(skillId, out lv) && lv > 0;
			}
		}

		public byte GetSkillLevel(ushort skillId)
		{
			if (skillId == 0) return 0;
			lock (_skillLock)
			{
				byte lv;
				return _skills.TryGetValue(skillId, out lv) ? lv : (byte)0;
			}
		}

		public bool AddSkill(ushort skillId, byte level = 1, bool notifyClient = false)
		{
			if (skillId == 0) return false;
			if (HasSkill(skillId)) return false;
			return LearnSkill(skillId, level, notifyClient);
		}

		public static Action<Player, RebornJob, bool> OnRebornCompleted;

		public bool LearnSkill(ushort skillId, byte level = 1, bool notifyClient = false)
		{
			if (skillId == 0) return false;
			if (level == 0) level = 1;
			return SetSkill(skillId, level, notifyClient);
		}

		public uint GetSkillExp(ushort skillId)
		{
			if (skillId == 0) return 0u;
			lock (_skillLock)
			{
				uint exp;
				return _skillExps.TryGetValue(skillId, out exp) ? exp : 0u;
			}
		}

		public bool SetSkill(ushort skillId, byte level, bool notifyClient = false)
		{
			if (skillId == 0) return false;
			if (level == 0) level = 1;
			uint curExp = 0u;
			lock (_skillLock)
			{
				_skills[skillId] = level;
				if (!_skillExps.TryGetValue(skillId, out curExp))
				{
					_skillExps[skillId] = 0u;
					curExp = 0u;
				}
			}
			PersistSkill(skillId, level, curExp);
			if (notifyClient)
			{
				Send(Tools.FromFormat("bbbbdd", 8, 1, 110, 1, (int)level, (int)skillId));
			}
			return true;
		}

		private void PersistSkill(ushort skillId, byte level, uint exp)
		{
			if (CharID == 0) return;
			Action<uint, ushort, byte, uint> full = OnSkillFullSaved;
			if (full != null)
			{
				try { full(CharID, skillId, level, exp); } catch { }
				return;
			}
			Action<uint, ushort, byte> saved = OnSkillSaved;
			if (saved != null)
			{
				try { saved(CharID, skillId, level); } catch { }
			}
		}

		public bool AddSkillExp(ushort skillId, uint gain, Func<byte, uint> cumulativeExpForLevel, Func<ushort, byte> maxLevelResolver, Func<ushort, ushort> upgradeResolver, out ushort unlockedUpgradeId)
		{
			unlockedUpgradeId = 0;
			if (skillId == 0 || gain == 0) return false;
			byte maxLv = (maxLevelResolver != null) ? maxLevelResolver(skillId) : MaxSkillLevel;
			if (maxLv == 0) return false;
			byte oldLv;
			byte curLv;
			uint exp;
			lock (_skillLock)
			{
				if (!_skills.TryGetValue(skillId, out oldLv) || oldLv == 0)
				{
					return false;
				}
				curLv = oldLv;
				_skillExps.TryGetValue(skillId, out exp);
				if (curLv >= maxLv)
				{
					curLv = maxLv;
				}
				else
				{
					uint baseFloor = (cumulativeExpForLevel != null) ? cumulativeExpForLevel(curLv) : 0u;
					if (exp < baseFloor)
					{
						exp = baseFloor;
					}
					ulong sumExp = (ulong)exp + (ulong)gain;
					exp = (sumExp > (ulong)uint.MaxValue) ? uint.MaxValue : (uint)sumExp;
					while (curLv < maxLv)
					{
						uint nextReq = (cumulativeExpForLevel != null) ? cumulativeExpForLevel((byte)(curLv + 1)) : (uint)((ulong)curLv * 100UL);
						if (nextReq == 0u || exp < nextReq) break;
						curLv++;
					}
					if (curLv >= maxLv)
					{
						curLv = maxLv;
						uint capExp = (cumulativeExpForLevel != null) ? cumulativeExpForLevel(maxLv) : exp;
						if (exp > capExp) exp = capExp;
					}
					_skills[skillId] = curLv;
					_skillExps[skillId] = exp;
				}
			}

			if (oldLv >= maxLv)
			{
				if (upgradeResolver != null)
				{
					ushort nextAtCap = upgradeResolver(skillId);
					if (nextAtCap > 0 && !HasSkill(nextAtCap))
					{
						SetSkill(nextAtCap, 1, true);
						unlockedUpgradeId = nextAtCap;
						return true;
					}
				}
				return false;
			}

			PersistSkill(skillId, curLv, exp);
			if (curLv > oldLv)
			{
				Send(Tools.FromFormat("bbbbdd", 8, 1, 110, 1, (int)curLv, (int)skillId));
			}
			Send(Tools.FromFormat("bbbbdd", 8, 1, 111, 1, (int)exp, (int)skillId));

			if (curLv >= maxLv && upgradeResolver != null)
			{
				ushort nextId = upgradeResolver(skillId);
				if (nextId > 0 && !HasSkill(nextId))
				{
					SetSkill(nextId, 1, true);
					unlockedUpgradeId = nextId;
				}
			}
			return true;
		}

		public Dictionary<ushort, byte> GetSkillsSnapshot()
		{
			lock (_skillLock)
			{
				return new Dictionary<ushort, byte>(_skills);
			}
		}

		public void LoadSkills(Dictionary<ushort, byte> loaded)
		{
			lock (_skillLock)
			{
				_skills.Clear();
				if (loaded == null) return;
				foreach (KeyValuePair<ushort, byte> kv in loaded)
				{
					if (kv.Key != 0 && kv.Value > 0)
					{
						_skills[kv.Key] = kv.Value;
					}
				}
			}
		}

		public void LoadSkillExps(Dictionary<ushort, uint> loaded)
		{
			lock (_skillLock)
			{
				_skillExps.Clear();
				if (loaded == null) return;
				foreach (KeyValuePair<ushort, uint> kv in loaded)
				{
					if (kv.Key != 0)
					{
						_skillExps[kv.Key] = kv.Value;
					}
				}
			}
		}

		protected override uint GetSend53SkillExp(ushort slotIdx)
		{
			Func<ushort, ushort> resolver = SkillSlotResolver;
			if (resolver == null || slotIdx == 0) return 0u;
			lock (_skillLock)
			{
				foreach (KeyValuePair<ushort, uint> kv in _skillExps)
				{
					if (resolver(kv.Key) == slotIdx)
					{
						return kv.Value;
					}
				}
			}
			return 0u;
		}

		protected override List<KeyValuePair<ushort, byte>> GetSend53Skills()
		{
			List<KeyValuePair<ushort, byte>> entries = new List<KeyValuePair<ushort, byte>>();
			Func<ushort, ushort> resolver = SkillSlotResolver;
			if (resolver == null) return entries;
			Dictionary<ushort, byte> snap = GetSkillsSnapshot();
			foreach (KeyValuePair<ushort, byte> kv in snap)
			{
				if (kv.Value == 0) continue;
				ushort slotIdx = resolver(kv.Key);
				if (slotIdx > 0)
				{
					entries.Add(new KeyValuePair<ushort, byte>(slotIdx, kv.Value));
				}
			}
			return entries;
		}

		public int PetCount
		{
			get
			{
				lock (_petLock)
				{
					int cnt = 0;
					for (int i = 0; i < _pets.Length; i++)
					{
						if (_pets[i] != null) cnt++;
					}
					return cnt;
				}
			}
		}

		public int FreePetSlots
		{
			get { return 4 - PetCount; }
		}

		public byte ActivePetSlot
		{
			get
			{
				lock (_petLock)
				{
					return _activePetSlot;
				}
			}
		}

		public byte MountedPetSlot
		{
			get
			{
				lock (_petLock)
				{
					return _mountedPetSlot;
				}
			}
		}

		public bool HasPet(ushort npcId)
		{
			if (npcId == 0) return false;
			lock (_petLock)
			{
				for (int i = 0; i < _pets.Length; i++)
				{
					if (_pets[i] != null && _pets[i].NpcID == npcId) return true;
				}
				return false;
			}
		}

		public PetData GetPet(byte slot)
		{
			if (slot < 1 || slot > 4) return null;
			lock (_petLock)
			{
				return _pets[slot - 1];
			}
		}

		public PetData GetPetByNpcId(ushort npcId)
		{
			if (npcId == 0) return null;
			lock (_petLock)
			{
				for (int i = 0; i < _pets.Length; i++)
				{
					if (_pets[i] != null && _pets[i].NpcID == npcId) return _pets[i];
				}
				return null;
			}
		}

		public PetData GetActivePet()
		{
			lock (_petLock)
			{
				if (_activePetSlot >= 1 && _activePetSlot <= 4)
				{
					return _pets[_activePetSlot - 1];
				}
				return null;
			}
		}

		public List<PetData> GetPetsSnapshot()
		{
			lock (_petLock)
			{
				List<PetData> list = new List<PetData>(4);
				for (int i = 0; i < _pets.Length; i++)
				{
					if (_pets[i] != null)
					{
						list.Add(_pets[i]);
					}
				}
				return list;
			}
		}

		public void LoadPets(IEnumerable<PetData> pets)
		{
			bool slotChanged = false;
			lock (_petLock)
			{
				for (int i = 0; i < _pets.Length; i++)
				{
					_pets[i] = null;
				}
				_activePetSlot = 0;
				_mountedPetSlot = 0;
				if (pets == null) return;

				// Collect valid pets and stably sort by original Slot ascending (1..4 first, 0/out-of-range last)
				// so login compaction into 1..N matches client RECV AC 15,1 (RE_00815228) insertion order.
				List<PetData> ordered = new List<PetData>(4);
				foreach (PetData pet in pets)
				{
					if (pet == null || pet.NpcID == 0) continue;
					ordered.Add(pet);
				}
				for (int i = 1; i < ordered.Count; i++)
				{
					PetData key = ordered[i];
					int keyRank = (key.Slot >= 1 && key.Slot <= 4) ? (int)key.Slot : 255;
					int j = i - 1;
					while (j >= 0)
					{
						int jRank = (ordered[j].Slot >= 1 && ordered[j].Slot <= 4) ? (int)ordered[j].Slot : 255;
						if (jRank <= keyRank) break;
						ordered[j + 1] = ordered[j];
						j--;
					}
					ordered[j + 1] = key;
				}

				byte nextSlot = 1;
				for (int i = 0; i < ordered.Count; i++)
				{
					PetData pet = ordered[i];
					if (nextSlot > 4) break;
					byte s = nextSlot++;
					if (pet.Slot != s)
					{
						slotChanged = true;
					}
					pet.Slot = s;
					pet.EnsureArrays();
					if (pet.Level == 0) pet.Level = 1;
					if (pet.Level > PetData.MaxLevel) pet.Level = PetData.MaxLevel;
					pet.ClampAmity();
					if (pet.TotalExp < 0L) pet.TotalExp = 0L;
					// Do not upper-clamp CurHP/CurSP here: LoadPets runs before PetHelper.HydrateLoadedPets
					// recalculates EquipMaxHP/EquipMaxSP, so clamping against unequipped RawHP/RawSP would
					// chop equipped pets' HP/SP on every login. HydrateLoadedPets clamps after RecalcEquipBonuses.
					if (pet.CurHP <= 0) pet.CurHP = Math.Max(1, pet.FullHP / 4);
					if (pet.CurSP < 0) pet.CurSP = 0;
					_pets[s - 1] = pet;
					if (pet.IsActive && _activePetSlot == 0)
					{
						_activePetSlot = s;
					}
					else
					{
						pet.IsActive = (s == _activePetSlot);
					}
				}
			}
			if (slotChanged)
			{
				SavePetsNow();
			}
		}

		public bool CompactPetSlotsForLogin()
		{
			bool changed = false;
			lock (_petLock)
			{
				PetData[] compacted = new PetData[4];
				byte nextSlot = 1;
				byte newActive = 0;
				byte newMounted = 0;
				for (int i = 0; i < _pets.Length; i++)
				{
					PetData pet = _pets[i];
					if (pet == null || pet.NpcID == 0) continue;
					byte oldSlot = (byte)(i + 1);
					byte newSlot = nextSlot++;
					if (oldSlot != newSlot || pet.Slot != newSlot)
					{
						changed = true;
					}
					pet.Slot = newSlot;
					compacted[newSlot - 1] = pet;
					if (_activePetSlot == oldSlot)
					{
						newActive = newSlot;
					}
					if (_mountedPetSlot == oldSlot)
					{
						newMounted = newSlot;
					}
				}
				if (changed)
				{
					for (int i = 0; i < _pets.Length; i++)
					{
						_pets[i] = compacted[i];
					}
					_activePetSlot = newActive;
					_mountedPetSlot = newMounted;
				}
			}
			if (changed)
			{
				SavePetsNow();
			}
			return changed;
		}

		public bool ReplacePetInSlot(byte slot, PetData newPet)
		{
			if (slot < 1 || slot > 4 || newPet == null || newPet.NpcID == 0) return false;
			lock (_petLock)
			{
				PetData oldPet = _pets[slot - 1];
				if (oldPet == null) return false;
				for (int i = 0; i < _pets.Length; i++)
				{
					if (i != slot - 1 && object.ReferenceEquals(_pets[i], newPet)) return false;
				}
				oldPet.Slot = 0;
				oldPet.IsActive = false;
				newPet.Slot = slot;
				newPet.IsActive = false;
				newPet.EnsureArrays();
				if (newPet.Level == 0) newPet.Level = 1;
				if (newPet.Level > PetData.MaxLevel) newPet.Level = PetData.MaxLevel;
				newPet.ClampAmity();
				if (newPet.TotalExp < 0L) newPet.TotalExp = 0L;
				if (newPet.CurHP < 0) newPet.CurHP = 0;
				if (newPet.CurHP > newPet.FullHP) newPet.CurHP = newPet.FullHP;
				if (newPet.CurSP < 0) newPet.CurSP = 0;
				if (newPet.CurSP > newPet.FullSP) newPet.CurSP = newPet.FullSP;
				_pets[slot - 1] = newPet;
				if (_activePetSlot == slot) _activePetSlot = 0;
				if (_mountedPetSlot == slot) _mountedPetSlot = 0;
			}
			SavePetsNow();
			return true;
		}

		public bool AddPet(PetData pet, bool notifyClient = false)
		{
			if (pet == null || pet.NpcID == 0) return false;
			lock (_petLock)
			{
				for (int i = 0; i < _pets.Length; i++)
				{
					if (object.ReferenceEquals(_pets[i], pet)) return false;
				}
				byte freeSlot = 0;
				for (int i = 0; i < _pets.Length; i++)
				{
					if (_pets[i] == null)
					{
						freeSlot = (byte)(i + 1);
						break;
					}
				}
				if (freeSlot == 0) return false;
				pet.Slot = freeSlot;
				pet.EnsureArrays();
				if (pet.Level == 0) pet.Level = 1;
				if (pet.Level > PetData.MaxLevel) pet.Level = PetData.MaxLevel;
				pet.ClampAmity();
				if (pet.TotalExp < 0L) pet.TotalExp = 0L;
				if (pet.CurHP <= 0) pet.CurHP = pet.FullHP;
				if (pet.CurHP > pet.FullHP) pet.CurHP = pet.FullHP;
				if (pet.CurSP < 0) pet.CurSP = pet.FullSP;
				if (pet.CurSP > pet.FullSP) pet.CurSP = pet.FullSP;
				_pets[freeSlot - 1] = pet;
			}
			SavePetsNow();
			if (notifyClient)
			{
				SendPetAdd(pet);
			}
			return true;
		}

		public bool RemovePet(byte slot, bool notifyClient = false)
		{
			if (slot < 1 || slot > 4) return false;
			bool wasActive = false;
			bool wasMounted = false;
			lock (_petLock)
			{
				PetData removed = _pets[slot - 1];
				if (removed == null) return false;
				removed.Slot = 0;
				removed.IsActive = false;
				// Fixed 4-slot sparse model (1:1 with aLogin.exe RECV AC 15,2 / FUN_008158f4):
				// clear only the target slot without left-shifting higher slots or active/mounted indices.
				_pets[slot - 1] = null;
				if (_activePetSlot == slot)
				{
					_activePetSlot = 0;
					wasActive = true;
				}
				if (_mountedPetSlot == slot)
				{
					_mountedPetSlot = 0;
					wasMounted = true;
				}
			}
			SavePetsNow();
			if (wasMounted)
			{
				RecalcMountedSaddleBonuses(notifyClient);
			}
			if (notifyClient)
			{
				if (wasMounted)
				{
					SendDismountPet();
				}
				if (wasActive)
				{
					SendRestPet();
				}
				SendPetRemove(slot);
			}
			return true;
		}

		public bool RemovePetByNpcId(ushort npcId, bool notifyClient = false)
		{
			if (npcId == 0) return false;
			byte foundSlot = 0;
			lock (_petLock)
			{
				for (int i = 0; i < _pets.Length; i++)
				{
					if (_pets[i] != null && _pets[i].NpcID == npcId)
					{
						foundSlot = (byte)(i + 1);
						break;
					}
				}
			}
			if (foundSlot == 0) return false;
			return RemovePet(foundSlot, notifyClient);
		}

		public bool SetActivePet(byte slot, bool notifyClient = false)
		{
			uint activeNpcId = 0;
			lock (_petLock)
			{
				if (slot == 0)
				{
					for (int i = 0; i < _pets.Length; i++)
					{
						if (_pets[i] != null) _pets[i].IsActive = false;
					}
					_activePetSlot = 0;
				}
				else
				{
					if (slot > 4 || _pets[slot - 1] == null) return false;
					for (int i = 0; i < _pets.Length; i++)
					{
						if (_pets[i] != null) _pets[i].IsActive = (i == slot - 1);
					}
					_activePetSlot = slot;
					activeNpcId = _pets[slot - 1].NpcID;
				}
			}
			SavePetsNow();
			if (notifyClient)
			{
				if (slot == 0)
				{
					SendRestPet();
				}
				else if (activeNpcId > 0)
				{
					SendActivePet(activeNpcId);
				}
			}
			return true;
		}

		public bool AdjustPetAmity(ushort npcId, int delta)
		{
			if (npcId == 0) return false;
			byte prevAmity = 0;
			byte updatedAmity = 0;
			byte petSlot = 0;
			PetData targetPet = null;
			bool found = false;
			lock (_petLock)
			{
				for (int i = 0; i < _pets.Length; i++)
				{
					if (_pets[i] != null && _pets[i].NpcID == npcId)
					{
						prevAmity = _pets[i].ClampAmity();
						updatedAmity = _pets[i].AdjustAmity(delta);
						petSlot = _pets[i].Slot;
						targetPet = _pets[i];
						found = true;
						break;
					}
				}
			}
			if (!found) return false;
			SavePetsNow();
			if (m_socket != null && petSlot >= 1 && petSlot <= 4)
			{
				SendPetStat(petSlot, 34, updatedAmity, 0);
				bool crossedBroochThreshold = (prevAmity < 100 && updatedAmity >= 100) || (prevAmity >= 100 && updatedAmity < 100);
				if (crossedBroochThreshold && targetPet != null)
				{
					SendPetAllStats(targetPet);
				}
			}
			return true;
		}

		public bool OnPetDeath(byte slot, byte amityLoss = PetData.DefaultDeathAmityPenalty, bool notifyClient = true)
		{
			if (slot < 1 || slot > 4) return false;
			PetData pet = null;
			byte petSlot = slot;
			bool wasMounted = false;
			lock (_petLock)
			{
				pet = _pets[slot - 1];
				if (pet == null) return false;
				pet.ApplyDeathPenalty(amityLoss);
				petSlot = (pet.Slot >= 1 && pet.Slot <= 4) ? pet.Slot : slot;
				wasMounted = (_mountedPetSlot == slot);
			}
			if (wasMounted)
			{
				DismountPet(notifyClient);
			}
			SavePetsNow();
			if (notifyClient && m_socket != null)
			{
				SendPetStat(petSlot, 25, 0, 0);
				SendPetAllStats(pet);
			}
			return true;
		}

		public bool RevivePet(byte slot, int hpAmount = 0, int spAmount = 0, bool fullRestore = false, bool notifyClient = true)
		{
			if (slot < 1 || slot > 4) return false;
			PetData pet = null;
			byte petSlot = slot;
			lock (_petLock)
			{
				pet = _pets[slot - 1];
				if (pet == null) return false;
				petSlot = (pet.Slot >= 1 && pet.Slot <= 4) ? pet.Slot : slot;
				if (fullRestore)
				{
					pet.FullRestore();
				}
				else
				{
					pet.Revive(hpAmount, spAmount);
				}
			}
			SavePetsNow();
			if (notifyClient && m_socket != null)
			{
				SendPetStat(petSlot, 25, Math.Max(0, pet.CurHP), 0);
				SendPetStat(petSlot, 26, Math.Max(0, pet.CurSP), 0);
			}
			return true;
		}

		public int ReviveAllPets(bool fullRestore = true, bool notifyClient = true)
		{
			List<PetData> restored = new List<PetData>(4);
			lock (_petLock)
			{
				for (int i = 0; i < _pets.Length; i++)
				{
					PetData pet = _pets[i];
					if (pet == null) continue;
					if (fullRestore)
					{
						pet.FullRestore();
					}
					else if (pet.IsDead)
					{
						pet.Revive(0, 0);
					}
					restored.Add(pet);
				}
			}
			if (restored.Count == 0) return 0;
			SavePetsNow();
			if (notifyClient && m_socket != null)
			{
				for (int i = 0; i < restored.Count; i++)
				{
					SendPetStat(restored[i].Slot, 25, Math.Max(0, restored[i].CurHP), 0);
					SendPetStat(restored[i].Slot, 26, Math.Max(0, restored[i].CurSP), 0);
				}
			}
			return restored.Count;
		}

		public bool PerformPetReborn(byte slot, byte targetJob)
		{
			if (slot < 1 || slot > 4) return false;
			PetData pet = null;
			lock (_petLock)
			{
				pet = _pets[slot - 1];
				if (pet == null) return false;
				if (!pet.PerformReborn(targetJob)) return false;
			}
			SavePetsNow();
			if (m_socket != null)
			{
				RefreshRebornPetClient(pet);
			}
			if (OnPlayerDirty != null && CharID > 0)
			{
				try { OnPlayerDirty(CharID, this); } catch { }
			}
			return true;
		}

		public bool AddPetSkillExp(
			byte slot,
			ushort skillId,
			uint gain,
			Func<byte, uint> cumulativeExpForLevel,
			Func<ushort, byte> maxLevelResolver,
			bool notifyClient = true)
		{
			if (slot < 1 || slot > 4 || skillId == 0 || gain == 0u) return false;
			PetData pet = null;
			byte petSlot = slot;
			byte newLv = 0;
			uint newExp = 0u;
			bool leveledUp = false;
			lock (_petLock)
			{
				pet = _pets[slot - 1];
				if (pet == null) return false;
				petSlot = (pet.Slot >= 1 && pet.Slot <= 4) ? pet.Slot : slot;
				if (!pet.AddSkillExp(skillId, gain, cumulativeExpForLevel, maxLevelResolver, out newLv, out newExp, out leveledUp))
				{
					return false;
				}
			}
			SavePetsNow();
			if (notifyClient && m_socket != null)
			{
				if (leveledUp)
				{
					SendPetStat(petSlot, 110, (int)newLv, (int)skillId);
				}
				SendPetStat(petSlot, 111, (int)newExp, (int)skillId);
			}
			return true;
		}

		public void SavePetsNow()
		{
			Action<uint, List<PetData>> cb = OnPetsSaved;
			if (cb != null && CharID > 0)
			{
				try
				{
					cb(CharID, GetPetsSnapshot());
				}
				catch
				{
				}
			}
		}

		public SendPacket BuildPetAddPacket(PetData pet)
		{
			if (pet == null) return null;
			return PetPackets.Add(CharID, pet);
		}

		public void SendPetAdd(PetData pet)
		{
			if (pet == null) return;
			pet.EnsureArrays();
			pet.SyncExpFloor();
			Send(BuildPetAddPacket(pet));
			bool hasEquips = false;
			if (pet.EquipIds != null)
			{
				int eqLen = Math.Min(PetData.EquipSlotCount, pet.EquipIds.Length);
				for (int eq = 0; eq < eqLen; eq++)
				{
					if (pet.EquipIds[eq] > 0)
					{
						hasEquips = true;
						byte dmg = (pet.EquipDamages != null && eq < pet.EquipDamages.Length) ? pet.EquipDamages[eq] : (byte)0;
						byte forge = (pet.EquipForges != null && eq < pet.EquipForges.Length) ? pet.EquipForges[eq] : (byte)0;
						byte bombId = (pet.EquipBombIds != null && eq < pet.EquipBombIds.Length) ? pet.EquipBombIds[eq] : (byte)0;
						ushort socketId = (pet.EquipSockets != null && eq < pet.EquipSockets.Length) ? pet.EquipSockets[eq] : (ushort)0;
						ushort sewId = (pet.EquipSewIds != null && eq < pet.EquipSewIds.Length) ? pet.EquipSewIds[eq] : (ushort)0;
						SendPetEquipLogin(pet.Slot, pet.EquipIds[eq], dmg, forge, bombId, socketId, sewId);
					}
				}
			}
			if (hasEquips)
			{
				SendPetAllStats(pet);
				if (pet.Potential > 0) Send(Tools.FromFormat("bbbbb", 23, 213, 1, pet.Slot, pet.Potential));
			}
			else
			{
				if (pet.Potential > 0)
				{
					SendPetStat(pet.Slot, 62, pet.Potential, 0);
					Send(Tools.FromFormat("bbbbb", 23, 213, 1, pet.Slot, pet.Potential));
				}
				if (pet.SkillPoints > 0) SendPetStat(pet.Slot, 38, pet.SkillPoints, 0);
				if (pet.CurHP != pet.FullHP)
				{
					SendPetStat(pet.Slot, 25, Math.Max(0, pet.CurHP), 0);
				}
				if (pet.CurSP != pet.FullSP)
				{
					SendPetStat(pet.Slot, 26, Math.Max(0, pet.CurSP), 0);
				}
			}
		}

		public SendPacket BuildPetRemovePacket(byte slot)
		{
			return PetPackets.Remove(CharID, slot);
		}

		public void SendPetRemove(byte slot)
		{
			if (slot < 1 || slot > 4) return;
			Send(BuildPetRemovePacket(slot));
		}

		public void SendPetStat(byte slot, byte statId, int val, int param4 = 0)
		{
			if (slot < 1 || slot > 4) return;
			Send(PetPackets.Stat(slot, statId, val, param4));
		}

		public void SendPetAllStats(PetData pet)
		{
			if (pet == null) return;
			SendPetStat(pet.Slot, 35, pet.Level, 0);
			SendPetStat(pet.Slot, 36, (int)Math.Min(int.MaxValue, Math.Max(0L, pet.TotalExp)), 0);
			SendPetStat(pet.Slot, 28, pet.Str, 0);
			SendPetStat(pet.Slot, 29, pet.Con, 0);
			SendPetStat(pet.Slot, 27, pet.Int, 0);
			SendPetStat(pet.Slot, 33, pet.Wis, 0);
			SendPetStat(pet.Slot, 30, pet.Agi, 0);
			SendPetStat(pet.Slot, 207, pet.EquipMaxHP, 0);
			SendPetStat(pet.Slot, 205, pet.FullHP, 0);
			SendPetStat(pet.Slot, 25, Math.Max(0, pet.CurHP), 0);
			SendPetStat(pet.Slot, 208, pet.EquipMaxSP, 0);
			SendPetStat(pet.Slot, 206, pet.FullSP, 0);
			SendPetStat(pet.Slot, 26, Math.Max(0, pet.CurSP), 0);
			SendPetStat(pet.Slot, 210, pet.FullAtk - pet.RawAtk, 0);
			SendPetStat(pet.Slot, 41, pet.FullAtk, 0);
			SendPetStat(pet.Slot, 211, pet.EquipDef, 0);
			SendPetStat(pet.Slot, 42, pet.FullDef, 0);
			SendPetStat(pet.Slot, 215, pet.FullMatk - pet.RawMatk, 0);
			SendPetStat(pet.Slot, 43, pet.FullMatk, 0);
			SendPetStat(pet.Slot, 216, pet.EquipMdef, 0);
			SendPetStat(pet.Slot, 44, pet.FullMdef, 0);
			SendPetStat(pet.Slot, 214, pet.EquipSpd, 0);
			SendPetStat(pet.Slot, 45, pet.FullSpd, 0);
			SendPetStat(pet.Slot, 62, pet.Potential, 0);
			SendPetStat(pet.Slot, 38, pet.SkillPoints, 0);
			SendPetStat(pet.Slot, 34, pet.Amity, 0);
		}

		public void RefreshRebornPetClient(PetData pet)
		{
			if (pet == null || pet.Slot < 1 || pet.Slot > 4) return;
			byte slot = pet.Slot;
			bool wasMounted = (MountedPetSlot == slot);
			bool wasActive = (ActivePetSlot == slot);
			if (wasMounted)
			{
				DismountPet(true);
			}
			if (wasActive)
			{
				SetActivePet(0, true);
			}
			SendPetRemove(slot);
			// Client RECV AC 15,1 (RE_00815228) writes into the first empty slot 1..4 (+0xb0 == 0).
			// If an earlier slot (< slot) is empty under the sparse-slot model, move pet there so
			// server slot, stats sync, and active/mount restoration stay 1:1 aligned with client.
			byte targetSlot = slot;
			bool movedSlot = false;
			lock (_petLock)
			{
				if (object.ReferenceEquals(_pets[slot - 1], pet))
				{
					for (int i = 0; i < slot - 1; i++)
					{
						if (_pets[i] == null)
						{
							_pets[slot - 1] = null;
							_pets[i] = pet;
							targetSlot = (byte)(i + 1);
							pet.Slot = targetSlot;
							movedSlot = true;
							break;
						}
					}
				}
			}
			if (movedSlot)
			{
				SavePetsNow();
			}
			SendPetAdd(pet);
			SendPetAllStats(pet);
			if (wasActive)
			{
				SetActivePet(targetSlot, true);
			}
			if (wasMounted)
			{
				MountPet(targetSlot, true);
			}
		}

		public SendPacket BuildPetEquipLoginPacket(byte petSlot, ushort itemId, byte damage)
		{
			return PetPackets.EquipLogin(petSlot, itemId, damage);
		}

		public SendPacket BuildPetEquipLoginPacket(byte petSlot, ushort itemId, byte damage, byte forge, byte bombId, ushort socketId, ushort sewId)
		{
			return PetPackets.EquipLogin(petSlot, itemId, damage, forge, bombId, socketId, sewId);
		}

		public void SendPetEquipLogin(byte petSlot, ushort itemId, byte damage)
		{
			Send(BuildPetEquipLoginPacket(petSlot, itemId, damage));
		}

		public void SendPetEquipLogin(byte petSlot, ushort itemId, byte damage, byte forge, byte bombId, ushort socketId, ushort sewId)
		{
			Send(BuildPetEquipLoginPacket(petSlot, itemId, damage, forge, bombId, socketId, sewId));
		}

		public void SendPetEquipList(PetData pet)
		{
			if (pet == null || pet.Slot < 1 || pet.Slot > 4 || pet.EquipIds == null) return;
			pet.EnsureArrays();
			int eqLen = Math.Min(PetData.EquipSlotCount, pet.EquipIds.Length);
			for (int eq = 0; eq < eqLen; eq++)
			{
				if (pet.EquipIds[eq] > 0)
				{
					byte dmg = (pet.EquipDamages != null && eq < pet.EquipDamages.Length) ? pet.EquipDamages[eq] : (byte)0;
					byte forge = (pet.EquipForges != null && eq < pet.EquipForges.Length) ? pet.EquipForges[eq] : (byte)0;
					byte bombId = (pet.EquipBombIds != null && eq < pet.EquipBombIds.Length) ? pet.EquipBombIds[eq] : (byte)0;
					ushort socketId = (pet.EquipSockets != null && eq < pet.EquipSockets.Length) ? pet.EquipSockets[eq] : (ushort)0;
					ushort sewId = (pet.EquipSewIds != null && eq < pet.EquipSewIds.Length) ? pet.EquipSewIds[eq] : (ushort)0;
					SendPetEquipLogin(pet.Slot, pet.EquipIds[eq], dmg, forge, bombId, socketId, sewId);
				}
			}
		}

		public void SendPetSkills(PetData pet)
		{
			if (pet == null || pet.Slot < 1 || pet.Slot > 4) return;
			pet.EnsureArrays();
			for (int i = 0; i < PetData.SkillSlotCount; i++)
			{
				ushort sid = pet.GetSkillId(i);
				if (sid == 0) continue;
				byte lv = pet.GetSkillLevel(i);
				uint exp = pet.GetSkillExp(i);
				SendPetStat(pet.Slot, 110, (int)lv, (int)sid);
				if (exp > 0u)
				{
					SendPetStat(pet.Slot, 111, (int)Math.Min((uint)int.MaxValue, exp), (int)sid);
				}
			}
		}

		public void SendPetEquipAck(byte petSlot, byte bagSlot)
		{
			Send(PetPackets.EquipAck(petSlot, bagSlot));
		}

		public void SendPetUnequipAck(byte petSlot, byte eqSlot, byte bagSlot)
		{
			Send(PetPackets.UnequipAck(petSlot, eqSlot, bagSlot));
		}

		public void SendActivePet(uint npcId)
		{
			Send(PetPackets.ActivePet(npcId));
			IMap map = CurMap;
			if (map != null && npcId > 0)
			{
				PetData activePet = GetActivePet();
				if (activePet != null && activePet.NpcID == npcId && MountedPetSlot != activePet.Slot)
				{
					map.Broadcast(PetPackets.Add(CharID, activePet), "Ex", CharID);
				}
			}
		}

		public void SendRestPet()
		{
			Send(Tools.FromFormat("bb", 19, 2));
			IMap map = CurMap;
			if (map != null)
			{
				// Client RECV AC=19 sub=7 (FUN_007fdcd0): broadcast pet recall to map
				map.Broadcast(Tools.FromFormat("bbd", 19, 7, CharID), "Ex", CharID);
			}
		}

		public SendPacket BuildMountPetPacket(byte slot, uint npcId)
		{
			if (slot < 1 || slot > 4) return null;
			PetData pet = GetPet(slot);
			SendPacket sp = new SendPacket(17652);
			sp.Pack8(15);
			sp.Pack8(16);
			sp.Pack8(slot);
			sp.Pack32(CharID);
			sp.Pack32(npcId);
			sp.Pack16(0);
			for (int i = 0; i < 6; i++)
			{
				ushort eqId = (pet != null && pet.EquipIds != null && i < pet.EquipIds.Length) ? pet.EquipIds[i] : (ushort)0;
				ushort sewId = (pet != null && pet.EquipSewIds != null && i < pet.EquipSewIds.Length) ? pet.EquipSewIds[i] : (ushort)0;
				ushort displayId = (sewId != 0) ? sewId : eqId;
				sp.Pack16(displayId);
				sp.Pack16(0);
			}
			return sp;
		}

		public void SendMountPet(byte slot, uint npcId)
		{
			SendPacket sp = BuildMountPetPacket(slot, npcId);
			if (sp == null) return;
			Send(sp);
			IMap map = CurMap;
			if (map != null)
			{
				map.Broadcast(sp, "Ex", CharID);
			}
		}

		public const int MaxSaddleForge = 200;

		public static int ComputeSaddleBonusValue(PetData pet, ushort saddleId, int saddleForge)
		{
			if (pet == null || saddleId == 0) return 0;
			int clampedForge = saddleForge;
			if (clampedForge < 0) clampedForge = 0;
			if (clampedForge > MaxSaddleForge) clampedForge = MaxSaddleForge;

			switch (saddleId)
			{
				case 25535: // 猛擊馬鞍 (1/3 + forge * 0.5% ATK)
					return (clampedForge == 0)
						? (pet.RawAtk / 3)
						: (int)Math.Round((double)pet.RawAtk * (1.0 / 3.0 + (double)clampedForge * 0.005));
				case 25536: // 睿智馬鞍 (1/3 + forge * 0.5% MATK)
					return (clampedForge == 0)
						? (pet.RawMatk / 3)
						: (int)Math.Round((double)pet.RawMatk * (1.0 / 3.0 + (double)clampedForge * 0.005));
				case 25208: // 敏捷馬鞍 (1/3 + forge * 0.5% SPD)
					return (clampedForge == 0)
						? (pet.RawSpd / 3)
						: (int)Math.Round((double)pet.RawSpd * (1.0 / 3.0 + (double)clampedForge * 0.005));
				case 25641: // 體力馬鞍 (1/3 + forge * 0.5% MaxHP)
					return (clampedForge == 0)
						? (pet.RawHP / 3)
						: (int)Math.Round((double)pet.RawHP * (1.0 / 3.0 + (double)clampedForge * 0.005));
				case 25539: // 防禦馬鞍 (1/5 + forge * 0.5% DEF)
					return (clampedForge == 0)
						? (pet.RawDef / 5)
						: (int)Math.Round((double)pet.RawDef * (1.0 / 5.0 + (double)clampedForge * 0.005));
				case 25625: // 魔防馬鞍 (1/5 + forge * 0.5% MDEF)
					return (clampedForge == 0)
						? (pet.RawMdef / 5)
						: (int)Math.Round((double)pet.RawMdef * (1.0 / 5.0 + (double)clampedForge * 0.005));
				case 25540: // 降敏馬鞍 (-1/3 SPD，不可強化)
					return -(pet.RawSpd / 3);
				default:
					return 0;
			}
		}

		public void RecalcMountedSaddleBonuses(bool sendStats = true)
		{
			int hp = 0, atk = 0, def = 0, matk = 0, mdef = 0, spd = 0;
			bool comfort = false;
			byte mountedSlot = MountedPetSlot;
			PetData pet = (mountedSlot >= 1 && mountedSlot <= 4) ? GetPet(mountedSlot) : null;
			ushort saddleId = (pet != null && pet.EquipIds != null && pet.EquipIds.Length >= 6) ? pet.EquipIds[5] : (ushort)0;
			byte saddleDmg = (pet != null && pet.EquipDamages != null && pet.EquipDamages.Length >= 6) ? pet.EquipDamages[5] : (byte)0;
			if (pet != null && saddleId > 0 && saddleDmg < 100)
			{
				int saddleForge = (pet.EquipForges != null && pet.EquipForges.Length >= 6) ? Math.Min(MaxSaddleForge, (int)pet.EquipForges[5]) : 0;
				int bonus = ComputeSaddleBonusValue(pet, saddleId, saddleForge);
				switch (saddleId)
				{
					case 25535: atk = bonus; break;    // 猛擊馬鞍
					case 25536: matk = bonus; break;   // 睿智馬鞍
					case 25208: spd = bonus; break;    // 敏捷馬鞍
					case 25641: hp = bonus; break;     // 體力馬鞍
					case 25539: def = bonus; break;    // 防禦馬鞍
					case 25625: mdef = bonus; break;   // 魔防馬鞍
					case 25540: spd = bonus; break;    // 降敏馬鞍
					case 25214: comfort = true; break; // 舒適馬鞍
				}
			}
			SetSaddleBonuses(hp, atk, def, matk, mdef, spd, comfort);
			if (CurHP > FullHP) CurHP = FullHP;
			if (sendStats) Send8_1(false);
		}

		public void SendDismountPet()
		{
			SendPacket sp = Tools.FromFormat("bbd", 15, 17, CharID);
			Send(sp);
			IMap map = CurMap;
			if (map != null)
			{
				map.Broadcast(sp, "Ex", CharID);
			}
		}

		public bool MountPet(byte slot, bool notifyClient = true)
		{
			if (slot < 1 || slot > 4) return false;
			if (ActiveVehicleId != 0)
			{
				DismountVehicle(notifyClient);
			}
			uint npcId = 0;
			lock (_petLock)
			{
				if (_pets[slot - 1] == null || _pets[slot - 1].IsDead) return false;
				_mountedPetSlot = slot;
				npcId = _pets[slot - 1].NpcID;
			}
			if (notifyClient && npcId > 0)
			{
				SendMountPet(slot, npcId);
			}
			RecalcMountedSaddleBonuses(notifyClient);
			return true;
		}

		public void DismountPet(bool notifyClient = true)
		{
			bool wasMounted;
			lock (_petLock)
			{
				wasMounted = (_mountedPetSlot != 0);
				_mountedPetSlot = 0;
			}
			if (!wasMounted)
			{
				return;
			}
			if (notifyClient)
			{
				SendDismountPet();
			}
			RecalcMountedSaddleBonuses(notifyClient);
		}

		public int RestoreFullHpSpAndSync(bool allPets)
		{
			FillHP();
			FillSP();
			Send8_1(false);
			int healedPets = 0;
			if (allPets)
			{
				List<PetData> pets = GetPetsSnapshot();
				if (pets != null)
				{
					for (int i = 0; i < pets.Count; i++)
					{
						PetData pet = pets[i];
						if (pet != null)
						{
							pet.CurHP = pet.FullHP;
							pet.CurSP = pet.FullSP;
							SendPetAllStats(pet);
							healedPets++;
						}
					}
				}
			}
			else
			{
				PetData act = GetActivePet();
				if (act != null)
				{
					act.CurHP = act.FullHP;
					act.CurSP = act.FullSP;
					SendPetAllStats(act);
					healedPets = 1;
				}
			}
			if (healedPets > 0)
			{
				SavePetsNow();
			}
			if (OnPlayerDirty != null && CharID > 0)
			{
				try { OnPlayerDirty(CharID, this); } catch { }
			}
			return healedPets;
		}

		public void SendAllPetsOnLogin()
		{
			CompactPetSlotsForLogin();
			List<PetData> snap = GetPetsSnapshot();
			for (int i = 0; i < snap.Count; i++)
			{
				SendPetAdd(snap[i]);
			}
			PetData active = GetActivePet();
			if (active != null && active.NpcID > 0)
			{
				SendActivePet(active.NpcID);
			}
		}

		public bool isDisconnected()
		{
			return m_socket == null || m_socket.isDisconnected();
		}

		public string SockAddress()
		{
			return (m_socket != null) ? m_socket.SockAddress() : "";
		}

		public string LocalPort()
		{
			return (m_socket != null) ? m_socket.LocalPort() : "";
		}

		public void Send(SendPacket src)
		{
			if (src == null) return;
			if (src.Flags == PacketFlags.Queued || src.Flags == PacketFlags.Queue_Dc)
			{
				src.Flags -= 3;
				if (QueueData != null) QueueData.Enqueue(src);
			}
			else
			{
				Send(src, src.Flags);
			}
		}

		private void RawSend(SendPacket p)
		{
			if (p == null || m_socket == null) return;
			PacketTrace.OnSend(this, p.Buffer);
			m_socket.SendPacket(p);
		}

		public void Send(byte[] src)
		{
			Send(src, PacketFlags.None);
		}

		public void Send(byte[] src, PacketFlags pFlags)
		{
			if (src == null) return;
			SendPacket p = new SendPacket(src);
			Send(p, pFlags);
		}

		public void Send(SendPacket p, PacketFlags pFlags)
		{
			if (p == null) return;
			if (pFlags == PacketFlags.Queued || pFlags == PacketFlags.Queue_Dc)
			{
				p.Flags -= 3;
				if (QueueData != null) QueueData.Enqueue(p);
			}
			else
			{
				p.Flags = pFlags;
				RawSend(p);
			}
		}

		public void ProcessSocket(IPacket g)
		{
			if (g == null || g.Buffer == null || m_socket == null) return;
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
					PacketTrace.OnRecv(this, recievePacket.Buffer, action == null ? null : action.GetType().Name);
					if (action != null)
					{
						action.ProcessPkt(this, recievePacket);
					}
					ProcessSocket(this, recievePacket);
					if (m_inv != null)
					{
						m_inv.ProcessSocket(recievePacket);
					}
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
				if (m_socket != null) m_socket.Disconnect();
			}
		}

		public void Disconnect()
		{
			if (m_socket != null && !isDisconnected())
			{
				m_socket.Disconnect();
			}
		}

		public void OnBattle_Start(BattleScene battle)
		{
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
			base.TotalExp = data.TotalExp;
			base.SkillPoints = data.SkillPoints;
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
			SetGold((data.Gold > MaxGold) ? (int)MaxGold : (int)data.Gold);
			base.Element = data.Element;
			base.Job = data.Job;
			base.Potential = data.Potential;
			IEnumerable<object[]> statArr = data.GetStatArray();
			if (statArr != null)
			{
				foreach (object[] item in statArr)
				{
					if (item != null && item.Length >= 2)
					{
						SetBaseStat(item[0], item[1]);
					}
				}
			}
			for (byte b = 1; b < 7; b++)
			{
				if (base[b] != null && data[b] != null)
				{
					base[b].CopyFrom(data[b]);
				}
			}
			if (CurHP <= 0) CurHP = Math.Max(1, FullHP);
			if (CurHP > FullHP) CurHP = FullHP;
			if (CurSP < 0) CurSP = 0;
			if (CurSP > FullSP) CurSP = FullSP;
			return true;
		}

		public bool ContinueInteraction()
		{
			if (QueueData == null) return false;
			SendPacket pkt;
			if (QueueData.TryDequeue(out pkt))
			{
				if (pkt != null)
				{
					RawSend(pkt);
				}
				return !QueueData.IsEmpty;
			}
			return false;
		}

		private void m_socket_onConnectionLost()
		{
			if (this.Disconnected != null)
			{
				this.Disconnected(this);
			}
		}

		public void onTick_Tick()
		{
			DateTime utcNow = DateTime.UtcNow;
			TickSittingRegen(utcNow);
			TickComfortSaddleRegen(utcNow);
			Action<Player, DateTime> tickHook = OnPlayerTickHook;
			if (tickHook != null)
			{
				try
				{
					tickHook(this, utcNow);
				}
				catch
				{
				}
			}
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

		// --- Vehicle System ---

		public bool MountVehicle(ushort itemId, bool broadcast = true)
		{
			return MountVehicle(itemId, broadcast, 0);
		}

		public bool MatchesVehicleItem(byte slot, ushort vehicleOrItemId)
		{
			if (Inv == null || slot < 1 || slot > 50) return false;
			InvItem ii = Inv[slot];
			if (ii == null || ii.ItemID == 0) return false;
			if (ii.ItemID == vehicleOrItemId) return true;
			if (ResolveVehicleIdFunc != null && ResolveVehicleIdFunc(ii.ItemID) == vehicleOrItemId) return true;
			return false;
		}

		public bool MountVehicle(ushort itemId, bool broadcast, byte invSlot)
		{
			if (itemId == 0) return false;
			ushort resolvedVehId = (ResolveVehicleIdFunc != null) ? ResolveVehicleIdFunc(itemId) : (ushort)0;
			ushort vehicleId = (resolvedVehId != 0) ? resolvedVehId : itemId;
			if (MountedPetSlot != 0)
			{
				DismountPet(broadcast);
			}
			if (Inv == null) return false;
			byte slotToSend = 0;
			if (MatchesVehicleItem(invSlot, vehicleId))
			{
				slotToSend = invSlot;
			}
			else
			{
				for (byte s = 1; s <= 50; s++)
				{
					if (MatchesVehicleItem(s, vehicleId))
					{
						slotToSend = s;
						break;
					}
				}
			}
			if (slotToSend < 1 || slotToSend > 50) return false;
			byte curDamage = 0;
			if (Inv != null && Inv[slotToSend] != null && Inv[slotToSend].ItemID > 0)
			{
				if (Inv[slotToSend].Damage >= 100)
				{
					if (broadcast)
					{
						SendPacket warn = new SendPacket(17652);
						warn.Pack8(2);
						warn.Pack8(2);
						warn.Pack32(0);
						warn.PackString("[載具] 此載具耐久度或燃料已耗盡，無法搭乘！");
						Send(warn);
					}
					return false;
				}
				curDamage = Inv[slotToSend].Damage;
			}
			if (ActiveVehicleId != 0 && (ActiveVehicleId != vehicleId || ActiveVehicleSlot != slotToSend))
			{
				DismountVehicle(broadcast, ActiveVehicleSlot);
			}
			InvItem mountedItem = (Inv != null) ? Inv[slotToSend] : null;
			if (mountedItem == null || mountedItem.ItemID == 0) return false;
			ActiveVehicleId = vehicleId;
			ActiveVehicleItemId = mountedItem.ItemID;
			ActiveVehicleSlot = slotToSend;
			SetSitting(false);
			_vehicleMoveAccum = 0;
			uint maxFuel = GetVehicleMaxFuelTicks(vehicleId);
			VehicleFuelTicks = (uint)((ulong)curDamage * (ulong)maxFuel / 100UL);
			if (broadcast)
			{
				// Client RECV AC=15 sub=10 (FUN_0083bf94 -> FUN_0083cb9c): invSlot(1), charId(4), itemId(2)
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(15);
				pkt.Pack8(10);
				pkt.Pack8(slotToSend);
				pkt.Pack32(CharID);
				pkt.Pack16(vehicleId);
				Send(pkt);
				IMap map = CurMap;
				if (map != null)
				{
					map.Broadcast(pkt, "Ex", CharID);
				}
				SendVehicleDurabilityUpdate(slotToSend, VehicleFuelTicks, curDamage);
			}
			return true;
		}

		public static Func<ushort, uint> ResolveVehicleMaxFuelTicks;

		private static uint GetVehicleMaxFuelTicks(ushort itemId)
		{
			if (ResolveVehicleMaxFuelTicks != null)
			{
				uint v = ResolveVehicleMaxFuelTicks(itemId);
				if (v > 0) return v;
			}
			return 10800u;
		}

		public void ResetVehicleFuel()
		{
			VehicleFuelTicks = 0u;
			_vehicleMoveAccum = 0;
		}

		public void SendVehicleDurabilityUpdate(byte invSlot, uint fuelTicks, ushort damage)
		{
			// Client RECV AC=15 sub=14 (FUN_0083eb54): "bbbDDW", 15, 14, invSlot, charId, fuelTicks, damage
			SendPacket upd = Tools.FromFormat("bbbDDW", 15, 14, invSlot, CharID, fuelTicks, damage);
			Send(upd);
		}

		public void OnVehicleMove(ushort oldX, ushort oldY, ushort newX, ushort newY)
		{
			if (ActiveVehicleId == 0 || ActiveVehicleSlot < 1 || ActiveVehicleSlot > 50 || Inv == null)
			{
				return;
			}
			InvItem vehItem = Inv[ActiveVehicleSlot];
			bool matchesBag = (vehItem != null && vehItem.ItemID != 0) && (MatchesVehicleItem(ActiveVehicleSlot, ActiveVehicleId) || (ActiveVehicleItemId != 0 && vehItem.ItemID == ActiveVehicleItemId));
			if (!matchesBag)
			{
				DismountVehicle(true, ActiveVehicleSlot);
				return;
			}
			int dist = Math.Abs((int)newX - (int)oldX) + Math.Abs((int)newY - (int)oldY);
			if (dist <= 0 || dist > 2000)
			{
				return;
			}
			_vehicleMoveAccum += dist;
			const int pixelsPerWear = 500;
			if (_vehicleMoveAccum < pixelsPerWear)
			{
				return;
			}
			int wear = _vehicleMoveAccum / pixelsPerWear;
			_vehicleMoveAccum = _vehicleMoveAccum % pixelsPerWear;
			byte prevDmg = vehItem.Damage;
			uint prevFuelTicks = VehicleFuelTicks;
			int nextDmg = (int)vehItem.Damage + wear;
			if (nextDmg > 100) nextDmg = 100;
			vehItem.Damage = (byte)nextDmg;
			uint maxFuel = GetVehicleMaxFuelTicks(ActiveVehicleId);
			VehicleFuelTicks = (uint)((ulong)nextDmg * (ulong)maxFuel / 100UL);
			SendVehicleDurabilityUpdate(ActiveVehicleSlot, VehicleFuelTicks, (ushort)nextDmg);
			if ((vehItem.Damage != prevDmg || VehicleFuelTicks != prevFuelTicks) && OnPlayerDirty != null && CharID > 0)
			{
				try { OnPlayerDirty(CharID, this); } catch { }
			}
			if (nextDmg >= 100)
			{
				byte slot = ActiveVehicleSlot;
				ushort brokenVehId = ActiveVehicleId;
				DismountVehicle(true, slot);
				if (OnVehicleBroken != null)
				{
					OnVehicleBroken(this, slot, brokenVehId);
				}
				else
				{
					SendPacket warn = new SendPacket(17652);
					warn.Pack8(2);
					warn.Pack8(2);
					warn.Pack32(0);
					warn.PackString("[載具] 載具耐久度或燃料已耗盡，已自動下船並保留於背包中，請使用修復扳手維修！");
					Send(warn);
				}
			}
		}

		public void DismountVehicle(bool broadcast = true)
		{
			DismountVehicle(broadcast, 0);
		}

		public void DismountVehicle(bool broadcast, byte invSlotOverride)
		{
			if (ActiveVehicleId == 0 && invSlotOverride == 0) return;
			byte slotToSend = (ActiveVehicleSlot >= 1 && ActiveVehicleSlot <= 50)
				? ActiveVehicleSlot
				: ((invSlotOverride >= 1 && invSlotOverride <= 50) ? invSlotOverride : (byte)1);
			ActiveVehicleId = 0;
			ActiveVehicleItemId = 0;
			ActiveVehicleSlot = 0;
			if (broadcast)
			{
				// Client RECV AC=15 sub=11 (FUN_0083be7c): invSlot(1), charId(4)
				SendPacket pkt = new SendPacket(17652);
				pkt.Pack8(15);
				pkt.Pack8(11);
				pkt.Pack8(slotToSend);
				pkt.Pack32(CharID);
				Send(pkt);
				IMap map = CurMap;
				if (map != null)
				{
					map.Broadcast(pkt, "Ex", CharID);
				}
			}
		}

		// --- Friends System ---

		public void LoadFriends(string csv)
		{
			lock (_friendLock)
			{
				_friends.Clear();
				if (string.IsNullOrEmpty(csv)) return;
				string[] parts = csv.Split(',');
				for (int i = 0; i < parts.Length && _friends.Count < 50; i++)
				{
					uint fid = 0;
					if (uint.TryParse(parts[i].Trim(), out fid) && fid > 0 && fid != CharID && !_friends.Contains(fid))
					{
						_friends.Add(fid);
					}
				}
			}
		}

		public string SerializeFriends()
		{
			lock (_friendLock)
			{
				if (_friends.Count == 0) return "";
				string[] arr = new string[_friends.Count];
				for (int i = 0; i < _friends.Count; i++)
				{
					arr[i] = _friends[i].ToString();
				}
				return string.Join(",", arr);
			}
		}

		public List<uint> GetFriendsSnapshot()
		{
			lock (_friendLock)
			{
				return new List<uint>(_friends);
			}
		}

		public bool HasFriend(uint charId)
		{
			if (charId == 0) return false;
			lock (_friendLock)
			{
				return _friends.Contains(charId);
			}
		}

		public bool AddFriend(uint charId)
		{
			if (charId == 0 || charId == CharID) return false;
			bool added = false;
			lock (_friendLock)
			{
				if (!_friends.Contains(charId) && _friends.Count < 50)
				{
					_friends.Add(charId);
					added = true;
				}
			}
			if (added && OnFriendsDirty != null && CharID > 0)
			{
				try { OnFriendsDirty(CharID, this); } catch { }
			}
			return added;
		}

		public bool RemoveFriend(uint charId)
		{
			if (charId == 0) return false;
			bool removed = false;
			lock (_friendLock)
			{
				removed = _friends.Remove(charId);
			}
			if (removed && OnFriendsDirty != null && CharID > 0)
			{
				try { OnFriendsDirty(CharID, this); } catch { }
			}
			return removed;
		}

		// --- Rebirth System ---

		public static int CalcRebornLevelBonusPoints(int preRebornLevel)
		{
			if (preRebornLevel <= 100) return 0;
			return (preRebornLevel - 100) / 2;
		}

		public bool PerformReborn(RebornJob targetJob)
		{
			if (targetJob == RebornJob.none || !Enum.IsDefined(typeof(RebornJob), targetJob) || Reborn)
			{
				return false;
			}
			int preRebornLevel = (int)Level;
			int levelBonus = CalcRebornLevelBonusPoints(preRebornLevel);
			Job = targetJob;
			Reborn = true;
			TotalExp = 0L;
			SyncCurExpFromTotalExp();
			long nextSp = (long)SkillPoints + 50L + (long)levelBonus;
			SkillPoints = (nextSp > (long)ushort.MaxValue) ? ushort.MaxValue : (ushort)nextSp;
			CurHP = FullHP;
			CurSP = FullSP;
			Action<Player, RebornJob, bool> rebornHook = OnRebornCompleted;
			if (rebornHook != null)
			{
				try
				{
					rebornHook(this, targetJob, true);
				}
				catch
				{
				}
			}
			if (m_socket != null)
			{
				Send_5_3();
				Send8_1(true);
			}
			if (OnPlayerDirty != null && CharID > 0)
			{
				try { OnPlayerDirty(CharID, this); } catch { }
			}
			return true;
		}
	}
}
