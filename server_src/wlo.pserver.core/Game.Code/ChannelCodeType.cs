using System;

namespace Game.Code
{
	[Flags]
	public enum ChannelCodeType
	{
		None = 0,
		localchannel = 1,
		whisperchannel = 2,
		teamchannel = 4,
		guildchannel = 8,
		worldchannel = 0x10
	}
}
