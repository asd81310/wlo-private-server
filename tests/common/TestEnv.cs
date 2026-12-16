using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using DataBase;
using DataFiles;
using Game;
using Network;

/// <summary>Shared test helpers. Server DLLs are NEVER copied; they are resolved from D:\Game\WLO\server\.</summary>
public static class TestEnv
{
	[ThreadStatic]
	private static bool _inResolve;
	public static readonly string SrvDir = @"D:\Game\WLO\server";

	public static void InstallResolver()
	{
		AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
		{
			if (_inResolve) return null;
			string simple = e.Name.Split(',')[0];
			if (simple.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;
			_inResolve = true;
			try
			{
				string cand = Path.Combine(SrvDir, simple + ".dll");
				if (File.Exists(cand)) return Assembly.LoadFrom(cand);
				string exeCand = Path.Combine(SrvDir, simple + ".exe");
				if (File.Exists(exeCand)) return Assembly.LoadFrom(exeCand);
				return null;
			}
			finally { _inResolve = false; }
		};
	}

	public static void Assert(bool cond, string msg)
	{
		if (!cond) throw new Exception("ASSERT FAILED: " + msg);
		Console.WriteLine("  [PASS] " + msg);
	}
	public static void CleanupAll(CharacterDataBase cdb, uint cid)
	{
		string[] tbls = new string[] { "characters", "stats", "inventory", "charactersextdata", "chartent", "chartentitems", "chartentstorage", "charquest", "charunlocks", "charskills", "charpets", "charpetstorage", "charstate" };
		for (int i = 0; i < tbls.Length; i++)
		{
			try { cdb.ExecuteNonQuery("DELETE FROM " + tbls[i] + " WHERE charID = " + cid + ";"); } catch { }
		}
	}

	public static List<byte[]> DrainOutgoingPackets(Player pl)
	{
		List<byte[]> list = new List<byte[]>();
		BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		object sock = typeof(Player).GetField("m_socket", bf).GetValue(pl);
		object q = typeof(SocketClient).BaseType.GetField("m_OutgoingPackets", bf).GetValue(sock);
		MethodInfo tryDequeue = q.GetType().GetMethod("TryDequeue");
		object[] args = new object[1];
		while ((bool)tryDequeue.Invoke(q, args))
		{
			RCLibrary.Core.Networking.IPacket pkt = args[0] as RCLibrary.Core.Networking.IPacket;
			if (pkt != null && pkt.Buffer != null) list.Add(pkt.Buffer);
		}
		return list;
	}

	public static TcpListener _listener;
	public static List<Socket> _sockets = new List<Socket>();

	private static void SetFieldSafe(Type t, object target, string name, object value, BindingFlags bf)
	{
		FieldInfo f = t.GetField(name, bf);
		if (f != null) f.SetValue(target, value);
	}

	public static Player CreateTestPlayer(uint charId, string name, PhxItemDat itemDat)
	{
		if (_listener == null)
		{
			_listener = new TcpListener(IPAddress.Loopback, 0);
			_listener.Start();
		}
		int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
		Socket clientSock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		clientSock.Connect(IPAddress.Loopback, port);
		Socket srvSock = _listener.AcceptSocket();
		_sockets.Add(clientSock);
		_sockets.Add(srvSock);

		// Allocate SocketClient without running Client3's constructor so no live _thrd I/O loop
		// is spawned to race with DrainOutgoingPackets.
		SocketClient sc = (SocketClient)FormatterServices.GetUninitializedObject(typeof(SocketClient));
		Type c3 = typeof(SocketClient).BaseType;
		BindingFlags cbf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		SetFieldSafe(c3, sc, "m_Lock", new object(), cbf);
		SetFieldSafe(c3, sc, "m_Socket", srvSock, cbf);
		SetFieldSafe(c3, sc, "m_ipaddr", srvSock.RemoteEndPoint as IPEndPoint, cbf);
		SetFieldSafe(c3, sc, "m_cipaddr", srvSock.LocalEndPoint as IPEndPoint, cbf);
		SetFieldSafe(c3, sc, "m_dcTimer", new Stopwatch(), cbf);
		SetFieldSafe(c3, sc, "cansend", new ManualResetEvent(false), cbf);
		SetFieldSafe(c3, sc, "sendblock", new ManualResetEvent(true), cbf);
		SetFieldSafe(c3, sc, "m_IncomingPackets", new ConcurrentQueue<RCLibrary.Core.Networking.IPacket>(), cbf);
		FieldInfo outF = c3.GetField("m_OutgoingPackets", cbf);
		if (outF != null) outF.SetValue(sc, Activator.CreateInstance(outF.FieldType));
		FieldInfo unfF = c3.GetField("m_UnfinishedPacket", cbf);
		if (unfF != null) unfF.SetValue(sc, Activator.CreateInstance(unfF.FieldType, true));
		SetFieldSafe(c3, sc, "xor", (byte)173, cbf);
		SetFieldSafe(c3, sc, "_reuseSock", false, cbf);
		SetFieldSafe(c3, sc, "_disconnecting", false, cbf);
		SetFieldSafe(c3, sc, "m_Disconnected", false, cbf);
		SetFieldSafe(c3, sc, "is_recieving", true, cbf);
		SetFieldSafe(c3, sc, "is_sending", true, cbf);
		SetFieldSafe(c3, sc, "dcevent_sent", false, cbf);
		SetFieldSafe(c3, sc, "_thrd", null, cbf);

		Player pl = new Player(sc, itemDat);
		FieldInfo uf = typeof(Player).GetField("m_useracc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (uf != null) uf.SetValue(pl, null);
		pl.CharID = charId;
		pl.CharName = name;
		pl.CurHP = pl.FullHP;
		pl.CurSP = pl.FullSP;
		return pl;
	}

	public static void WirePetGrowthWeights()
	{
		PetData.ResolveGrowthWeightsFunc = delegate(ushort npcId, out int wStr, out int wCon, out int wInt, out int wWis, out int wAgi)
		{
			wStr = 0; wCon = 0; wInt = 0; wWis = 0; wAgi = 0;
			NpcInfo info = NpcDatLoader.Get(npcId);
			if (info == null) return false;
			long sum = (long)info.STR + (long)info.CON + (long)info.INT + (long)info.WIS + (long)info.AGI;
			if (sum <= 0L) return false;
			wStr = (int)info.STR;
			wCon = (int)info.CON;
			wInt = (int)info.INT;
			wWis = (int)info.WIS;
			wAgi = (int)info.AGI;
			return true;
		};
	}

	public static void ConfigureDb(RCLibrary.Core.DataBase db)
	{
		Type t = typeof(RCLibrary.Core.DataBase);
		BindingFlags bf = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
		t.GetField("ServerIP", bf).SetValue(db, "127.0.0.1");
		FieldInfo portF = t.GetField("Port", bf);
		portF.SetValue(db, Convert.ChangeType(3306, portF.FieldType));
		t.GetField("DB", bf).SetValue(db, "wlo");
		t.GetField("User", bf).SetValue(db, "wlodbadmin");
		t.GetField("Pass", bf).SetValue(db, "0penf1r3");
		FieldInfo stField = t.GetField("ServType", bf);
		if (stField != null)
		{
			string[] names = Enum.GetNames(stField.FieldType);
			string match = Array.Find(names, delegate(string n) { return n.IndexOf("My", StringComparison.OrdinalIgnoreCase) >= 0; });
			if (match != null) stField.SetValue(db, Enum.Parse(stField.FieldType, match));
		}
	}
}
