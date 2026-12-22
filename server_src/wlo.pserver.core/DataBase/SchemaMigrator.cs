using System;
using System.Collections.Generic;
using RCLibrary.Core;

namespace DataBase
{
	public sealed class MigrationStep
	{
		public string Id;
		public string Description;
		public string MySqlSql;
		public string SqliteSql;
		public bool IgnoreError;

		public MigrationStep(string id, string description, string mySqlSql, string sqliteSql, bool ignoreError)
		{
			Id = id;
			Description = description;
			MySqlSql = mySqlSql;
			SqliteSql = sqliteSql;
			IgnoreError = ignoreError;
		}
	}

	/// <summary>Centralized idempotent schema migrations for extension tables/columns.</summary>
	public static class SchemaMigrator
	{
		private static readonly List<MigrationStep> Migrations = new List<MigrationStep>
		{
			new MigrationStep(
				"001_chartentitems_table",
				"Ensure chartentitems table exists",
				"CREATE TABLE IF NOT EXISTS chartentitems (id INT NOT NULL AUTO_INCREMENT PRIMARY KEY, charID INT NOT NULL, slotIdx SMALLINT NOT NULL, itemID SMALLINT UNSIGNED NOT NULL, x SMALLINT UNSIGNED NOT NULL, y SMALLINT UNSIGNED NOT NULL, z SMALLINT UNSIGNED NOT NULL, rotate TINYINT NOT NULL, floor TINYINT NOT NULL, parentSlot SMALLINT NOT NULL DEFAULT 0, INDEX idx_chartentitems_char (charID)) ENGINE=InnoDB DEFAULT CHARSET=utf8;",
				"CREATE TABLE IF NOT EXISTS chartentitems (id INTEGER PRIMARY KEY AUTOINCREMENT, charID INTEGER NOT NULL, slotIdx INTEGER NOT NULL, itemID INTEGER NOT NULL, x INTEGER NOT NULL, y INTEGER NOT NULL, z INTEGER NOT NULL, rotate INTEGER NOT NULL, floor INTEGER NOT NULL, parentSlot INTEGER NOT NULL DEFAULT 0);",
				false),
			new MigrationStep(
				"002_chartentitems_parentSlot",
				"Ensure chartentitems.parentSlot column exists",
				"ALTER TABLE chartentitems ADD COLUMN parentSlot SMALLINT NOT NULL DEFAULT 0;",
				"ALTER TABLE chartentitems ADD COLUMN parentSlot INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"003_charpets_table",
				"Ensure charpets table exists",
				"CREATE TABLE IF NOT EXISTS charpets (charID INT NOT NULL, slot TINYINT UNSIGNED NOT NULL, npcID INT UNSIGNED NOT NULL, name VARCHAR(32) NOT NULL DEFAULT '', level TINYINT UNSIGNED NOT NULL DEFAULT 1, totalExp BIGINT NOT NULL DEFAULT 0, curHP INT NOT NULL DEFAULT 100, curSP INT NOT NULL DEFAULT 50, str SMALLINT UNSIGNED NOT NULL DEFAULT 1, con SMALLINT UNSIGNED NOT NULL DEFAULT 1, intel SMALLINT UNSIGNED NOT NULL DEFAULT 1, wis SMALLINT UNSIGNED NOT NULL DEFAULT 1, agi SMALLINT UNSIGNED NOT NULL DEFAULT 1, element TINYINT UNSIGNED NOT NULL DEFAULT 0, amity TINYINT UNSIGNED NOT NULL DEFAULT 60, isActive TINYINT UNSIGNED NOT NULL DEFAULT 0, equips VARCHAR(512) NOT NULL DEFAULT '', potential TINYINT UNSIGNED NOT NULL DEFAULT 0, skillPoints SMALLINT UNSIGNED NOT NULL DEFAULT 0, reborn TINYINT UNSIGNED NOT NULL DEFAULT 0, job TINYINT UNSIGNED NOT NULL DEFAULT 0, skills VARCHAR(128) NOT NULL DEFAULT '', snackCount SMALLINT UNSIGNED NOT NULL DEFAULT 0, PRIMARY KEY (charID, slot)) ENGINE=InnoDB DEFAULT CHARSET=utf8;",
				"CREATE TABLE IF NOT EXISTS charpets (charID INTEGER NOT NULL, slot INTEGER NOT NULL, npcID INTEGER NOT NULL, name TEXT NOT NULL DEFAULT '', level INTEGER NOT NULL DEFAULT 1, totalExp INTEGER NOT NULL DEFAULT 0, curHP INTEGER NOT NULL DEFAULT 100, curSP INTEGER NOT NULL DEFAULT 50, str INTEGER NOT NULL DEFAULT 1, con INTEGER NOT NULL DEFAULT 1, intel INTEGER NOT NULL DEFAULT 1, wis INTEGER NOT NULL DEFAULT 1, agi INTEGER NOT NULL DEFAULT 1, element INTEGER NOT NULL DEFAULT 0, amity INTEGER NOT NULL DEFAULT 60, isActive INTEGER NOT NULL DEFAULT 0, equips TEXT NOT NULL DEFAULT '', potential INTEGER NOT NULL DEFAULT 0, skillPoints INTEGER NOT NULL DEFAULT 0, reborn INTEGER NOT NULL DEFAULT 0, job INTEGER NOT NULL DEFAULT 0, skills TEXT NOT NULL DEFAULT '', snackCount INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (charID, slot));",
				false),
			new MigrationStep(
				"004_charpets_equips",
				"Ensure charpets.equips column exists",
				"ALTER TABLE charpets ADD COLUMN equips VARCHAR(512) NOT NULL DEFAULT '';",
				"ALTER TABLE charpets ADD COLUMN equips TEXT NOT NULL DEFAULT '';",
				true),
			new MigrationStep(
				"005_charskills_table",
				"Ensure charskills table exists",
				"CREATE TABLE IF NOT EXISTS charskills (charID INT NOT NULL, skillID SMALLINT UNSIGNED NOT NULL, level TINYINT UNSIGNED NOT NULL DEFAULT 1, exp INT UNSIGNED NOT NULL DEFAULT 0, PRIMARY KEY (charID, skillID)) ENGINE=InnoDB DEFAULT CHARSET=utf8;",
				"CREATE TABLE IF NOT EXISTS charskills (charID INTEGER NOT NULL, skillID INTEGER NOT NULL, level INTEGER NOT NULL DEFAULT 1, exp INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (charID, skillID));",
				false),
			new MigrationStep(
				"006_charpets_potential",
				"Ensure charpets.potential column exists",
				"ALTER TABLE charpets ADD COLUMN potential TINYINT UNSIGNED NOT NULL DEFAULT 0;",
				"ALTER TABLE charpets ADD COLUMN potential INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"007_charpets_skillpoints",
				"Ensure charpets.skillPoints column exists",
				"ALTER TABLE charpets ADD COLUMN skillPoints SMALLINT UNSIGNED NOT NULL DEFAULT 0;",
				"ALTER TABLE charpets ADD COLUMN skillPoints INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"008_charpets_reborn",
				"Ensure charpets.reborn column exists",
				"ALTER TABLE charpets ADD COLUMN reborn TINYINT UNSIGNED NOT NULL DEFAULT 0;",
				"ALTER TABLE charpets ADD COLUMN reborn INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"009_charpets_job",
				"Ensure charpets.job column exists",
				"ALTER TABLE charpets ADD COLUMN job TINYINT UNSIGNED NOT NULL DEFAULT 0;",
				"ALTER TABLE charpets ADD COLUMN job INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"010_charpets_skills",
				"Ensure charpets.skills column exists",
				"ALTER TABLE charpets ADD COLUMN skills VARCHAR(128) NOT NULL DEFAULT '';",
				"ALTER TABLE charpets ADD COLUMN skills TEXT NOT NULL DEFAULT '';",
				true),
			new MigrationStep(
				"011_characters_record_map",
				"Ensure characters.record_map column exists",
				"ALTER TABLE characters ADD COLUMN record_map INT NOT NULL DEFAULT 0;",
				"ALTER TABLE characters ADD COLUMN record_map INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"012_characters_record_x",
				"Ensure characters.record_x column exists",
				"ALTER TABLE characters ADD COLUMN record_x INT NOT NULL DEFAULT 0;",
				"ALTER TABLE characters ADD COLUMN record_x INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"013_characters_record_y",
				"Ensure characters.record_y column exists",
				"ALTER TABLE characters ADD COLUMN record_y INT NOT NULL DEFAULT 0;",
				"ALTER TABLE characters ADD COLUMN record_y INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"014_characters_bank_gold",
				"Ensure characters.bankGold column exists",
				"ALTER TABLE characters ADD COLUMN bankGold INT UNSIGNED NOT NULL DEFAULT 0;",
				"ALTER TABLE characters ADD COLUMN bankGold INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"015_inventory_charge",
				"Ensure inventory.charge column exists",
				"ALTER TABLE inventory ADD COLUMN charge INT NOT NULL DEFAULT 0;",
				"ALTER TABLE inventory ADD COLUMN charge INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"016_stats_statusup_bigint",
				"Widen stats.StatusUp to BIGINT for reborn Lv.192+ TotalExp",
				"ALTER TABLE stats MODIFY COLUMN StatusUp BIGINT NOT NULL DEFAULT 0;",
				"",
				true),
			new MigrationStep(
				"017_chartentitems_slot_smallint",
				"Widen chartentitems.slotIdx and parentSlot to SMALLINT for 128+ furniture items",
				"ALTER TABLE chartentitems MODIFY COLUMN slotIdx SMALLINT NOT NULL, MODIFY COLUMN parentSlot SMALLINT NOT NULL DEFAULT 0;",
				"",
				true),
			new MigrationStep(
				"018_charpets_equips_varchar512",
				"Widen charpets.equips to VARCHAR(512) for 6 fully forged/socketed/sewn equips",
				"ALTER TABLE charpets MODIFY COLUMN equips VARCHAR(512) NOT NULL DEFAULT '';",
				"",
				true),
			new MigrationStep(
				"019_charpetstorage_equips_varchar512",
				"Widen charpetstorage.equips to VARCHAR(512) for 6 fully forged/socketed/sewn equips",
				"ALTER TABLE charpetstorage MODIFY COLUMN equips VARCHAR(512) NOT NULL DEFAULT '';",
				"",
				true),
			new MigrationStep(
				"020_chartentstorage_charge",
				"Add charge column to chartentstorage for HP/SP canister remaining capacity",
				"ALTER TABLE chartentstorage ADD COLUMN charge INT NOT NULL DEFAULT 0;",
				"ALTER TABLE chartentstorage ADD COLUMN charge INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"021_charstate_table",
				"Create charstate KV table for persistent per-character state (packaged gifts, capsule vehicles, costumes, timed guards)",
				"CREATE TABLE IF NOT EXISTS charstate (charID INT UNSIGNED NOT NULL, stateKey VARCHAR(64) NOT NULL, stateVal TEXT NOT NULL, PRIMARY KEY (charID, stateKey)) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;",
				"CREATE TABLE IF NOT EXISTS charstate (charID INTEGER NOT NULL, stateKey TEXT NOT NULL, stateVal TEXT NOT NULL, PRIMARY KEY (charID, stateKey));",
				true),
			new MigrationStep(
				"022_charpets_snack_count",
				"Add snackCount column to charpets for companion enhancement snack cap (1200)",
				"ALTER TABLE charpets ADD COLUMN snackCount SMALLINT UNSIGNED NOT NULL DEFAULT 0;",
				"ALTER TABLE charpets ADD COLUMN snackCount INTEGER NOT NULL DEFAULT 0;",
				true),
			new MigrationStep(
				"023_charpetstorage_snack_count",
				"Add snackCount column to charpetstorage for companion enhancement snack cap (1200)",
				"ALTER TABLE charpetstorage ADD COLUMN snackCount SMALLINT UNSIGNED NOT NULL DEFAULT 0;",
				"ALTER TABLE charpetstorage ADD COLUMN snackCount INTEGER NOT NULL DEFAULT 0;",
				true)
		};

		public static int StepCount
		{
			get { return Migrations.Count; }
		}

		public static void RunAll(RCLibrary.Core.DataBase db, bool isMySql)
		{
			if (db == null) return;
			for (int i = 0; i < Migrations.Count; i++)
			{
				ExecuteStep(db, isMySql, Migrations[i]);
			}
		}

		public static void RunStep(RCLibrary.Core.DataBase db, bool isMySql, string id)
		{
			if (db == null || string.IsNullOrEmpty(id)) return;
			for (int i = 0; i < Migrations.Count; i++)
			{
				if (string.Equals(Migrations[i].Id, id, StringComparison.Ordinal))
				{
					ExecuteStep(db, isMySql, Migrations[i]);
					return;
				}
			}
		}

		private static void ExecuteStep(RCLibrary.Core.DataBase db, bool isMySql, MigrationStep step)
		{
			string sql = isMySql ? step.MySqlSql : step.SqliteSql;
			if (string.IsNullOrEmpty(sql)) return;
			try
			{
				db.ExecuteNonQuery(sql);
			}
			catch
			{
				if (!step.IgnoreError) throw;
			}
		}
	}
}
