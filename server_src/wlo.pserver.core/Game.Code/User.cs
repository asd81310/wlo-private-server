namespace Game.Code
{
	public class User
	{
		private readonly object mlock = new object();

		private string username;

		private string cipher;

		private uint databaseID;

		private int im;

		private int gmlvl;

		public int GMlvl
		{
			get
			{
				lock (mlock)
				{
					return gmlvl;
				}
			}
			set
			{
				lock (mlock)
				{
					gmlvl = value;
				}
			}
		}

		public uint UserID
		{
			get
			{
				return DataBaseID + 10000;
			}
		}

		public uint Character1ID
		{
			get
			{
				return UserID;
			}
		}

		public uint Character2ID
		{
			get
			{
				return UserID + 4500000;
			}
		}

		public string Cipher
		{
			get
			{
				lock (mlock)
				{
					return cipher;
				}
			}
			set
			{
				lock (mlock)
				{
					cipher = value;
				}
			}
		}

		public string UserName
		{
			get
			{
				lock (mlock)
				{
					return username;
				}
			}
			set
			{
				lock (mlock)
				{
					username = value;
				}
			}
		}

		public int IM
		{
			get
			{
				lock (mlock)
				{
					return im;
				}
			}
			set
			{
				lock (mlock)
				{
					im = value;
				}
			}
		}

		public uint DataBaseID
		{
			get
			{
				lock (mlock)
				{
					return databaseID;
				}
			}
			set
			{
				lock (mlock)
				{
					databaseID = value;
				}
			}
		}

		public void Clear()
		{
			username = "";
			databaseID = 0u;
			im = 0;
			GMlvl = 0;
		}
	}
}
