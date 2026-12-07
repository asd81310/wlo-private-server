using System;
using System.IO;
using System.Xml.Serialization;

namespace Server.Config
{
	public class Settings
	{
		private readonly XmlSerializer diskio;

		private readonly object m_Lock = new object();

		public UpdateSetting Update;

		public DataBaseConfig DB;

		public Settings()
		{
			Update = new UpdateSetting();
			DB = new DataBaseConfig();
			diskio = new XmlSerializer(GetType());
		}

		public void SaveSettings(string location)
		{
			DebugSystem.Write("Saving Settings");
			if (!Directory.Exists(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\PServer\\"))
			{
				Directory.CreateDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\PServer\\");
			}
			using (StreamWriter textWriter = new StreamWriter(location))
			{
				diskio.Serialize(textWriter, this);
			}
		}
	}
}
