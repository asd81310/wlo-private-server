using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using DataFiles;
using Game.Code;
using Network;
using RCLibrary.Core.Networking;

namespace Game
{
	public class Character : EquipManager
	{
		private readonly object c_lock = new object();

		private Action<SendPacket> Send;

		private byte emote;

		private Dictionary<string, string> m_colors;

		private ushort m_hairColor;

		private ushort m_skinColor;

		private ushort m_clothingColor;

		private ushort m_eyeColor;

		private uint m_colorcode1;

		private uint m_colorcode2;

		private uint m_charID = 0u;

		private string m_name;

		private string m_nickname;

		private ushort m_x;

		private ushort m_y;

		private IMap curMap;

		private ushort m_loginMap;

		private byte m_slot;

		public Dictionary<string, string> Colors
		{
			get
			{
				lock (c_lock)
				{
					return m_colors;
				}
			}
		}

		public ushort HairColor
		{
			get
			{
				lock (c_lock)
				{
					return m_hairColor;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_hairColor = value;
				}
			}
		}

		public ushort SkinColor
		{
			get
			{
				lock (c_lock)
				{
					return m_skinColor;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_skinColor = value;
				}
			}
		}

		public ushort ClothingColor
		{
			get
			{
				lock (c_lock)
				{
					return m_clothingColor;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_clothingColor = value;
				}
			}
		}

		public ushort EyeColor
		{
			get
			{
				lock (c_lock)
				{
					return m_eyeColor;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_eyeColor = value;
				}
			}
		}

		public uint ColorCode1
		{
			get
			{
				lock (c_lock)
				{
					return m_colorcode1;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_colorcode1 = value;
				}
			}
		}

		public uint ColorCode2
		{
			get
			{
				lock (c_lock)
				{
					return m_colorcode2;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_colorcode2 = value;
				}
			}
		}

		public virtual uint CharID
		{
			get
			{
				lock (c_lock)
				{
					return m_charID;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_charID = value;
				}
			}
		}

		public string CharName
		{
			get
			{
				lock (c_lock)
				{
					return m_name;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_name = value;
				}
			}
		}

		public string NickName
		{
			get
			{
				lock (c_lock)
				{
					return m_nickname;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_nickname = value;
				}
			}
		}

		public ushort CurX
		{
			get
			{
				lock (c_lock)
				{
					return m_x;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_x = value;
				}
			}
		}

		public ushort CurY
		{
			get
			{
				lock (c_lock)
				{
					return m_y;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_y = value;
				}
			}
		}

		public virtual IMap CurMap
		{
			get
			{
				lock (c_lock)
				{
					return curMap;
				}
			}
			set
			{
				lock (c_lock)
				{
					curMap = value;
				}
			}
		}

		public ushort LoginMap
		{
			get
			{
				lock (c_lock)
				{
					return m_loginMap;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_loginMap = value;
				}
			}
		}

		public byte Slot
		{
			get
			{
				lock (c_lock)
				{
					return m_slot;
				}
			}
			set
			{
				lock (c_lock)
				{
					m_slot = value;
				}
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;

		public Character(Action<IPacket> src, PhxItemDat itemdat)
			: base(src, itemdat)
		{
			Send = src;
			m_colors = new Dictionary<string, string>();
			m_nickname = "";
			m_name = "";
		}

		public Character()
			: base(null, null)
		{
			m_colors = new Dictionary<string, string>();
		}

		public override void ProcessSocket(Player src, RecievePacket p)
		{
			base.ProcessSocket(src, p);
		}

		public override void Clear()
		{
			base.Clear();
			m_colors.Clear();
		}

		public void SendCharacterData()
		{
			if (Send == null) return;
			Tools.PacketBuilder packetBuilder = new Tools.PacketBuilder();
			packetBuilder.Begin(17652);
			packetBuilder.Add((byte)3);
			packetBuilder.Add(CharID);
			packetBuilder.Add((byte)base.Body);
			packetBuilder.Add(LoginMap);
			packetBuilder.Add(CurX);
			packetBuilder.Add(CurY);
			packetBuilder.Add((byte)0);
			packetBuilder.Add((ushort)base.Head);
			packetBuilder.Add(HairColor);
			packetBuilder.Add(SkinColor);
			packetBuilder.Add(ClothingColor);
			packetBuilder.Add(EyeColor);
			packetBuilder.Add(base.WornCount);
			packetBuilder.Add(base.Worn_Equips);
			packetBuilder.Add(0);
			packetBuilder.Add(CharName);
			packetBuilder.Add(NickName);
			packetBuilder.Add(0);
			Send(new SendPacket(packetBuilder.End()));
		}

		protected virtual List<KeyValuePair<ushort, byte>> GetSend53Skills()
		{
			return new List<KeyValuePair<ushort, byte>>();
		}

		protected virtual uint GetSend53SkillExp(ushort slotIdx)
		{
			return 0u;
		}

		public void Send_5_3()
		{
			if (Send == null) return;
			PacketBuilder packetBuilder = new PacketBuilder();
			packetBuilder.Begin(17652);
			packetBuilder.Add((byte)5);
			packetBuilder.Add((byte)3);
			packetBuilder.Add((byte)base.Element);
			packetBuilder.Add(CurHP);
			packetBuilder.Add((ushort)CurSP);
			packetBuilder.Add(base.Str);
			packetBuilder.Add(base.Con);
			packetBuilder.Add(base.Int);
			packetBuilder.Add(base.Wis);
			packetBuilder.Add(base.Agi);
			packetBuilder.Add(Level);
			packetBuilder.Add(base.TotalExp);
			packetBuilder.Add(base.FullHP);
			packetBuilder.Add((ushort)base.FullSP);
			packetBuilder.Add(base.FullAtk);
			packetBuilder.Add(base.FullDef);
			packetBuilder.Add(base.FullMatk);
			packetBuilder.Add(base.FullMdef);
			packetBuilder.Add(base.FullSpd);
			packetBuilder.Add(0);
			packetBuilder.Add(0);
			List<KeyValuePair<ushort, byte>> skillEntries = GetSend53Skills();
			packetBuilder.Add((ushort)skillEntries.Count);
			for (int si = 0; si < skillEntries.Count; si++)
			{
				packetBuilder.Add(skillEntries[si].Key);
				packetBuilder.Add(skillEntries[si].Value);
				packetBuilder.Add(GetSend53SkillExp(skillEntries[si].Key));
			}
			packetBuilder.Add(base.SkillPoints);
			packetBuilder.Add((ushort)0);
			packetBuilder.Add(base.Reborn);
			packetBuilder.Add((byte)base.Job);
			packetBuilder.Add((byte)base.Potential);
			Send(new SendPacket(packetBuilder.End()));
		}

		protected void OnPropertyChanged(string propertyName)
		{
			PropertyChangedEventHandler propertyChanged = this.PropertyChanged;
			if (propertyChanged != null)
			{
				propertyChanged(this, new PropertyChangedEventArgs(propertyName));
			}
		}

		protected bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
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
