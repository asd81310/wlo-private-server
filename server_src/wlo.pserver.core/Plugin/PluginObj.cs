using System;
using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;

namespace Plugin
{
	public abstract class PluginObj
	{
		protected PluginHost myhost;

		protected byte[] hash;

		protected FileInfo filedata;

		public string FileID
		{
			get
			{
				return (filedata != null) ? filedata.Name : "";
			}
		}

		public DateTime Lastwrite
		{
			get
			{
				return (filedata != null) ? filedata.LastWriteTime : default(DateTime);
			}
		}

		[Browsable(false)]
		public byte[] HashVal
		{
			get
			{
				return hash;
			}
		}

		public PluginObj()
		{
		}

		public PluginObj(FileInfo src)
		{
			filedata = src;
			hash = new SHA1Managed().ComputeHash(File.ReadAllBytes(src.FullName));
		}

		public T Copy<T>()
		{
			try
			{
				object[] args = new object[2] { myhost, filedata };
				return (T)Activator.CreateInstance(GetType(), args);
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "Copy", "d:\\Wonderland-Private-Server-Develop\\wlo.pserver.core\\Plugin\\PluginObj.cs", 42));
			}
			return default(T);
		}
	}
}
