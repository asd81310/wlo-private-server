using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Serialization;
using DataBase;
using DataFiles;
using Game;
using Plugin;
using Server;
using Server.Config;
using Server.System;
using Wonderland_Private_Server.UI;
using log4net;

namespace Wonderland_Private_Server
{
	public class Form1 : Form
	{
		private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

		private bool blockclose = true;

		private PluginManager phostManager;

		private IContainer components = null;

		private MenuStrip menuStrip1;

		private TabPage tabPage18;

		private TabControl tabControl7;

		private TabPage tabPage19;

		private GroupBox groupBox11;

		private TextBox textBox12;

		private Label label31;

		private ComboBox updt_warn_how;

		private CheckBox updt_warn;

		private CheckBox updtschedule;

		private NumericUpDown updttime2;

		private NumericUpDown updttime;

		private GroupBox groupBox13;

		private Label label32;

		private Label label33;

		private NumericUpDown numericUpDown8;

		private ComboBox comboBox4;

		private Label label30;

		private Label label29;

		private ComboBox updtday;

		private Label label27;

		private Label label28;

		private TabPage tabPage20;

		private TabPage tabPage10;

		private TabControl tabControl4;

		private TabPage tabPage11;

		private TabControl tabControl5;

		private TabPage tabPage13;

		private TabControl tabControl6;

		private TabPage tabPage16;

		private GroupBox groupBox9;

		private DataGridView dataGridView5;

		private GroupBox groupBox8;

		private DataGridView dataGridView4;

		private GroupBox groupBox7;

		private DataGridView dataGridView3;

		private GroupBox groupBox6;

		private PictureBox pictureBox2;

		private TextBox textBox5;

		private ComboBox comboBox3;

		private Label label7;

		private TextBox textBox7;

		private Label label22;

		private TextBox textBox8;

		private Label label23;

		private TextBox textBox9;

		private Label label24;

		private TextBox textBox10;

		private Label label25;

		private Label label26;

		private TabPage tabPage15;

		private DataGridView dataGridView2;

		private GroupBox groupBox4;

		private PictureBox pictureBox1;

		private TextBox textBox1;

		private ComboBox comboBox2;

		private Label label20;

		private TextBox textBox6;

		private Label label21;

		private TextBox textBox3;

		private Label label18;

		private TextBox textBox4;

		private Label label19;

		private TextBox textBox2;

		private Label label17;

		private Label label16;

		private TabPage tabPage17;

		private TabPage tabPage14;

		private Button button2;

		private TabPage tabPage12;

		private TabPage tabPage1;

		private TabControl tabControl2;

		private TabPage tabPage3;

		private RichTextBox SystemLog;

		private TabPage tabPage4;

		private RichTextBox NetWorkLog;

		private TabPage tabPage5;

		private RichTextBox errorLog;

		private TabPage tabPage6;

		private TabControl tabControl3;

		private TabPage tabPage7;

		private Button button1;

		private Label thrd_label;

		private Label label11;

		private Label label10;

		private Label label9;

		private Label label8;

		private TabPage tabPage8;

		private DataGridView dataGridView1;

		private DataGridViewTextBoxColumn Tasks;

		private DataGridViewTextBoxColumn Interval;

		private DataGridViewTextBoxColumn LastExection;

		private DataGridViewTextBoxColumn NextExecution;

		private DataGridViewTextBoxColumn taskstatus;

		private DataGridViewButtonColumn retrytask;

		private TabPage tabPage9;

		private TabControl tabControl1;

		private TabPage tabPage2;

		private FlowLayoutPanel UpdatePane;

		private StatusStrip statusStrip1;

		private RichTextBox MainOutput;

		private GroupBox groupBox2;

		private FlowLayoutPanel UpdtPane2;

		private GroupBox groupBox1;

		private ToolStripStatusLabel toolStripStatusLabel1;

		private GroupBox groupBox3;

		private Label label1;

		private TextBox UserID_Ref;

		private Label label5;

		private TextBox Password_Ref;

		private Label label4;

		private TextBox Username_Ref;

		private Label label3;

		private TextBox TableName;

		private TextBox Char_Delete_Code_Ref;

		private Label label14;

		private TextBox IM_Ref;

		private Label label12;

		private Label label2;

		private ComboBox _passVerifi;

		public Form1()
		{
			InitializeComponent();
		}

		private void DebugSystem_onNewLog(object sender, DebugItem j)
		{
			new Task(delegate
			{
				Invoke((Action)delegate
				{
					switch (j.Type)
					{
					case DebugItemType.Info_Light:
						SystemLog.AppendText(j.Msg + "\r\n=============================\r\n");
						break;
					case DebugItemType.Network_Light:
						NetWorkLog.AppendText(j.Msg + "\r\n=============================\r\n");
						break;
					case DebugItemType.Error:
						errorLog.AppendText(j.Msg + "\r\n=============================\r\n");
						break;
					}
				});
			}).Start();
		}

		private void Form1_Load(object sender, EventArgs e)
		{
			Thread thread = new Thread(MainThreadWork);
			thread.IsBackground = true;
			thread.Init();
		}

		private void GuiThread()
		{
			do
			{
				string text = null;
				if (cGlobal.ApplicationTasks != null)
				{
					BeginInvoke((Action)delegate
					{
						cGlobal.ApplicationTasks.onUpdateGuiTick();
					});
				}
				try
				{
					BeginInvoke((Action)delegate
					{
					});
				}
				catch
				{
				}
				Thread.Sleep(5);
			}
			while (cGlobal.Run);
		}

		private void MainThreadWork()
		{
			cGlobal.Run = true;
			DebugSystem.Initialize(ref MainOutput, true);
			DebugSystem.VerboseLvl = 1;
			DebugSystem.Write("[Init] - Initializing DataFile Objects");
			log.Info("[Init] - Initializing DataFile Objects");
			cGlobal.ItemDatManager = new PhxItemDat();
			cGlobal.ItemDatManager.onDebug = delegate(object msg) { if (msg != null) DebugSystem.Write(msg.ToString()); };
			cGlobal.ItemDatManager.Load(Environment.CurrentDirectory + "\\Data\\itemDat.wpdat");
			DebugSystem.Write("[Init] - Initializing DataBase Objects");
			cGlobal.gUserDataBase = new UserDataBase();
			cGlobal.gCharacterDataBase = new CharacterDataBase();
			cGlobal.gCharacterDataBase.ItemDat = cGlobal.ItemDatManager;
			cGlobal.gGameDataBase = new GameDataBase();
			cGlobal.gGameDataBase.ItemDat = cGlobal.ItemDatManager;
			DebugSystem.Write("[Init] - Intializing Systems Please Wait.....");
			cGlobal.ApplicationTasks = new TaskManager();
			cGlobal.Update_System = new UpdateSystem();
			cGlobal.Update_System.MainFrm = this;
			cGlobal.Update_System.MapUpdtPanel = UpdtPane2;
			cGlobal.Update_System.AppUpdtPanel = UpdatePane;
			phostManager = new PluginManager();
			phostManager.Intialize();
			cGlobal.gLoginServer = new LoginServer();
			cGlobal.gWorld = new WorldServer(phostManager);
			EveWarpLoader.Load(Environment.CurrentDirectory + "\\Data\\eve.Emg");
			DebugSystem.Write("[Init] - Eve warp tables loaded: " + EveWarpLoader.MapCount + " maps, " + EveWarpLoader.WarpCount + " warps");
			EveEventLoader.Load(Environment.CurrentDirectory + "\\Data\\eve.Emg");
			DebugSystem.Write("[Init] - Eve event tables loaded: " + EveEventLoader.MapCount + " maps");
			ItemDatLoader.Load(Environment.CurrentDirectory + "\\Data\\Item.dat");
			DebugSystem.Write("[Init] - Item.dat prices loaded: " + ItemDatLoader.Count + " items");
			string compoundPath = Environment.CurrentDirectory + "\\Data\\Compound.dat";
			if (!File.Exists(compoundPath))
			{
				compoundPath = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..\\client\\data\\Compound.dat"));
			}
			CompoundDatLoader.Load(compoundPath);
			DebugSystem.Write("[Init] - Compound.dat loaded: " + CompoundDatLoader.Count + " rules");
			string compound2Path = Path.Combine(Environment.CurrentDirectory, "Data\\Compound2.dat");
			if (!File.Exists(compound2Path))
			{
				compound2Path = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..\\client\\data\\Compound2.dat"));
			}
			Compound2DatLoader.Load(compound2Path);
			DebugSystem.Write("[Init] - Compound2.dat loaded: " + Compound2DatLoader.Count + " recipes");
			string trafficPath = Path.Combine(Environment.CurrentDirectory, "Data\\TrafficSetting.txt");
			if (!File.Exists(trafficPath))
			{
				trafficPath = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..\\client\\data\\TrafficSetting.txt"));
			}
			TrafficDatLoader.Load(trafficPath);
			DebugSystem.Write("[Init] - TrafficSetting loaded: " + TrafficDatLoader.Count + " vehicles");
			NpcDatLoader.Load(Environment.CurrentDirectory + "\\Data\\Npc.dat");
			DebugSystem.Write("[Init] - Npc.dat loaded: " + NpcDatLoader.Count + " npcs");
			SkillDatLoader.Load(Environment.CurrentDirectory + "\\Data\\Skill.dat");
			DebugSystem.Write("[Init] - Skill.dat loaded: " + SkillDatLoader.Count + " skills");
			string markPath = Path.Combine(Environment.CurrentDirectory, "Data\\Mark.dat");
			if (!File.Exists(markPath))
			{
				markPath = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "..\\client\\data\\Mark.dat"));
			}
			MarkDatLoader.Load(markPath);
			DebugSystem.Write("[Init] - Mark.dat loaded: " + MarkDatLoader.Count + " marks");
			Game.Player.OnQuestFlagChanged = Server.MissionHelper.OnQuestFlagChanged;
			Game.Player.SkillSlotResolver = SkillDatLoader.GetLearnedSlotIdx;
			Game.Player.OnPlayerDirty = delegate(uint cid, Game.Player pl)
			{
				if (cGlobal.gCharacterDataBase != null && cid > 0 && pl != null)
				{
					cGlobal.gCharacterDataBase.WritePlayer(cid, pl);
				}
			};
			Game.Player.OnFriendsDirty = delegate(uint cid, Game.Player pl)
			{
				if (cGlobal.gCharacterDataBase != null && cid > 0 && pl != null)
				{
					cGlobal.gCharacterDataBase.WritePlayer(cid, pl);
				}
			};
			Game.Code.Tent.OnTentDirty = delegate(uint cid, Game.Code.Tent t)
			{
				if (cGlobal.gCharacterDataBase != null && cid > 0 && t != null)
				{
					cGlobal.gCharacterDataBase.SaveTent(cid, t);
				}
			};
			Game.Player.OnVehicleItemUsed = delegate(Game.Player pl, byte slot, ushort iid)
			{
				Server.VehicleHelper.UseVehicleItem(pl, slot, iid);
			};
			Game.Player.OnVehicleBroken = delegate(Game.Player pl, byte slot, ushort vid)
			{
				Server.VehicleHelper.OnVehicleBroken(pl, slot, vid);
			};
			Game.Player.ResolveVehicleMaxFuelTicks = Server.VehicleHelper.ResolveMaxFuelTicks;
			Game.GameMap.OnLeaderWarped = Server.PartyManager.OnLeaderWarped;
			Game.Player.OnSkillSaved = delegate(uint cid, ushort sid, byte lv)
			{
				if (cGlobal.gCharacterDataBase != null && cid > 0)
				{
					cGlobal.gCharacterDataBase.SaveSkill(cid, sid, lv);
				}
			};
			Game.Player.OnPetsSaved = delegate(uint cid, System.Collections.Generic.List<Game.PetData> pets)
			{
				if (cGlobal.gCharacterDataBase != null && cid > 0)
				{
					cGlobal.gCharacterDataBase.SavePets(cid, pets);
				}
			};
			cGlobal.SrvSettings = new Settings();
			DebugSystem.Write("Loading Settings File");
			if (File.Exists(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\PServer\\Config.settings.wlo"))
			{
				XmlSerializer xmlSerializer = new XmlSerializer(typeof(Settings));
				try
				{
					using (StreamReader textReader = new StreamReader(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + "\\PServer\\Config.settings.wlo"))
					{
						cGlobal.SrvSettings = (Settings)xmlSerializer.Deserialize(textReader);
					}
					DebugSystem.Write("Settings File loaded successfully");
				}
				catch
				{
					DebugSystem.Write("Settings File failed to load");
				}
			}
			else
			{
				DebugSystem.Write("Settings File not found");
			}
			cGlobal.gUserDataBase.TableName = cGlobal.SrvSettings.DB.TableName_Ref;
			cGlobal.gUserDataBase.Username_Ref = cGlobal.SrvSettings.DB.Username_Ref;
			cGlobal.gUserDataBase.Password_Ref = cGlobal.SrvSettings.DB.Password_Ref;
			cGlobal.gUserDataBase.DataBaseID_Ref = cGlobal.SrvSettings.DB.UserID_Ref;
			cGlobal.gUserDataBase.IM_Ref = cGlobal.SrvSettings.DB.IM_Ref;
			cGlobal.gUserDataBase.CharacterID1_Ref = cGlobal.SrvSettings.DB.CharacterID1_Ref;
			cGlobal.gUserDataBase.CharacterID2_Ref = cGlobal.SrvSettings.DB.CharacterID2_Ref;
			cGlobal.gUserDataBase.Char_Delete_Code_Ref = cGlobal.SrvSettings.DB.Char_Delete_Code_Ref;
			cGlobal.gUserDataBase.PassVerification = (VerifyPassType)cGlobal.SrvSettings.DB.PassVerification;
			DebugSystem.Write("Intializing Gui Thread");
			Thread thread = new Thread(GuiThread);
			thread.Name = "Gui Thread";
			thread.Init();
			DebugSystem.Write("Checking For Update on Git...");
			Invoke((Action)delegate
			{
				dataGridView1.Columns[0].DataPropertyName = "TaskName";
				dataGridView1.Columns[1].DataPropertyName = "Interval";
				dataGridView1.Columns[2].DataPropertyName = "LastExecution";
				dataGridView1.Columns[3].DataPropertyName = "NextExecution";
				dataGridView1.Columns[4].DataPropertyName = "Status";
				dataGridView1.DataSource = cGlobal.ApplicationTasks.TaskItems;
			});
			TableName.DataBindings.Add("Text", cGlobal.SrvSettings.DB, "TableName_Ref");
			Username_Ref.DataBindings.Add("Text", cGlobal.SrvSettings.DB, "Username_Ref");
			Password_Ref.DataBindings.Add("Text", cGlobal.SrvSettings.DB, "Password_Ref");
			UserID_Ref.DataBindings.Add("Text", cGlobal.SrvSettings.DB, "UserID_Ref");
			IM_Ref.DataBindings.Add("Text", cGlobal.SrvSettings.DB, "IM_Ref");
			Char_Delete_Code_Ref.DataBindings.Add("Text", cGlobal.SrvSettings.DB, "Char_Delete_Code_Ref");
			_passVerifi.DataBindings.Add("SelectedIndex", cGlobal.SrvSettings.DB, "PassVerification");
			DebugSystem.Write("Testing Connection to UserDatabase");
			try
			{
				if (cGlobal.gUserDataBase.TestConnection())
				{
					DebugSystem.Write("Connection Successful");
				}
				else
				{
					DebugSystem.Write("Connection not successful\r\n unable to authencate  users connecting to server");
				}
				DebugSystem.Write("Testing Connection to Character Database");
				if (cGlobal.gCharacterDataBase.TestConnection())
				{
					DebugSystem.Write("Connection Successful");
					DebugSystem.Write("Verifying DataBase Tables");
					cGlobal.gCharacterDataBase.VerifySetup();
				}
				else
				{
					DebugSystem.Write("Connection not successful\r\n unable to create neccesary tables for the server");
				}
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "MainThreadWork", "d:\\Wonderland-Private-Server-Develop\\Src\\Gui\\MainForm1.cs", 255));
			}
			DebugSystem.Write("[Init] - Intializing Server Please Wait.....");
			cGlobal.gWorld.Initialize();
			cGlobal.gLoginServer.Initialize();
			Thread.Sleep(2);
			do
			{
				cGlobal.ApplicationTasks.onUpdateTick();
				Thread.Sleep(10);
			}
			while (cGlobal.Run);
			ShutDown();
		}

		public void ShutDown()
		{
			Invoke((Action)delegate
			{
				base.Enabled = false;
			});
			ShutDown_Dialog shutDown_Dialog = new ShutDown_Dialog();
			shutDown_Dialog.Location = base.Location;
			shutDown_Dialog.Left = base.Left + 100;
			shutDown_Dialog.Top = base.Top + 250;
			shutDown_Dialog.ShowDialog();
			shutDown_Dialog.Dispose();
			cGlobal.Run = false;
			blockclose = false;
			Invoke((Action)delegate
			{
				Close();
			});
		}

		private void GitClient_GitinfoUpdated(object sender, EventArgs e)
		{
			try
			{
			}
			catch (Exception ex)
			{
				DebugSystem.Write(new ExceptionData(ex, ExceptionSeverity.Error, "GitClient_GitinfoUpdated", "d:\\Wonderland-Private-Server-Develop\\Src\\Gui\\MainForm1.cs", 343));
			}
		}

		private void Form1_FormClosing(object sender, FormClosingEventArgs e)
		{
			if (cGlobal.Run || blockclose)
			{
				e.Cancel = true;
			}
			cGlobal.Run = false;
		}

		private void dataGridView1_CellClick(object sender, DataGridViewCellEventArgs e)
		{
			if (e.RowIndex >= 0 && e.ColumnIndex == dataGridView1.Columns["retrytask"].Index && e.ColumnIndex == dataGridView1.Columns["retrytask"].Index)
			{
				cGlobal.ApplicationTasks.TaskItems[e.RowIndex].onRetry();
			}
		}

		private void GitBranch_TextChanged(object sender, EventArgs e)
		{
		}

		private void GitUptOption_SelectedIndexChanged(object sender, EventArgs e)
		{
		}

		private void updtrefresh_ValueChanged(object sender, EventArgs e)
		{
		}

		private void autoUpdt_Hr_ValueChanged(object sender, EventArgs e)
		{
		}

		private void autoUpdt_Min_ValueChanged(object sender, EventArgs e)
		{
		}

		private void updtschedule_CheckedChanged(object sender, EventArgs e)
		{
			cGlobal.SrvSettings.Update.EnableSchedUpdate = updtschedule.Checked;
		}

		private void updtday_SelectedIndexChanged(object sender, EventArgs e)
		{
		}

		private void updttime_ValueChanged(object sender, EventArgs e)
		{
		}

		private void updttime2_ValueChanged(object sender, EventArgs e)
		{
		}

		private void updt_warn_how_SelectedIndexChanged(object sender, EventArgs e)
		{
		}

		private void updt_warn_CheckedChanged(object sender, EventArgs e)
		{
			cGlobal.SrvSettings.Update.WarnofUpdate = updt_warn.Checked;
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && components != null)
			{
				components.Dispose();
			}
			base.Dispose(disposing);
		}

		private void InitializeComponent()
		{
			this.menuStrip1 = new System.Windows.Forms.MenuStrip();
			this.tabPage18 = new System.Windows.Forms.TabPage();
			this.tabControl7 = new System.Windows.Forms.TabControl();
			this.tabPage19 = new System.Windows.Forms.TabPage();
			this.groupBox11 = new System.Windows.Forms.GroupBox();
			this.textBox12 = new System.Windows.Forms.TextBox();
			this.label31 = new System.Windows.Forms.Label();
			this.updt_warn_how = new System.Windows.Forms.ComboBox();
			this.updt_warn = new System.Windows.Forms.CheckBox();
			this.updtschedule = new System.Windows.Forms.CheckBox();
			this.updttime2 = new System.Windows.Forms.NumericUpDown();
			this.updttime = new System.Windows.Forms.NumericUpDown();
			this.groupBox13 = new System.Windows.Forms.GroupBox();
			this.label32 = new System.Windows.Forms.Label();
			this.label33 = new System.Windows.Forms.Label();
			this.numericUpDown8 = new System.Windows.Forms.NumericUpDown();
			this.comboBox4 = new System.Windows.Forms.ComboBox();
			this.label30 = new System.Windows.Forms.Label();
			this.label29 = new System.Windows.Forms.Label();
			this.updtday = new System.Windows.Forms.ComboBox();
			this.label27 = new System.Windows.Forms.Label();
			this.label28 = new System.Windows.Forms.Label();
			this.tabPage20 = new System.Windows.Forms.TabPage();
			this.groupBox3 = new System.Windows.Forms.GroupBox();
			this.label2 = new System.Windows.Forms.Label();
			this._passVerifi = new System.Windows.Forms.ComboBox();
			this.Char_Delete_Code_Ref = new System.Windows.Forms.TextBox();
			this.label14 = new System.Windows.Forms.Label();
			this.IM_Ref = new System.Windows.Forms.TextBox();
			this.label12 = new System.Windows.Forms.Label();
			this.UserID_Ref = new System.Windows.Forms.TextBox();
			this.label5 = new System.Windows.Forms.Label();
			this.Password_Ref = new System.Windows.Forms.TextBox();
			this.label4 = new System.Windows.Forms.Label();
			this.Username_Ref = new System.Windows.Forms.TextBox();
			this.label3 = new System.Windows.Forms.Label();
			this.TableName = new System.Windows.Forms.TextBox();
			this.label1 = new System.Windows.Forms.Label();
			this.tabPage10 = new System.Windows.Forms.TabPage();
			this.tabControl4 = new System.Windows.Forms.TabControl();
			this.tabPage11 = new System.Windows.Forms.TabPage();
			this.tabControl5 = new System.Windows.Forms.TabControl();
			this.tabPage13 = new System.Windows.Forms.TabPage();
			this.tabControl6 = new System.Windows.Forms.TabControl();
			this.tabPage16 = new System.Windows.Forms.TabPage();
			this.groupBox9 = new System.Windows.Forms.GroupBox();
			this.dataGridView5 = new System.Windows.Forms.DataGridView();
			this.groupBox8 = new System.Windows.Forms.GroupBox();
			this.dataGridView4 = new System.Windows.Forms.DataGridView();
			this.groupBox7 = new System.Windows.Forms.GroupBox();
			this.dataGridView3 = new System.Windows.Forms.DataGridView();
			this.groupBox6 = new System.Windows.Forms.GroupBox();
			this.pictureBox2 = new System.Windows.Forms.PictureBox();
			this.textBox5 = new System.Windows.Forms.TextBox();
			this.comboBox3 = new System.Windows.Forms.ComboBox();
			this.label7 = new System.Windows.Forms.Label();
			this.textBox7 = new System.Windows.Forms.TextBox();
			this.label22 = new System.Windows.Forms.Label();
			this.textBox8 = new System.Windows.Forms.TextBox();
			this.label23 = new System.Windows.Forms.Label();
			this.textBox9 = new System.Windows.Forms.TextBox();
			this.label24 = new System.Windows.Forms.Label();
			this.textBox10 = new System.Windows.Forms.TextBox();
			this.label25 = new System.Windows.Forms.Label();
			this.label26 = new System.Windows.Forms.Label();
			this.tabPage15 = new System.Windows.Forms.TabPage();
			this.dataGridView2 = new System.Windows.Forms.DataGridView();
			this.groupBox4 = new System.Windows.Forms.GroupBox();
			this.pictureBox1 = new System.Windows.Forms.PictureBox();
			this.textBox1 = new System.Windows.Forms.TextBox();
			this.comboBox2 = new System.Windows.Forms.ComboBox();
			this.label20 = new System.Windows.Forms.Label();
			this.textBox6 = new System.Windows.Forms.TextBox();
			this.label21 = new System.Windows.Forms.Label();
			this.textBox3 = new System.Windows.Forms.TextBox();
			this.label18 = new System.Windows.Forms.Label();
			this.textBox4 = new System.Windows.Forms.TextBox();
			this.label19 = new System.Windows.Forms.Label();
			this.textBox2 = new System.Windows.Forms.TextBox();
			this.label17 = new System.Windows.Forms.Label();
			this.label16 = new System.Windows.Forms.Label();
			this.tabPage17 = new System.Windows.Forms.TabPage();
			this.tabPage14 = new System.Windows.Forms.TabPage();
			this.button2 = new System.Windows.Forms.Button();
			this.tabPage12 = new System.Windows.Forms.TabPage();
			this.tabPage1 = new System.Windows.Forms.TabPage();
			this.tabControl2 = new System.Windows.Forms.TabControl();
			this.tabPage3 = new System.Windows.Forms.TabPage();
			this.SystemLog = new System.Windows.Forms.RichTextBox();
			this.tabPage4 = new System.Windows.Forms.TabPage();
			this.NetWorkLog = new System.Windows.Forms.RichTextBox();
			this.tabPage5 = new System.Windows.Forms.TabPage();
			this.errorLog = new System.Windows.Forms.RichTextBox();
			this.tabPage6 = new System.Windows.Forms.TabPage();
			this.tabControl3 = new System.Windows.Forms.TabControl();
			this.tabPage7 = new System.Windows.Forms.TabPage();
			this.MainOutput = new System.Windows.Forms.RichTextBox();
			this.button1 = new System.Windows.Forms.Button();
			this.thrd_label = new System.Windows.Forms.Label();
			this.label11 = new System.Windows.Forms.Label();
			this.label10 = new System.Windows.Forms.Label();
			this.label9 = new System.Windows.Forms.Label();
			this.label8 = new System.Windows.Forms.Label();
			this.tabPage8 = new System.Windows.Forms.TabPage();
			this.dataGridView1 = new System.Windows.Forms.DataGridView();
			this.Tasks = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.Interval = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.LastExection = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.NextExecution = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.taskstatus = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.retrytask = new System.Windows.Forms.DataGridViewButtonColumn();
			this.tabPage9 = new System.Windows.Forms.TabPage();
			this.tabControl1 = new System.Windows.Forms.TabControl();
			this.tabPage2 = new System.Windows.Forms.TabPage();
			this.groupBox2 = new System.Windows.Forms.GroupBox();
			this.UpdtPane2 = new System.Windows.Forms.FlowLayoutPanel();
			this.groupBox1 = new System.Windows.Forms.GroupBox();
			this.UpdatePane = new System.Windows.Forms.FlowLayoutPanel();
			this.statusStrip1 = new System.Windows.Forms.StatusStrip();
			this.toolStripStatusLabel1 = new System.Windows.Forms.ToolStripStatusLabel();
			this.tabPage18.SuspendLayout();
			this.tabControl7.SuspendLayout();
			this.tabPage19.SuspendLayout();
			this.groupBox11.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.updttime2).BeginInit();
			((System.ComponentModel.ISupportInitialize)this.updttime).BeginInit();
			this.groupBox13.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.numericUpDown8).BeginInit();
			this.tabPage20.SuspendLayout();
			this.groupBox3.SuspendLayout();
			this.tabPage10.SuspendLayout();
			this.tabControl4.SuspendLayout();
			this.tabPage11.SuspendLayout();
			this.tabControl5.SuspendLayout();
			this.tabPage13.SuspendLayout();
			this.tabControl6.SuspendLayout();
			this.tabPage16.SuspendLayout();
			this.groupBox9.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.dataGridView5).BeginInit();
			this.groupBox8.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.dataGridView4).BeginInit();
			this.groupBox7.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.dataGridView3).BeginInit();
			this.groupBox6.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.pictureBox2).BeginInit();
			this.tabPage15.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.dataGridView2).BeginInit();
			this.groupBox4.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.pictureBox1).BeginInit();
			this.tabPage1.SuspendLayout();
			this.tabControl2.SuspendLayout();
			this.tabPage3.SuspendLayout();
			this.tabPage4.SuspendLayout();
			this.tabPage5.SuspendLayout();
			this.tabPage6.SuspendLayout();
			this.tabControl3.SuspendLayout();
			this.tabPage7.SuspendLayout();
			this.tabPage8.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)this.dataGridView1).BeginInit();
			this.tabControl1.SuspendLayout();
			this.tabPage2.SuspendLayout();
			this.groupBox2.SuspendLayout();
			this.groupBox1.SuspendLayout();
			this.statusStrip1.SuspendLayout();
			base.SuspendLayout();
			this.menuStrip1.Location = new System.Drawing.Point(0, 0);
			this.menuStrip1.Name = "menuStrip1";
			this.menuStrip1.Size = new System.Drawing.Size(796, 24);
			this.menuStrip1.TabIndex = 0;
			this.menuStrip1.Text = "menuStrip1";
			this.tabPage18.Controls.Add(this.tabControl7);
			this.tabPage18.Location = new System.Drawing.Point(4, 22);
			this.tabPage18.Name = "tabPage18";
			this.tabPage18.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage18.Size = new System.Drawing.Size(788, 441);
			this.tabPage18.TabIndex = 4;
			this.tabPage18.Text = "Configuration";
			this.tabPage18.UseVisualStyleBackColor = true;
			this.tabControl7.Controls.Add(this.tabPage19);
			this.tabControl7.Controls.Add(this.tabPage20);
			this.tabControl7.Dock = System.Windows.Forms.DockStyle.Top;
			this.tabControl7.Location = new System.Drawing.Point(3, 3);
			this.tabControl7.Name = "tabControl7";
			this.tabControl7.SelectedIndex = 0;
			this.tabControl7.Size = new System.Drawing.Size(782, 435);
			this.tabControl7.TabIndex = 0;
			this.tabPage19.Controls.Add(this.groupBox11);
			this.tabPage19.Location = new System.Drawing.Point(4, 22);
			this.tabPage19.Name = "tabPage19";
			this.tabPage19.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage19.Size = new System.Drawing.Size(774, 409);
			this.tabPage19.TabIndex = 0;
			this.tabPage19.Text = "Update";
			this.tabPage19.UseVisualStyleBackColor = true;
			this.groupBox11.Controls.Add(this.textBox12);
			this.groupBox11.Controls.Add(this.label31);
			this.groupBox11.Controls.Add(this.updt_warn_how);
			this.groupBox11.Controls.Add(this.updt_warn);
			this.groupBox11.Controls.Add(this.updtschedule);
			this.groupBox11.Controls.Add(this.updttime2);
			this.groupBox11.Controls.Add(this.updttime);
			this.groupBox11.Controls.Add(this.groupBox13);
			this.groupBox11.Controls.Add(this.label30);
			this.groupBox11.Controls.Add(this.label29);
			this.groupBox11.Controls.Add(this.updtday);
			this.groupBox11.Controls.Add(this.label27);
			this.groupBox11.Controls.Add(this.label28);
			this.groupBox11.Location = new System.Drawing.Point(6, 6);
			this.groupBox11.Name = "groupBox11";
			this.groupBox11.Size = new System.Drawing.Size(763, 403);
			this.groupBox11.TabIndex = 7;
			this.groupBox11.TabStop = false;
			this.groupBox11.Text = "Schedule Update";
			this.textBox12.Location = new System.Drawing.Point(13, 156);
			this.textBox12.Multiline = true;
			this.textBox12.Name = "textBox12";
			this.textBox12.Size = new System.Drawing.Size(470, 115);
			this.textBox12.TabIndex = 16;
			this.label31.AutoSize = true;
			this.label31.Location = new System.Drawing.Point(10, 140);
			this.label31.Name = "label31";
			this.label31.Size = new System.Drawing.Size(50, 13);
			this.label31.TabIndex = 15;
			this.label31.Text = "Message";
			this.updt_warn_how.FormattingEnabled = true;
			this.updt_warn_how.Items.AddRange(new object[5] { "Every 30 minutes  from about 2 hours of target time", "Every 10 minutes  from about 30 minutes of target time", "2 hours from target time", "1 hour from target time", "30 minutes from target time" });
			this.updt_warn_how.Location = new System.Drawing.Point(117, 51);
			this.updt_warn_how.Name = "updt_warn_how";
			this.updt_warn_how.Size = new System.Drawing.Size(272, 21);
			this.updt_warn_how.TabIndex = 14;
			this.updt_warn_how.SelectedIndexChanged += new System.EventHandler(updt_warn_how_SelectedIndexChanged);
			this.updt_warn.AutoSize = true;
			this.updt_warn.Location = new System.Drawing.Point(7, 51);
			this.updt_warn.Name = "updt_warn";
			this.updt_warn.Size = new System.Drawing.Size(105, 17);
			this.updt_warn.TabIndex = 5;
			this.updt_warn.Text = "Warn of Update ";
			this.updt_warn.UseVisualStyleBackColor = true;
			this.updt_warn.CheckedChanged += new System.EventHandler(updt_warn_CheckedChanged);
			this.updtschedule.AutoSize = true;
			this.updtschedule.Location = new System.Drawing.Point(7, 20);
			this.updtschedule.Name = "updtschedule";
			this.updtschedule.Size = new System.Drawing.Size(209, 17);
			this.updtschedule.TabIndex = 13;
			this.updtschedule.Text = "Enable Application Scheduled Update ";
			this.updtschedule.UseVisualStyleBackColor = true;
			this.updtschedule.CheckedChanged += new System.EventHandler(updtschedule_CheckedChanged);
			this.updttime2.Location = new System.Drawing.Point(446, 18);
			this.updttime2.Maximum = new decimal(new int[4] { 59, 0, 0, 0 });
			this.updttime2.Name = "updttime2";
			this.updttime2.Size = new System.Drawing.Size(46, 20);
			this.updttime2.TabIndex = 12;
			this.updttime2.ValueChanged += new System.EventHandler(updttime2_ValueChanged);
			this.updttime.Location = new System.Drawing.Point(378, 18);
			this.updttime.Maximum = new decimal(new int[4] { 23, 0, 0, 0 });
			this.updttime.Name = "updttime";
			this.updttime.Size = new System.Drawing.Size(46, 20);
			this.updttime.TabIndex = 11;
			this.updttime.ValueChanged += new System.EventHandler(updttime_ValueChanged);
			this.groupBox13.Controls.Add(this.label32);
			this.groupBox13.Controls.Add(this.label33);
			this.groupBox13.Controls.Add(this.numericUpDown8);
			this.groupBox13.Controls.Add(this.comboBox4);
			this.groupBox13.Location = new System.Drawing.Point(7, 78);
			this.groupBox13.Name = "groupBox13";
			this.groupBox13.Size = new System.Drawing.Size(476, 50);
			this.groupBox13.TabIndex = 5;
			this.groupBox13.TabStop = false;
			this.groupBox13.Text = "If Players  are Online";
			this.label32.AutoSize = true;
			this.label32.Location = new System.Drawing.Point(417, 22);
			this.label32.Name = "label32";
			this.label32.Size = new System.Drawing.Size(43, 13);
			this.label32.TabIndex = 4;
			this.label32.Text = "minutes";
			this.label33.AutoSize = true;
			this.label33.Location = new System.Drawing.Point(311, 22);
			this.label33.Name = "label33";
			this.label33.Size = new System.Drawing.Size(48, 13);
			this.label33.TabIndex = 3;
			this.label33.Text = "Delay by";
			this.numericUpDown8.Location = new System.Drawing.Point(365, 20);
			this.numericUpDown8.Maximum = new decimal(new int[4] { 1000, 0, 0, 0 });
			this.numericUpDown8.Name = "numericUpDown8";
			this.numericUpDown8.Size = new System.Drawing.Size(48, 20);
			this.numericUpDown8.TabIndex = 2;
			this.comboBox4.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
			this.comboBox4.FormattingEnabled = true;
			this.comboBox4.Items.AddRange(new object[2] { "Warn Players and Delay", "Force Update" });
			this.comboBox4.Location = new System.Drawing.Point(6, 19);
			this.comboBox4.Name = "comboBox4";
			this.comboBox4.Size = new System.Drawing.Size(299, 21);
			this.comboBox4.TabIndex = 0;
			this.label30.AutoSize = true;
			this.label30.Location = new System.Drawing.Point(430, 20);
			this.label30.Name = "label30";
			this.label30.Size = new System.Drawing.Size(10, 13);
			this.label30.TabIndex = 10;
			this.label30.Text = ":";
			this.label29.AutoSize = true;
			this.label29.Location = new System.Drawing.Point(190, 21);
			this.label29.Name = "label29";
			this.label29.Size = new System.Drawing.Size(26, 13);
			this.label29.TabIndex = 8;
			this.label29.Text = "Day";
			this.updtday.FormattingEnabled = true;
			this.updtday.Items.AddRange(new object[7] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" });
			this.updtday.Location = new System.Drawing.Point(220, 18);
			this.updtday.Name = "updtday";
			this.updtday.Size = new System.Drawing.Size(116, 21);
			this.updtday.TabIndex = 7;
			this.updtday.SelectedIndexChanged += new System.EventHandler(updtday_SelectedIndexChanged);
			this.label27.AutoSize = true;
			this.label27.Location = new System.Drawing.Point(342, 21);
			this.label27.Name = "label27";
			this.label27.Size = new System.Drawing.Size(30, 13);
			this.label27.TabIndex = 6;
			this.label27.Text = "Time";
			this.label28.AutoSize = true;
			this.label28.Location = new System.Drawing.Point(4, 301);
			this.label28.Name = "label28";
			this.label28.Size = new System.Drawing.Size(86, 13);
			this.label28.TabIndex = 5;
			this.label28.Text = "Est Update Time";
			this.tabPage20.Controls.Add(this.groupBox3);
			this.tabPage20.Location = new System.Drawing.Point(4, 22);
			this.tabPage20.Name = "tabPage20";
			this.tabPage20.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage20.Size = new System.Drawing.Size(774, 409);
			this.tabPage20.TabIndex = 1;
			this.tabPage20.Text = "Database";
			this.tabPage20.UseVisualStyleBackColor = true;
			this.groupBox3.Controls.Add(this.label2);
			this.groupBox3.Controls.Add(this._passVerifi);
			this.groupBox3.Controls.Add(this.Char_Delete_Code_Ref);
			this.groupBox3.Controls.Add(this.label14);
			this.groupBox3.Controls.Add(this.IM_Ref);
			this.groupBox3.Controls.Add(this.label12);
			this.groupBox3.Controls.Add(this.UserID_Ref);
			this.groupBox3.Controls.Add(this.label5);
			this.groupBox3.Controls.Add(this.Password_Ref);
			this.groupBox3.Controls.Add(this.label4);
			this.groupBox3.Controls.Add(this.Username_Ref);
			this.groupBox3.Controls.Add(this.label3);
			this.groupBox3.Controls.Add(this.TableName);
			this.groupBox3.Controls.Add(this.label1);
			this.groupBox3.Location = new System.Drawing.Point(3, 3);
			this.groupBox3.Name = "groupBox3";
			this.groupBox3.Size = new System.Drawing.Size(768, 80);
			this.groupBox3.TabIndex = 0;
			this.groupBox3.TabStop = false;
			this.groupBox3.Text = "User DataBase  Table Column Linking";
			this.label2.AutoSize = true;
			this.label2.Location = new System.Drawing.Point(6, 42);
			this.label2.Name = "label2";
			this.label2.Size = new System.Drawing.Size(77, 13);
			this.label2.TabIndex = 19;
			this.label2.Text = "PassVerication";
			this._passVerifi.FormattingEnabled = true;
			this._passVerifi.Items.AddRange(new object[4] { "None", "IP Board 3.x", "IP Board 4.x", "phpBB" });
			this._passVerifi.Location = new System.Drawing.Point(98, 39);
			this._passVerifi.Name = "_passVerifi";
			this._passVerifi.Size = new System.Drawing.Size(174, 21);
			this._passVerifi.TabIndex = 18;
			this.Char_Delete_Code_Ref.Location = new System.Drawing.Point(381, 39);
			this.Char_Delete_Code_Ref.Name = "Char_Delete_Code_Ref";
			this.Char_Delete_Code_Ref.Size = new System.Drawing.Size(143, 20);
			this.Char_Delete_Code_Ref.TabIndex = 17;
			this.label14.AutoSize = true;
			this.label14.Location = new System.Drawing.Point(278, 42);
			this.label14.Name = "label14";
			this.label14.Size = new System.Drawing.Size(97, 13);
			this.label14.TabIndex = 16;
			this.label14.Text = "Char_Delete_Code";
			this.IM_Ref.Location = new System.Drawing.Point(572, 39);
			this.IM_Ref.Name = "IM_Ref";
			this.IM_Ref.Size = new System.Drawing.Size(136, 20);
			this.IM_Ref.TabIndex = 13;
			this.label12.AutoSize = true;
			this.label12.Location = new System.Drawing.Point(547, 42);
			this.label12.Name = "label12";
			this.label12.Size = new System.Drawing.Size(19, 13);
			this.label12.TabIndex = 12;
			this.label12.Text = "IM";
			this.UserID_Ref.Location = new System.Drawing.Point(572, 13);
			this.UserID_Ref.Name = "UserID_Ref";
			this.UserID_Ref.Size = new System.Drawing.Size(145, 20);
			this.UserID_Ref.TabIndex = 9;
			this.label5.AutoSize = true;
			this.label5.Location = new System.Drawing.Point(501, 16);
			this.label5.Name = "label5";
			this.label5.Size = new System.Drawing.Size(65, 13);
			this.label5.TabIndex = 8;
			this.label5.Text = "DataBaseID";
			this.Password_Ref.Location = new System.Drawing.Point(360, 13);
			this.Password_Ref.Name = "Password_Ref";
			this.Password_Ref.Size = new System.Drawing.Size(135, 20);
			this.Password_Ref.TabIndex = 7;
			this.label4.AutoSize = true;
			this.label4.Location = new System.Drawing.Point(330, 16);
			this.label4.Name = "label4";
			this.label4.Size = new System.Drawing.Size(30, 13);
			this.label4.TabIndex = 6;
			this.label4.Text = "Pass";
			this.Username_Ref.Location = new System.Drawing.Point(194, 13);
			this.Username_Ref.Name = "Username_Ref";
			this.Username_Ref.Size = new System.Drawing.Size(127, 20);
			this.Username_Ref.TabIndex = 5;
			this.label3.AutoSize = true;
			this.label3.Location = new System.Drawing.Point(154, 16);
			this.label3.Name = "label3";
			this.label3.Size = new System.Drawing.Size(29, 13);
			this.label3.TabIndex = 4;
			this.label3.Text = "User";
			this.TableName.Location = new System.Drawing.Point(46, 13);
			this.TableName.Name = "TableName";
			this.TableName.Size = new System.Drawing.Size(100, 20);
			this.TableName.TabIndex = 1;
			this.label1.AutoSize = true;
			this.label1.Location = new System.Drawing.Point(6, 16);
			this.label1.Name = "label1";
			this.label1.Size = new System.Drawing.Size(34, 13);
			this.label1.TabIndex = 0;
			this.label1.Text = "Table";
			this.tabPage10.Controls.Add(this.tabControl4);
			this.tabPage10.Location = new System.Drawing.Point(4, 22);
			this.tabPage10.Name = "tabPage10";
			this.tabPage10.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage10.Size = new System.Drawing.Size(788, 441);
			this.tabPage10.TabIndex = 3;
			this.tabPage10.Text = "Admin";
			this.tabPage10.UseVisualStyleBackColor = true;
			this.tabControl4.Controls.Add(this.tabPage11);
			this.tabControl4.Controls.Add(this.tabPage12);
			this.tabControl4.Dock = System.Windows.Forms.DockStyle.Fill;
			this.tabControl4.Location = new System.Drawing.Point(3, 3);
			this.tabControl4.Name = "tabControl4";
			this.tabControl4.SelectedIndex = 0;
			this.tabControl4.Size = new System.Drawing.Size(782, 435);
			this.tabControl4.TabIndex = 0;
			this.tabPage11.Controls.Add(this.tabControl5);
			this.tabPage11.Controls.Add(this.button2);
			this.tabPage11.Location = new System.Drawing.Point(4, 22);
			this.tabPage11.Name = "tabPage11";
			this.tabPage11.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage11.Size = new System.Drawing.Size(774, 409);
			this.tabPage11.TabIndex = 0;
			this.tabPage11.Text = "Settings";
			this.tabPage11.UseVisualStyleBackColor = true;
			this.tabControl5.Controls.Add(this.tabPage13);
			this.tabControl5.Controls.Add(this.tabPage14);
			this.tabControl5.Dock = System.Windows.Forms.DockStyle.Top;
			this.tabControl5.Location = new System.Drawing.Point(3, 3);
			this.tabControl5.Name = "tabControl5";
			this.tabControl5.SelectedIndex = 0;
			this.tabControl5.Size = new System.Drawing.Size(768, 371);
			this.tabControl5.TabIndex = 2;
			this.tabPage13.Controls.Add(this.tabControl6);
			this.tabPage13.Location = new System.Drawing.Point(4, 22);
			this.tabPage13.Name = "tabPage13";
			this.tabPage13.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage13.Size = new System.Drawing.Size(760, 345);
			this.tabPage13.TabIndex = 0;
			this.tabPage13.Text = "DataBase";
			this.tabPage13.UseVisualStyleBackColor = true;
			this.tabControl6.Controls.Add(this.tabPage16);
			this.tabControl6.Controls.Add(this.tabPage15);
			this.tabControl6.Controls.Add(this.tabPage17);
			this.tabControl6.Dock = System.Windows.Forms.DockStyle.Fill;
			this.tabControl6.Location = new System.Drawing.Point(3, 3);
			this.tabControl6.Name = "tabControl6";
			this.tabControl6.SelectedIndex = 0;
			this.tabControl6.Size = new System.Drawing.Size(754, 339);
			this.tabControl6.TabIndex = 2;
			this.tabPage16.Controls.Add(this.groupBox9);
			this.tabPage16.Controls.Add(this.groupBox8);
			this.tabPage16.Controls.Add(this.groupBox7);
			this.tabPage16.Controls.Add(this.groupBox6);
			this.tabPage16.Location = new System.Drawing.Point(4, 22);
			this.tabPage16.Name = "tabPage16";
			this.tabPage16.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage16.Size = new System.Drawing.Size(746, 313);
			this.tabPage16.TabIndex = 1;
			this.tabPage16.Text = "Config";
			this.tabPage16.UseVisualStyleBackColor = true;
			this.groupBox9.Controls.Add(this.dataGridView5);
			this.groupBox9.Dock = System.Windows.Forms.DockStyle.Left;
			this.groupBox9.Location = new System.Drawing.Point(506, 43);
			this.groupBox9.Name = "groupBox9";
			this.groupBox9.Size = new System.Drawing.Size(234, 267);
			this.groupBox9.TabIndex = 5;
			this.groupBox9.TabStop = false;
			this.groupBox9.Text = "groupBox9";
			this.dataGridView5.AllowUserToAddRows = false;
			this.dataGridView5.AllowUserToDeleteRows = false;
			this.dataGridView5.AllowUserToOrderColumns = true;
			this.dataGridView5.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
			this.dataGridView5.Dock = System.Windows.Forms.DockStyle.Fill;
			this.dataGridView5.Location = new System.Drawing.Point(3, 16);
			this.dataGridView5.Name = "dataGridView5";
			this.dataGridView5.Size = new System.Drawing.Size(228, 248);
			this.dataGridView5.TabIndex = 1;
			this.groupBox8.Controls.Add(this.dataGridView4);
			this.groupBox8.Dock = System.Windows.Forms.DockStyle.Left;
			this.groupBox8.Location = new System.Drawing.Point(254, 43);
			this.groupBox8.Name = "groupBox8";
			this.groupBox8.Size = new System.Drawing.Size(252, 267);
			this.groupBox8.TabIndex = 4;
			this.groupBox8.TabStop = false;
			this.groupBox8.Text = "Character Table Field Linking";
			this.dataGridView4.AllowUserToAddRows = false;
			this.dataGridView4.AllowUserToDeleteRows = false;
			this.dataGridView4.AllowUserToOrderColumns = true;
			this.dataGridView4.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
			this.dataGridView4.Dock = System.Windows.Forms.DockStyle.Fill;
			this.dataGridView4.Location = new System.Drawing.Point(3, 16);
			this.dataGridView4.Name = "dataGridView4";
			this.dataGridView4.Size = new System.Drawing.Size(246, 248);
			this.dataGridView4.TabIndex = 1;
			this.groupBox7.Controls.Add(this.dataGridView3);
			this.groupBox7.Dock = System.Windows.Forms.DockStyle.Left;
			this.groupBox7.Location = new System.Drawing.Point(3, 43);
			this.groupBox7.Name = "groupBox7";
			this.groupBox7.Size = new System.Drawing.Size(251, 267);
			this.groupBox7.TabIndex = 3;
			this.groupBox7.TabStop = false;
			this.groupBox7.Text = "User Table Field Linking";
			this.dataGridView3.AllowUserToAddRows = false;
			this.dataGridView3.AllowUserToDeleteRows = false;
			this.dataGridView3.AllowUserToOrderColumns = true;
			this.dataGridView3.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
			this.dataGridView3.Dock = System.Windows.Forms.DockStyle.Fill;
			this.dataGridView3.Location = new System.Drawing.Point(3, 16);
			this.dataGridView3.Name = "dataGridView3";
			this.dataGridView3.Size = new System.Drawing.Size(245, 248);
			this.dataGridView3.TabIndex = 0;
			this.groupBox6.Controls.Add(this.pictureBox2);
			this.groupBox6.Controls.Add(this.textBox5);
			this.groupBox6.Controls.Add(this.comboBox3);
			this.groupBox6.Controls.Add(this.label7);
			this.groupBox6.Controls.Add(this.textBox7);
			this.groupBox6.Controls.Add(this.label22);
			this.groupBox6.Controls.Add(this.textBox8);
			this.groupBox6.Controls.Add(this.label23);
			this.groupBox6.Controls.Add(this.textBox9);
			this.groupBox6.Controls.Add(this.label24);
			this.groupBox6.Controls.Add(this.textBox10);
			this.groupBox6.Controls.Add(this.label25);
			this.groupBox6.Controls.Add(this.label26);
			this.groupBox6.Dock = System.Windows.Forms.DockStyle.Top;
			this.groupBox6.Location = new System.Drawing.Point(3, 3);
			this.groupBox6.Name = "groupBox6";
			this.groupBox6.Size = new System.Drawing.Size(740, 40);
			this.groupBox6.TabIndex = 2;
			this.groupBox6.TabStop = false;
			this.groupBox6.Text = "DataBase Connection";
			this.pictureBox2.Location = new System.Drawing.Point(704, 13);
			this.pictureBox2.Name = "pictureBox2";
			this.pictureBox2.Size = new System.Drawing.Size(28, 24);
			this.pictureBox2.TabIndex = 13;
			this.pictureBox2.TabStop = false;
			this.textBox5.Location = new System.Drawing.Point(218, 13);
			this.textBox5.Name = "textBox5";
			this.textBox5.Size = new System.Drawing.Size(64, 20);
			this.textBox5.TabIndex = 12;
			this.textBox5.Text = "0.0.0.0";
			this.comboBox3.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
			this.comboBox3.FormattingEnabled = true;
			this.comboBox3.Location = new System.Drawing.Point(76, 13);
			this.comboBox3.Name = "comboBox3";
			this.comboBox3.Size = new System.Drawing.Size(90, 21);
			this.comboBox3.TabIndex = 11;
			this.label7.AutoSize = true;
			this.label7.Location = new System.Drawing.Point(8, 16);
			this.label7.Name = "label7";
			this.label7.Size = new System.Drawing.Size(62, 13);
			this.label7.TabIndex = 10;
			this.label7.Text = "ServerType";
			this.textBox7.Location = new System.Drawing.Point(634, 13);
			this.textBox7.Name = "textBox7";
			this.textBox7.Size = new System.Drawing.Size(64, 20);
			this.textBox7.TabIndex = 9;
			this.textBox7.Text = "0.0.0.0";
			this.label22.AutoSize = true;
			this.label22.Location = new System.Drawing.Point(574, 16);
			this.label22.Name = "label22";
			this.label22.Size = new System.Drawing.Size(54, 13);
			this.label22.TabIndex = 8;
			this.label22.Text = "DataBase";
			this.textBox8.Location = new System.Drawing.Point(504, 13);
			this.textBox8.Name = "textBox8";
			this.textBox8.Size = new System.Drawing.Size(64, 20);
			this.textBox8.TabIndex = 7;
			this.textBox8.Text = "0.0.0.0";
			this.label23.AutoSize = true;
			this.label23.Location = new System.Drawing.Point(471, 16);
			this.label23.Name = "label23";
			this.label23.Size = new System.Drawing.Size(30, 13);
			this.label23.TabIndex = 6;
			this.label23.Text = "Pass";
			this.textBox9.Location = new System.Drawing.Point(401, 13);
			this.textBox9.Name = "textBox9";
			this.textBox9.Size = new System.Drawing.Size(64, 20);
			this.textBox9.TabIndex = 5;
			this.textBox9.Text = "0.0.0.0";
			this.label24.AutoSize = true;
			this.label24.Location = new System.Drawing.Point(367, 16);
			this.label24.Name = "label24";
			this.label24.Size = new System.Drawing.Size(29, 13);
			this.label24.TabIndex = 4;
			this.label24.Text = "User";
			this.textBox10.Location = new System.Drawing.Point(314, 13);
			this.textBox10.Name = "textBox10";
			this.textBox10.Size = new System.Drawing.Size(47, 20);
			this.textBox10.TabIndex = 3;
			this.textBox10.Text = "0.0.0.0";
			this.label25.AutoSize = true;
			this.label25.Location = new System.Drawing.Point(284, 16);
			this.label25.Name = "label25";
			this.label25.Size = new System.Drawing.Size(26, 13);
			this.label25.TabIndex = 2;
			this.label25.Text = "Port";
			this.label26.AutoSize = true;
			this.label26.Location = new System.Drawing.Point(174, 16);
			this.label26.Name = "label26";
			this.label26.Size = new System.Drawing.Size(38, 13);
			this.label26.TabIndex = 0;
			this.label26.Text = "Server";
			this.tabPage15.Controls.Add(this.dataGridView2);
			this.tabPage15.Controls.Add(this.groupBox4);
			this.tabPage15.Location = new System.Drawing.Point(4, 22);
			this.tabPage15.Name = "tabPage15";
			this.tabPage15.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage15.Size = new System.Drawing.Size(746, 313);
			this.tabPage15.TabIndex = 0;
			this.tabPage15.Text = "User";
			this.tabPage15.UseVisualStyleBackColor = true;
			this.dataGridView2.AllowUserToOrderColumns = true;
			this.dataGridView2.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
			this.dataGridView2.Location = new System.Drawing.Point(70, 92);
			this.dataGridView2.Name = "dataGridView2";
			this.dataGridView2.Size = new System.Drawing.Size(240, 150);
			this.dataGridView2.TabIndex = 2;
			this.groupBox4.Controls.Add(this.pictureBox1);
			this.groupBox4.Controls.Add(this.textBox1);
			this.groupBox4.Controls.Add(this.comboBox2);
			this.groupBox4.Controls.Add(this.label20);
			this.groupBox4.Controls.Add(this.textBox6);
			this.groupBox4.Controls.Add(this.label21);
			this.groupBox4.Controls.Add(this.textBox3);
			this.groupBox4.Controls.Add(this.label18);
			this.groupBox4.Controls.Add(this.textBox4);
			this.groupBox4.Controls.Add(this.label19);
			this.groupBox4.Controls.Add(this.textBox2);
			this.groupBox4.Controls.Add(this.label17);
			this.groupBox4.Controls.Add(this.label16);
			this.groupBox4.Dock = System.Windows.Forms.DockStyle.Top;
			this.groupBox4.Location = new System.Drawing.Point(3, 3);
			this.groupBox4.Name = "groupBox4";
			this.groupBox4.Size = new System.Drawing.Size(740, 43);
			this.groupBox4.TabIndex = 1;
			this.groupBox4.TabStop = false;
			this.groupBox4.Text = "DataBase Connection";
			this.pictureBox1.Location = new System.Drawing.Point(704, 13);
			this.pictureBox1.Name = "pictureBox1";
			this.pictureBox1.Size = new System.Drawing.Size(28, 24);
			this.pictureBox1.TabIndex = 13;
			this.pictureBox1.TabStop = false;
			this.textBox1.Location = new System.Drawing.Point(218, 13);
			this.textBox1.Name = "textBox1";
			this.textBox1.Size = new System.Drawing.Size(64, 20);
			this.textBox1.TabIndex = 12;
			this.textBox1.Text = "0.0.0.0";
			this.comboBox2.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
			this.comboBox2.FormattingEnabled = true;
			this.comboBox2.Location = new System.Drawing.Point(76, 13);
			this.comboBox2.Name = "comboBox2";
			this.comboBox2.Size = new System.Drawing.Size(90, 21);
			this.comboBox2.TabIndex = 11;
			this.label20.AutoSize = true;
			this.label20.Location = new System.Drawing.Point(8, 16);
			this.label20.Name = "label20";
			this.label20.Size = new System.Drawing.Size(62, 13);
			this.label20.TabIndex = 10;
			this.label20.Text = "ServerType";
			this.textBox6.Location = new System.Drawing.Point(634, 13);
			this.textBox6.Name = "textBox6";
			this.textBox6.Size = new System.Drawing.Size(64, 20);
			this.textBox6.TabIndex = 9;
			this.textBox6.Text = "0.0.0.0";
			this.label21.AutoSize = true;
			this.label21.Location = new System.Drawing.Point(574, 16);
			this.label21.Name = "label21";
			this.label21.Size = new System.Drawing.Size(54, 13);
			this.label21.TabIndex = 8;
			this.label21.Text = "DataBase";
			this.textBox3.Location = new System.Drawing.Point(504, 13);
			this.textBox3.Name = "textBox3";
			this.textBox3.Size = new System.Drawing.Size(64, 20);
			this.textBox3.TabIndex = 7;
			this.textBox3.Text = "0.0.0.0";
			this.label18.AutoSize = true;
			this.label18.Location = new System.Drawing.Point(471, 16);
			this.label18.Name = "label18";
			this.label18.Size = new System.Drawing.Size(30, 13);
			this.label18.TabIndex = 6;
			this.label18.Text = "Pass";
			this.textBox4.Location = new System.Drawing.Point(401, 13);
			this.textBox4.Name = "textBox4";
			this.textBox4.Size = new System.Drawing.Size(64, 20);
			this.textBox4.TabIndex = 5;
			this.textBox4.Text = "0.0.0.0";
			this.label19.AutoSize = true;
			this.label19.Location = new System.Drawing.Point(367, 16);
			this.label19.Name = "label19";
			this.label19.Size = new System.Drawing.Size(29, 13);
			this.label19.TabIndex = 4;
			this.label19.Text = "User";
			this.textBox2.Location = new System.Drawing.Point(314, 13);
			this.textBox2.Name = "textBox2";
			this.textBox2.Size = new System.Drawing.Size(47, 20);
			this.textBox2.TabIndex = 3;
			this.textBox2.Text = "0.0.0.0";
			this.label17.AutoSize = true;
			this.label17.Location = new System.Drawing.Point(284, 16);
			this.label17.Name = "label17";
			this.label17.Size = new System.Drawing.Size(26, 13);
			this.label17.TabIndex = 2;
			this.label17.Text = "Port";
			this.label16.AutoSize = true;
			this.label16.Location = new System.Drawing.Point(174, 16);
			this.label16.Name = "label16";
			this.label16.Size = new System.Drawing.Size(38, 13);
			this.label16.TabIndex = 0;
			this.label16.Text = "Server";
			this.tabPage17.Location = new System.Drawing.Point(4, 22);
			this.tabPage17.Name = "tabPage17";
			this.tabPage17.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage17.Size = new System.Drawing.Size(746, 313);
			this.tabPage17.TabIndex = 2;
			this.tabPage17.Text = "tabPage17";
			this.tabPage17.UseVisualStyleBackColor = true;
			this.tabPage14.Location = new System.Drawing.Point(4, 22);
			this.tabPage14.Name = "tabPage14";
			this.tabPage14.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage14.Size = new System.Drawing.Size(760, 345);
			this.tabPage14.TabIndex = 1;
			this.tabPage14.Text = "Node Network";
			this.tabPage14.UseVisualStyleBackColor = true;
			this.button2.Location = new System.Drawing.Point(708, 380);
			this.button2.Name = "button2";
			this.button2.Size = new System.Drawing.Size(58, 23);
			this.button2.TabIndex = 0;
			this.button2.Text = "Save";
			this.button2.UseVisualStyleBackColor = true;
			this.tabPage12.Location = new System.Drawing.Point(4, 22);
			this.tabPage12.Name = "tabPage12";
			this.tabPage12.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage12.Size = new System.Drawing.Size(774, 409);
			this.tabPage12.TabIndex = 1;
			this.tabPage12.Text = "tabPage12";
			this.tabPage12.UseVisualStyleBackColor = true;
			this.tabPage1.Controls.Add(this.tabControl2);
			this.tabPage1.Location = new System.Drawing.Point(4, 22);
			this.tabPage1.Name = "tabPage1";
			this.tabPage1.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage1.Size = new System.Drawing.Size(788, 441);
			this.tabPage1.TabIndex = 0;
			this.tabPage1.Text = "Logs";
			this.tabPage1.UseVisualStyleBackColor = true;
			this.tabControl2.Controls.Add(this.tabPage3);
			this.tabControl2.Controls.Add(this.tabPage4);
			this.tabControl2.Controls.Add(this.tabPage5);
			this.tabControl2.Dock = System.Windows.Forms.DockStyle.Fill;
			this.tabControl2.Location = new System.Drawing.Point(3, 3);
			this.tabControl2.Name = "tabControl2";
			this.tabControl2.SelectedIndex = 0;
			this.tabControl2.Size = new System.Drawing.Size(782, 435);
			this.tabControl2.TabIndex = 0;
			this.tabPage3.Controls.Add(this.SystemLog);
			this.tabPage3.Location = new System.Drawing.Point(4, 22);
			this.tabPage3.Name = "tabPage3";
			this.tabPage3.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage3.Size = new System.Drawing.Size(774, 409);
			this.tabPage3.TabIndex = 0;
			this.tabPage3.Text = "System";
			this.tabPage3.UseVisualStyleBackColor = true;
			this.SystemLog.Dock = System.Windows.Forms.DockStyle.Fill;
			this.SystemLog.HideSelection = false;
			this.SystemLog.Location = new System.Drawing.Point(3, 3);
			this.SystemLog.Name = "SystemLog";
			this.SystemLog.Size = new System.Drawing.Size(768, 403);
			this.SystemLog.TabIndex = 0;
			this.SystemLog.Text = "";
			this.tabPage4.Controls.Add(this.NetWorkLog);
			this.tabPage4.Location = new System.Drawing.Point(4, 22);
			this.tabPage4.Name = "tabPage4";
			this.tabPage4.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage4.Size = new System.Drawing.Size(774, 409);
			this.tabPage4.TabIndex = 1;
			this.tabPage4.Text = "NetWork";
			this.tabPage4.UseVisualStyleBackColor = true;
			this.NetWorkLog.Dock = System.Windows.Forms.DockStyle.Fill;
			this.NetWorkLog.HideSelection = false;
			this.NetWorkLog.Location = new System.Drawing.Point(3, 3);
			this.NetWorkLog.Name = "NetWorkLog";
			this.NetWorkLog.Size = new System.Drawing.Size(768, 403);
			this.NetWorkLog.TabIndex = 0;
			this.NetWorkLog.Text = "";
			this.tabPage5.Controls.Add(this.errorLog);
			this.tabPage5.Location = new System.Drawing.Point(4, 22);
			this.tabPage5.Name = "tabPage5";
			this.tabPage5.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage5.Size = new System.Drawing.Size(774, 409);
			this.tabPage5.TabIndex = 2;
			this.tabPage5.Text = "Errors";
			this.tabPage5.UseVisualStyleBackColor = true;
			this.errorLog.Dock = System.Windows.Forms.DockStyle.Fill;
			this.errorLog.HideSelection = false;
			this.errorLog.Location = new System.Drawing.Point(3, 3);
			this.errorLog.Name = "errorLog";
			this.errorLog.Size = new System.Drawing.Size(768, 403);
			this.errorLog.TabIndex = 0;
			this.errorLog.Text = "";
			this.tabPage6.Controls.Add(this.tabControl3);
			this.tabPage6.Location = new System.Drawing.Point(4, 22);
			this.tabPage6.Name = "tabPage6";
			this.tabPage6.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage6.Size = new System.Drawing.Size(788, 441);
			this.tabPage6.TabIndex = 2;
			this.tabPage6.Text = "System";
			this.tabPage6.UseVisualStyleBackColor = true;
			this.tabControl3.Controls.Add(this.tabPage7);
			this.tabControl3.Controls.Add(this.tabPage8);
			this.tabControl3.Controls.Add(this.tabPage9);
			this.tabControl3.Dock = System.Windows.Forms.DockStyle.Fill;
			this.tabControl3.Location = new System.Drawing.Point(3, 3);
			this.tabControl3.Name = "tabControl3";
			this.tabControl3.SelectedIndex = 0;
			this.tabControl3.Size = new System.Drawing.Size(782, 435);
			this.tabControl3.TabIndex = 0;
			this.tabPage7.Controls.Add(this.MainOutput);
			this.tabPage7.Controls.Add(this.button1);
			this.tabPage7.Controls.Add(this.thrd_label);
			this.tabPage7.Controls.Add(this.label11);
			this.tabPage7.Controls.Add(this.label10);
			this.tabPage7.Controls.Add(this.label9);
			this.tabPage7.Controls.Add(this.label8);
			this.tabPage7.Location = new System.Drawing.Point(4, 22);
			this.tabPage7.Name = "tabPage7";
			this.tabPage7.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage7.Size = new System.Drawing.Size(774, 409);
			this.tabPage7.TabIndex = 0;
			this.tabPage7.Text = "Status";
			this.tabPage7.UseVisualStyleBackColor = true;
			this.MainOutput.BackColor = System.Drawing.SystemColors.InactiveCaptionText;
			this.MainOutput.ForeColor = System.Drawing.Color.White;
			this.MainOutput.Location = new System.Drawing.Point(182, 25);
			this.MainOutput.Name = "MainOutput";
			this.MainOutput.Size = new System.Drawing.Size(586, 350);
			this.MainOutput.TabIndex = 8;
			this.MainOutput.Text = "";
			this.button1.Location = new System.Drawing.Point(9, 380);
			this.button1.Name = "button1";
			this.button1.Size = new System.Drawing.Size(75, 23);
			this.button1.TabIndex = 7;
			this.button1.Text = "button1";
			this.button1.UseVisualStyleBackColor = true;
			this.thrd_label.AutoSize = true;
			this.thrd_label.Location = new System.Drawing.Point(6, 94);
			this.thrd_label.Name = "thrd_label";
			this.thrd_label.Size = new System.Drawing.Size(46, 13);
			this.thrd_label.TabIndex = 6;
			this.thrd_label.Text = "Threads";
			this.label11.AutoSize = true;
			this.label11.Location = new System.Drawing.Point(6, 25);
			this.label11.Name = "label11";
			this.label11.Size = new System.Drawing.Size(61, 13);
			this.label11.TabIndex = 5;
			this.label11.Text = "Players Idle";
			this.label10.AutoSize = true;
			this.label10.Location = new System.Drawing.Point(6, 70);
			this.label10.Name = "label10";
			this.label10.Size = new System.Drawing.Size(53, 13);
			this.label10.TabIndex = 4;
			this.label10.Text = "Maps Idle";
			this.label9.AutoSize = true;
			this.label9.Location = new System.Drawing.Point(6, 47);
			this.label9.Name = "label9";
			this.label9.Size = new System.Drawing.Size(72, 13);
			this.label9.TabIndex = 3;
			this.label9.Text = "Maps Loaded";
			this.label8.AutoSize = true;
			this.label8.Location = new System.Drawing.Point(6, 3);
			this.label8.Name = "label8";
			this.label8.Size = new System.Drawing.Size(74, 13);
			this.label8.TabIndex = 2;
			this.label8.Text = "Players Online";
			this.tabPage8.Controls.Add(this.dataGridView1);
			this.tabPage8.Location = new System.Drawing.Point(4, 22);
			this.tabPage8.Name = "tabPage8";
			this.tabPage8.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage8.Size = new System.Drawing.Size(774, 409);
			this.tabPage8.TabIndex = 1;
			this.tabPage8.Text = "Tasks";
			this.tabPage8.UseVisualStyleBackColor = true;
			this.dataGridView1.AllowUserToAddRows = false;
			this.dataGridView1.AllowUserToDeleteRows = false;
			this.dataGridView1.AllowUserToResizeColumns = false;
			this.dataGridView1.AllowUserToResizeRows = false;
			this.dataGridView1.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.Fill;
			this.dataGridView1.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
			this.dataGridView1.Columns.AddRange(this.Tasks, this.Interval, this.LastExection, this.NextExecution, this.taskstatus, this.retrytask);
			this.dataGridView1.Dock = System.Windows.Forms.DockStyle.Fill;
			this.dataGridView1.EditMode = System.Windows.Forms.DataGridViewEditMode.EditProgrammatically;
			this.dataGridView1.GridColor = System.Drawing.SystemColors.Control;
			this.dataGridView1.Location = new System.Drawing.Point(3, 3);
			this.dataGridView1.Name = "dataGridView1";
			this.dataGridView1.RowHeadersVisible = false;
			this.dataGridView1.Size = new System.Drawing.Size(768, 403);
			this.dataGridView1.TabIndex = 0;
			this.dataGridView1.CellClick += new System.Windows.Forms.DataGridViewCellEventHandler(dataGridView1_CellClick);
			this.Tasks.HeaderText = "Tasks";
			this.Tasks.Name = "Tasks";
			this.Interval.HeaderText = "Interval";
			this.Interval.Name = "Interval";
			this.LastExection.HeaderText = "Last Exection";
			this.LastExection.Name = "LastExection";
			this.NextExecution.HeaderText = "Next Execution";
			this.NextExecution.Name = "NextExecution";
			this.taskstatus.HeaderText = "Status";
			this.taskstatus.Name = "taskstatus";
			this.retrytask.HeaderText = "Retry Task";
			this.retrytask.Name = "retrytask";
			this.retrytask.Text = "retry";
			this.tabPage9.Location = new System.Drawing.Point(4, 22);
			this.tabPage9.Name = "tabPage9";
			this.tabPage9.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage9.Size = new System.Drawing.Size(774, 409);
			this.tabPage9.TabIndex = 2;
			this.tabPage9.Text = "Users";
			this.tabPage9.UseVisualStyleBackColor = true;
			this.tabControl1.Controls.Add(this.tabPage6);
			this.tabControl1.Controls.Add(this.tabPage1);
			this.tabControl1.Controls.Add(this.tabPage10);
			this.tabControl1.Controls.Add(this.tabPage18);
			this.tabControl1.Controls.Add(this.tabPage2);
			this.tabControl1.Dock = System.Windows.Forms.DockStyle.Top;
			this.tabControl1.Location = new System.Drawing.Point(0, 24);
			this.tabControl1.Name = "tabControl1";
			this.tabControl1.SelectedIndex = 0;
			this.tabControl1.Size = new System.Drawing.Size(796, 467);
			this.tabControl1.TabIndex = 2;
			this.tabPage2.Controls.Add(this.groupBox2);
			this.tabPage2.Controls.Add(this.groupBox1);
			this.tabPage2.Location = new System.Drawing.Point(4, 22);
			this.tabPage2.Name = "tabPage2";
			this.tabPage2.Padding = new System.Windows.Forms.Padding(3);
			this.tabPage2.Size = new System.Drawing.Size(788, 441);
			this.tabPage2.TabIndex = 5;
			this.tabPage2.Text = "Update";
			this.tabPage2.UseVisualStyleBackColor = true;
			this.groupBox2.Controls.Add(this.UpdtPane2);
			this.groupBox2.Dock = System.Windows.Forms.DockStyle.Left;
			this.groupBox2.Location = new System.Drawing.Point(376, 3);
			this.groupBox2.Name = "groupBox2";
			this.groupBox2.Size = new System.Drawing.Size(412, 435);
			this.groupBox2.TabIndex = 2;
			this.groupBox2.TabStop = false;
			this.groupBox2.Text = "Map Updates";
			this.UpdtPane2.Dock = System.Windows.Forms.DockStyle.Fill;
			this.UpdtPane2.Location = new System.Drawing.Point(3, 16);
			this.UpdtPane2.Name = "UpdtPane2";
			this.UpdtPane2.Size = new System.Drawing.Size(406, 416);
			this.UpdtPane2.TabIndex = 0;
			this.groupBox1.Controls.Add(this.UpdatePane);
			this.groupBox1.Dock = System.Windows.Forms.DockStyle.Left;
			this.groupBox1.Location = new System.Drawing.Point(3, 3);
			this.groupBox1.Name = "groupBox1";
			this.groupBox1.Size = new System.Drawing.Size(373, 435);
			this.groupBox1.TabIndex = 1;
			this.groupBox1.TabStop = false;
			this.groupBox1.Text = "Application Updates";
			this.UpdatePane.Dock = System.Windows.Forms.DockStyle.Fill;
			this.UpdatePane.Location = new System.Drawing.Point(3, 16);
			this.UpdatePane.Name = "UpdatePane";
			this.UpdatePane.Size = new System.Drawing.Size(367, 416);
			this.UpdatePane.TabIndex = 0;
			this.statusStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[1] { this.toolStripStatusLabel1 });
			this.statusStrip1.Location = new System.Drawing.Point(0, 491);
			this.statusStrip1.Name = "statusStrip1";
			this.statusStrip1.Size = new System.Drawing.Size(796, 22);
			this.statusStrip1.TabIndex = 3;
			this.statusStrip1.Text = "statusStrip1";
			this.toolStripStatusLabel1.Name = "toolStripStatusLabel1";
			this.toolStripStatusLabel1.Size = new System.Drawing.Size(109, 17);
			this.toolStripStatusLabel1.Text = "Players Connecting";
			base.AutoScaleDimensions = new System.Drawing.SizeF(6f, 13f);
			base.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
			base.ClientSize = new System.Drawing.Size(796, 513);
			base.Controls.Add(this.statusStrip1);
			base.Controls.Add(this.tabControl1);
			base.Controls.Add(this.menuStrip1);
			base.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedToolWindow;
			base.MainMenuStrip = this.menuStrip1;
			base.Name = "Form1";
			this.Text = "Wonderland Online Private Server";
			base.FormClosing += new System.Windows.Forms.FormClosingEventHandler(Form1_FormClosing);
			base.Load += new System.EventHandler(Form1_Load);
			this.tabPage18.ResumeLayout(false);
			this.tabControl7.ResumeLayout(false);
			this.tabPage19.ResumeLayout(false);
			this.groupBox11.ResumeLayout(false);
			this.groupBox11.PerformLayout();
			((System.ComponentModel.ISupportInitialize)this.updttime2).EndInit();
			((System.ComponentModel.ISupportInitialize)this.updttime).EndInit();
			this.groupBox13.ResumeLayout(false);
			this.groupBox13.PerformLayout();
			((System.ComponentModel.ISupportInitialize)this.numericUpDown8).EndInit();
			this.tabPage20.ResumeLayout(false);
			this.groupBox3.ResumeLayout(false);
			this.groupBox3.PerformLayout();
			this.tabPage10.ResumeLayout(false);
			this.tabControl4.ResumeLayout(false);
			this.tabPage11.ResumeLayout(false);
			this.tabControl5.ResumeLayout(false);
			this.tabPage13.ResumeLayout(false);
			this.tabControl6.ResumeLayout(false);
			this.tabPage16.ResumeLayout(false);
			this.groupBox9.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)this.dataGridView5).EndInit();
			this.groupBox8.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)this.dataGridView4).EndInit();
			this.groupBox7.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)this.dataGridView3).EndInit();
			this.groupBox6.ResumeLayout(false);
			this.groupBox6.PerformLayout();
			((System.ComponentModel.ISupportInitialize)this.pictureBox2).EndInit();
			this.tabPage15.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)this.dataGridView2).EndInit();
			this.groupBox4.ResumeLayout(false);
			this.groupBox4.PerformLayout();
			((System.ComponentModel.ISupportInitialize)this.pictureBox1).EndInit();
			this.tabPage1.ResumeLayout(false);
			this.tabControl2.ResumeLayout(false);
			this.tabPage3.ResumeLayout(false);
			this.tabPage4.ResumeLayout(false);
			this.tabPage5.ResumeLayout(false);
			this.tabPage6.ResumeLayout(false);
			this.tabControl3.ResumeLayout(false);
			this.tabPage7.ResumeLayout(false);
			this.tabPage7.PerformLayout();
			this.tabPage8.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)this.dataGridView1).EndInit();
			this.tabControl1.ResumeLayout(false);
			this.tabPage2.ResumeLayout(false);
			this.groupBox2.ResumeLayout(false);
			this.groupBox1.ResumeLayout(false);
			this.statusStrip1.ResumeLayout(false);
			this.statusStrip1.PerformLayout();
			base.ResumeLayout(false);
			base.PerformLayout();
		}
	}
}
