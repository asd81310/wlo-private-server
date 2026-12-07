using System;
using Network;
using RCLibrary.Core.Networking;

namespace Game.Code
{
	public class ClientSettings
	{
		private readonly object mlock = new object();

		private bool pk = false;

		private bool fighting = true;

		private bool trade = true;

		private ChannelCodeType chatChannel;

		public ChannelCodeType ChannelCode
		{
			get
			{
				lock (mlock)
				{
					return chatChannel;
				}
			}
			set
			{
				lock (mlock)
				{
					chatChannel = value;
				}
			}
		}

		public bool PKABLE
		{
			get
			{
				lock (mlock)
				{
					return pk;
				}
			}
			set
			{
				lock (mlock)
				{
					pk = value;
				}
			}
		}

		public bool JOINABLE
		{
			get
			{
				lock (mlock)
				{
					return fighting;
				}
			}
			set
			{
				lock (mlock)
				{
					fighting = value;
				}
			}
		}

		public bool TRADABLE
		{
			get
			{
				lock (mlock)
				{
					return trade;
				}
			}
			set
			{
				lock (mlock)
				{
					trade = value;
				}
			}
		}

		public ClientSettings()
		{
			chatChannel = ChannelCodeType.localchannel | ChannelCodeType.whisperchannel | ChannelCodeType.teamchannel | ChannelCodeType.guildchannel | ChannelCodeType.worldchannel;
		}

		public void ProcessSocket(RecievePacket p)
		{
			p.SetPtr();
			byte b = p.Unpack8();
			byte b2 = p.Unpack8();
			if (b != 33)
			{
				return;
			}
			byte b3 = b;
			if (b3 != 33)
			{
				return;
			}
			b3 = b2;
			if (b3 == 1)
			{
				switch (p.Unpack8())
				{
				case 1:
					PKABLE = p.UnpackBool();
					break;
				case 2:
					JOINABLE = p.UnpackBool();
					break;
				case 3:
					ChannelCode = (ChannelCodeType)p.Unpack8();
					break;
				case 4:
					TRADABLE = p.UnpackBool();
					break;
				}
			}
		}

		public byte[] ToArray()
		{
			PacketBuilder packetBuilder = new PacketBuilder();
			packetBuilder.Begin(17652);
			packetBuilder.Add(33);
			packetBuilder.Add(2);
			packetBuilder.Add(pk ? 1 : 2);
			packetBuilder.Add(fighting ? 1 : 2);
			packetBuilder.Add(trade ? 1 : 2);
			packetBuilder.Add((byte)chatChannel);
			return packetBuilder.End();
		}

		public override string ToString()
		{
			return string.Format("{0} {1} {2} {3}", pk, fighting, (byte)chatChannel, trade);
		}

		public void Load(string str)
		{
			try
			{
				string[] array = str.Split(' ');
				pk = bool.Parse(array[0]);
				fighting = bool.Parse(array[1]);
				chatChannel = (ChannelCodeType)byte.Parse(array[2]);
				trade = bool.Parse(array[3]);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Load", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Game\\PlayerRelated\\inGameSettings.cs", 111));
			}
		}
	}
}
