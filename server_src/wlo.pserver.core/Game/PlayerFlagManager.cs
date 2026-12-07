using System.Collections.Generic;
using System.Reflection;
using log4net;

namespace Game
{
	public class PlayerFlagManager
	{
		private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		private List<PlayerFlag> m_Flags;

		public PlayerFlagManager()
		{
			m_Flags = new List<PlayerFlag>();
		}

		public void Add(params PlayerFlag[] flag)
		{
			foreach (PlayerFlag item in flag)
			{
				if (!m_Flags.Contains(item))
				{
					m_Flags.Add(item);
				}
			}
		}

		public void Remove(params PlayerFlag[] flag)
		{
			foreach (PlayerFlag item in flag)
			{
				if (m_Flags.Contains(item))
				{
					m_Flags.Remove(item);
				}
			}
		}

		public bool HasFlag(PlayerFlag flag)
		{
			return m_Flags.Contains(flag);
		}
	}
}
