using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using RCLibrary.Core;

namespace Server.Config
{
	public class DataBaseConfig : INotifyPropertyChanged
	{
		public string User;

		public string Pass;

		public string DataBase;

		public int Port;

		public string ServerIP;

		public DataBaseTypes Server_Type;

		private string _TableName_Ref;

		private string _Username_Ref;

		private string _Password_Ref;

		public string _UserID_Ref;

		public string _CharacterID1_Ref;

		public string _CharacterID2_Ref;

		public string _IM_Ref;

		public string _Char_Delete_Code_Ref;

		public int _PassVerifi;

		public string TableName_Ref
		{
			get
			{
				return _TableName_Ref;
			}
			set
			{
				SetField(ref _TableName_Ref, value, "TableName_Ref");
			}
		}

		public string Username_Ref
		{
			get
			{
				return _Username_Ref;
			}
			set
			{
				SetField(ref _Username_Ref, value, "Username_Ref");
			}
		}

		public string Password_Ref
		{
			get
			{
				return _Password_Ref;
			}
			set
			{
				SetField(ref _Password_Ref, value, "Password_Ref");
			}
		}

		public string UserID_Ref
		{
			get
			{
				return _UserID_Ref;
			}
			set
			{
				SetField(ref _UserID_Ref, value, "UserID_Ref");
			}
		}

		public string CharacterID1_Ref
		{
			get
			{
				return _CharacterID1_Ref;
			}
			set
			{
				SetField(ref _CharacterID1_Ref, value, "CharacterID1_Ref");
			}
		}

		public string CharacterID2_Ref
		{
			get
			{
				return _CharacterID2_Ref;
			}
			set
			{
				SetField(ref _CharacterID2_Ref, value, "CharacterID2_Ref");
			}
		}

		public string IM_Ref
		{
			get
			{
				return _IM_Ref;
			}
			set
			{
				SetField(ref _IM_Ref, value, "IM_Ref");
			}
		}

		public string Char_Delete_Code_Ref
		{
			get
			{
				return _Char_Delete_Code_Ref;
			}
			set
			{
				SetField(ref _Char_Delete_Code_Ref, value, "Char_Delete_Code_Ref");
			}
		}

		public int PassVerification
		{
			get
			{
				return _PassVerifi;
			}
			set
			{
				SetField(ref _PassVerifi, value, "PassVerification");
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;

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
