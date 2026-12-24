using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement;
using UnityEngine.ResourceManagement.AsyncOperations;

public static class FullGameBootstrap
{
	private static bool s_Initialized;
	private static int s_RewindLogCount;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	public static void Init()
	{
		if (s_Initialized)
		{
			return;
		}
		s_Initialized = true;
		try
		{
			PlayerPrefs.SetInt("dataConsentPopupShown", 1);
		}
		catch
		{
		}
		try
		{
			SetupRewindHandlers();
		}
		catch (Exception ex)
		{
			Debug.LogWarning("FullGameBootstrap: Rewind handler setup failed: " + ex);
		}
		try
		{
			SetupLocalization();
		}
		catch (Exception ex)
		{
			Debug.LogError("FullGameBootstrap: localization setup failed: " + ex);
		}
	}

	private static void SetupRewindHandlers()
	{
		Action<string> handler = delegate(string what)
		{
			if (s_RewindLogCount < 60)
			{
				s_RewindLogCount++;
				Debug.LogWarning("Recovered-code gap hit: " + what);
			}
		};
		foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
		{
			Type t = asm.GetType("__Rewind", false);
			if (t == null)
			{
				continue;
			}
			FieldInfo h = t.GetField("Handler", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			if (h != null && h.GetValue(null) == null)
			{
				h.SetValue(null, handler);
			}
		}
	}

	private static void SetupLocalization()
	{
		TextAsset asset = Resources.Load<TextAsset>("full_localization");
		if (asset == null)
		{
			Debug.LogError("FullGameBootstrap: full_localization.txt not found in Resources");
			return;
		}

		Locale english = ScriptableObject.CreateInstance<Locale>();
		english.name = "English (en)";
		english.Identifier = new LocaleIdentifier("en");

		Dictionary<string, string> uiValues = new Dictionary<string, string>();
		Dictionary<string, string> uiIds = new Dictionary<string, string>();
		Dictionary<string, long> uiKeyIds = new Dictionary<string, long>();
		Dictionary<string, long> assetKeyIds = new Dictionary<string, long>();

		string[] lines = asset.text.Split('\n');
		foreach (string raw in lines)
		{
			string line = raw.TrimEnd('\r');
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}
			string[] p = line.Split('\t');
			if (p.Length < 4)
			{
				continue;
			}
			string kind = p[0];
			string table = p[1];
			string key = p[2];
			string value;
			try
			{
				value = Encoding.UTF8.GetString(Convert.FromBase64String(p[3]));
			}
			catch
			{
				continue;
			}
			if (table == "UI")
			{
				if (kind == "K") uiValues[key] = value;
				else if (kind == "I") uiIds[key] = value;
				else if (kind == "S" && long.TryParse(value, out long id)) uiKeyIds[key] = id;
			}
			else if (table == "AssetTable")
			{
				if (kind == "S" && long.TryParse(value, out long id)) assetKeyIds[key] = id;
			}
		}

		SharedTableData uiShared = ScriptableObject.CreateInstance<SharedTableData>();
		uiShared.name = "UI Shared Data";
		uiShared.TableCollectionName = "UI";
		SetSharedGuid(uiShared, new Guid("8f4d7235ab4f5644981ae2170cfd4813"));
		StringTable uiTable = ScriptableObject.CreateInstance<StringTable>();
		uiTable.name = "UI_en";
		uiTable.SharedData = uiShared;
		uiTable.LocaleIdentifier = english.Identifier;
		AddEntries(uiTable, uiShared, uiKeyIds, uiValues, uiIds);

		SharedTableData assetShared = ScriptableObject.CreateInstance<SharedTableData>();
		assetShared.name = "AssetTable Shared Data";
		assetShared.TableCollectionName = "AssetTable";
		SetSharedGuid(assetShared, new Guid("d3431f1a4f2e28840977cc451c2e3af8"));
		foreach (KeyValuePair<string, long> kv in assetKeyIds)
		{
			try
			{
				if (assetShared.GetId(kv.Key) == 0)
				{
					assetShared.AddKey(kv.Key, kv.Value);
				}
			}
			catch (Exception ex)
			{
				Debug.LogWarning("FullGameBootstrap: asset shared key " + kv.Key + ": " + ex.Message);
			}
		}
		AssetTable assetTable = ScriptableObject.CreateInstance<AssetTable>();
		assetTable.name = "AssetTable_en";
		assetTable.SharedData = assetShared;
		assetTable.LocaleIdentifier = english.Identifier;

		LocalizationSettings settings = ScriptableObject.CreateInstance<LocalizationSettings>();
		settings.name = "Full Game Localization Settings";
		LocalizationSettings.Instance = settings;
		LocalizationSettings.PreloadBehavior = PreloadBehavior.NoPreloading;

		FullGameLocalesProvider locales = new FullGameLocalesProvider();
		locales.AddLocale(english);
		settings.SetAvailableLocales(locales);

		FullGameTableProvider provider = new FullGameTableProvider(uiTable, assetTable);
		LocalizedStringDatabase stringDb = settings.GetStringDatabase();
		stringDb.TableProvider = provider;
		stringDb.DefaultTable = "UI";
		LocalizedAssetDatabase assetDb = settings.GetAssetDatabase();
		assetDb.TableProvider = provider;
		assetDb.DefaultTable = "AssetTable";

		Action<Locale> registerTables = delegate(Locale locale)
		{
			SeedTable(stringDb, uiTable);
			SeedTable(assetDb, assetTable);
		};

		settings.SetSelectedLocale(english);
		// Selecting a locale clears the database table caches, so seed the tables after it and again on every locale change.
		registerTables(english);
		settings.OnSelectedLocaleChanged += registerTables;
		Debug.Log("FullGameBootstrap: localization configured (UI keys=" + uiValues.Count + ", UI ids=" + uiIds.Count + ")");
	}

	private static void SetSharedGuid(SharedTableData shared, Guid guid)
	{
		PropertyInfo p = typeof(SharedTableData).GetProperty("TableCollectionNameGuid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (p != null && p.CanWrite)
		{
			p.SetValue(shared, guid);
		}
	}

	private static void AddEntries(StringTable table, SharedTableData shared, Dictionary<string, long> keyIds, Dictionary<string, string> valuesByKey, Dictionary<string, string> valuesById)
	{
		HashSet<long> usedIds = new HashSet<long>();
		foreach (KeyValuePair<string, long> kv in keyIds)
		{
			try
			{
				if (shared.GetId(kv.Key) == 0)
				{
					shared.AddKey(kv.Key, kv.Value);
					usedIds.Add(kv.Value);
				}
			}
			catch (Exception ex)
			{
				Debug.LogWarning("FullGameBootstrap: shared key " + kv.Key + ": " + ex.Message);
			}
		}
		foreach (KeyValuePair<string, string> kv in valuesByKey)
		{
			try
			{
				table.AddEntry(kv.Key, kv.Value);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("FullGameBootstrap: UI key " + kv.Key + ": " + ex.Message);
			}
		}
		foreach (KeyValuePair<string, string> kv in valuesById)
		{
			if (long.TryParse(kv.Key, out long id) && !usedIds.Contains(id))
			{
				try
				{
					table.AddEntry(id, kv.Value);
				}
				catch
				{
				}
			}
		}
	}

	private static readonly Dictionary<Type, MethodInfo> s_RegisterTableMethods = new Dictionary<Type, MethodInfo>();
	private static MethodInfo s_CreateCompletedOperation;

	// Put the finished tables into the database cache (name, GUID and shared-table-data lookups) so localized strings resolve
	// immediately, without waiting for Addressables initialization or blocking synchronous loads (not supported on WebGL).
	private static void SeedTable(object database, LocalizationTable table)
	{
		try
		{
			Type dbType = database.GetType();
			MethodInfo register;
			if (!s_RegisterTableMethods.TryGetValue(dbType, out register))
			{
				for (Type t = dbType; t != null && register == null; t = t.BaseType)
				{
					register = t.GetMethod("RegisterCompletedTableOperation", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				}
				s_RegisterTableMethods[dbType] = register;
			}
			if (register == null)
			{
				Debug.LogWarning("FullGameBootstrap: RegisterCompletedTableOperation not found on " + dbType);
				return;
			}
			if (s_CreateCompletedOperation == null)
			{
				foreach (MethodInfo mi in typeof(ResourceManager).GetMethods(BindingFlags.Instance | BindingFlags.Public))
				{
					if (mi.Name == "CreateCompletedOperation" && mi.IsGenericMethodDefinition && mi.GetGenericArguments().Length == 1)
					{
						ParameterInfo[] ps = mi.GetParameters();
						if (ps.Length == 2 && ps[0].ParameterType.IsGenericParameter && ps[1].ParameterType == typeof(string))
						{
							s_CreateCompletedOperation = mi;
							break;
						}
					}
				}
			}
			if (s_CreateCompletedOperation == null)
			{
				Debug.LogWarning("FullGameBootstrap: CreateCompletedOperation not found");
				return;
			}
			object handle = s_CreateCompletedOperation.MakeGenericMethod(table.GetType()).Invoke(Addressables.ResourceManager, new object[] { table, null });
			register.Invoke(database, new object[] { handle });
		}
		catch (Exception ex)
		{
			Debug.LogWarning("FullGameBootstrap: SeedTable " + table.name + ": " + ex.Message);
		}
	}
}

public class FullGameLocalesProvider : ILocalesProvider
{
	private readonly List<Locale> m_Locales = new List<Locale>();

	public List<Locale> Locales => m_Locales;

	public Locale GetLocale(LocaleIdentifier id)
	{
		foreach (Locale locale in m_Locales)
		{
			if (locale != null && locale.Identifier == id)
			{
				return locale;
			}
		}
		return null;
	}

	public void AddLocale(Locale locale)
	{
		m_Locales.Add(locale);
	}

	public bool RemoveLocale(Locale locale)
	{
		return m_Locales.Remove(locale);
	}
}

public class FullGameTableProvider : ITableProvider
{
	private readonly StringTable m_StringTable;
	private readonly AssetTable m_AssetTable;

	public FullGameTableProvider(StringTable stringTable, AssetTable assetTable)
	{
		m_StringTable = stringTable;
		m_AssetTable = assetTable;
	}

	public AsyncOperationHandle<TTable> ProvideTableAsync<TTable>(string tableCollectionName, Locale locale) where TTable : LocalizationTable
	{
		if (typeof(TTable) == typeof(StringTable) && tableCollectionName == "UI" && m_StringTable != null)
		{
			return Addressables.ResourceManager.CreateCompletedOperation(m_StringTable as TTable, null);
		}
		if (typeof(TTable) == typeof(AssetTable) && tableCollectionName == "AssetTable" && m_AssetTable != null)
		{
			return Addressables.ResourceManager.CreateCompletedOperation(m_AssetTable as TTable, null);
		}
		return default(AsyncOperationHandle<TTable>);
	}
}
