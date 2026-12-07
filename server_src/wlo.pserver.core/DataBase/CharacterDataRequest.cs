using System;
using Game;

namespace DataBase
{
	internal struct CharacterDataRequest
	{
		public uint ID;

		public DateTime RequestedAt;

		public Character Data;

		public bool isOld
		{
			get
			{
				return DateTime.Now - RequestedAt > new TimeSpan(0, 0, 30);
			}
		}
	}
}
