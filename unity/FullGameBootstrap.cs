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
	private static readonly Dictionary<string, StringTable> s_StringTables = new Dictionary<string, StringTable>();
	private static readonly Dictionary<string, AssetTable> s_AssetTables = new Dictionary<string, AssetTable>();
	private static readonly string s_DefaultCode = "en";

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

	private sealed class LocaleInfo
	{
		public string Code;
		public string Name;
		public int SortOrder;
	}

	[Serializable]
	private sealed class LocaleNameJson
	{
		public string name;
	}

	private static string DecodeValue(string base64)
	{
		try
		{
			return Encoding.UTF8.GetString(Convert.FromBase64String(base64));
		}
		catch
		{
			return "";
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

		s_StringTables.Clear();
		s_AssetTables.Clear();

		Dictionary<string, long> uiKeyIds = new Dictionary<string, long>();
		Dictionary<string, long> assetKeyIds = new Dictionary<string, long>();
		List<LocaleInfo> localeInfos = new List<LocaleInfo>();
		Dictionary<string, Dictionary<string, string>> valuesByLocaleKey = new Dictionary<string, Dictionary<string, string>>();
		Dictionary<string, Dictionary<string, string>> valuesByLocaleId = new Dictionary<string, Dictionary<string, string>>();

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
			if (kind == "S" && p.Length >= 4)
			{
				string tableName = p[1];
				string key = p[2];
				string decoded = DecodeValue(p[3]);
				if (tableName == "UI" && long.TryParse(decoded, out long id))
				{
					uiKeyIds[key] = id;
				}
				else if (tableName == "AssetTable" && long.TryParse(decoded, out id))
				{
					assetKeyIds[key] = id;
				}
			}
			else if (kind == "L" && p.Length >= 4)
			{
				LocaleInfo info = new LocaleInfo();
				info.Code = p[1];
				info.Name = DecodeValue(p[2]);
				int.TryParse(p[3], out info.SortOrder);
				localeInfos.Add(info);
			}
			else if (kind == "T" && p.Length >= 5)
			{
				string code = p[2];
				string key = p[3];
				string value = DecodeValue(p[4]);
				Dictionary<string, string> dict;
				if (!valuesByLocaleKey.TryGetValue(code, out dict))
				{
					dict = new Dictionary<string, string>();
					valuesByLocaleKey[code] = dict;
				}
				dict[key] = value;
			}
			else if (kind == "U" && p.Length >= 5)
			{
				string code = p[2];
				string id = p[3];
				string value = DecodeValue(p[4]);
				Dictionary<string, string> dict;
				if (!valuesByLocaleId.TryGetValue(code, out dict))
				{
					dict = new Dictionary<string, string>();
					valuesByLocaleId[code] = dict;
				}
				dict[id] = value;
			}
		}

		if (localeInfos.Count == 0)
		{
			Debug.LogError("FullGameBootstrap: no locales found in full_localization.txt");
			return;
		}
		localeInfos.Sort(delegate(LocaleInfo a, LocaleInfo b)
		{
			bool aEn = a.Code == s_DefaultCode;
			bool bEn = b.Code == s_DefaultCode;
			if (aEn != bEn)
			{
				return aEn ? -1 : 1;
			}
			return string.Compare(a.Name, b.Name, StringComparison.Ordinal);
		});

		SharedTableData uiShared = ScriptableObject.CreateInstance<SharedTableData>();
		uiShared.name = "UI Shared Data";
		uiShared.TableCollectionName = "UI";
		SetSharedGuid(uiShared, new Guid("8f4d7235ab4f5644981ae2170cfd4813"));
		HashSet<long> uiSharedIds = new HashSet<long>();
		foreach (KeyValuePair<string, long> kv in uiKeyIds)
		{
			try
			{
				if (uiShared.GetId(kv.Key) == 0)
				{
					uiShared.AddKey(kv.Key, kv.Value);
				}
				uiSharedIds.Add(kv.Value);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("FullGameBootstrap: UI shared key " + kv.Key + ": " + ex.Message);
			}
		}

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

		Dictionary<string, string> enByKey;
		if (!valuesByLocaleKey.TryGetValue(s_DefaultCode, out enByKey))
		{
			enByKey = new Dictionary<string, string>();
		}
		Dictionary<string, string> enById;
		if (!valuesByLocaleId.TryGetValue(s_DefaultCode, out enById))
		{
			enById = new Dictionary<string, string>();
		}

		FullGameLocalesProvider locales = new FullGameLocalesProvider();
		Locale startLocale = null;
		string startCode = PlayerPrefs.GetString("selected-locale", "");
		if (string.IsNullOrEmpty(startCode))
		{
			startCode = SystemLocaleCode();
		}
		bool startCodeKnown = false;
		foreach (LocaleInfo info in localeInfos)
		{
			if (info.Code == startCode)
			{
				startCodeKnown = true;
			}
		}
		if (!startCodeKnown)
		{
			startCode = s_DefaultCode;
		}

		foreach (LocaleInfo info in localeInfos)
		{
			Locale locale = ScriptableObject.CreateInstance<Locale>();
			locale.name = info.Name;
			locale.Identifier = new LocaleIdentifier(info.Code);
			locales.AddLocale(locale);

			StringTable uiTable = ScriptableObject.CreateInstance<StringTable>();
			uiTable.name = "UI_" + info.Code;
			uiTable.SharedData = uiShared;
			uiTable.LocaleIdentifier = locale.Identifier;
			Dictionary<string, string> byKey;
			valuesByLocaleKey.TryGetValue(info.Code, out byKey);
			foreach (KeyValuePair<string, long> kv in uiKeyIds)
			{
				string value = null;
				if (byKey != null)
				{
					byKey.TryGetValue(kv.Key, out value);
				}
				if (string.IsNullOrEmpty(value))
				{
					enByKey.TryGetValue(kv.Key, out value);
				}
				if (value == null)
				{
					value = "";
				}
				try
				{
					uiTable.AddEntry(kv.Key, value);
				}
				catch (Exception ex)
				{
					Debug.LogWarning("FullGameBootstrap: UI key " + kv.Key + " (" + info.Code + "): " + ex.Message);
				}
			}
			Dictionary<string, string> byId;
			valuesByLocaleId.TryGetValue(info.Code, out byId);
			if (byId != null)
			{
				foreach (KeyValuePair<string, string> kv in byId)
				{
					if (!long.TryParse(kv.Key, out long id) || uiSharedIds.Contains(id))
					{
						continue;
					}
					string value = kv.Value;
					if (string.IsNullOrEmpty(value))
					{
						enById.TryGetValue(kv.Key, out value);
					}
					if (value == null)
					{
						continue;
					}
					try
					{
						uiTable.AddEntry(id, value);
					}
					catch
					{
					}
				}
			}
			s_StringTables[info.Code] = uiTable;

			AssetTable assetTable = ScriptableObject.CreateInstance<AssetTable>();
			assetTable.name = "AssetTable_" + info.Code;
			assetTable.SharedData = assetShared;
			assetTable.LocaleIdentifier = locale.Identifier;
			s_AssetTables[info.Code] = assetTable;

			if (info.Code == startCode)
			{
				startLocale = locale;
			}
		}

		if (startLocale == null)
		{
			startCode = s_DefaultCode;
			startLocale = locales.Locales[0];
		}

		LocalizationSettings settings = ScriptableObject.CreateInstance<LocalizationSettings>();
		settings.name = "Full Game Localization Settings";
		LocalizationSettings.Instance = settings;
		LocalizationSettings.PreloadBehavior = PreloadBehavior.NoPreloading;
		settings.SetAvailableLocales(locales);

		FullGameTableProvider provider = new FullGameTableProvider(s_StringTables, s_AssetTables, s_DefaultCode);
		LocalizedStringDatabase stringDb = settings.GetStringDatabase();
		stringDb.TableProvider = provider;
		stringDb.DefaultTable = "UI";
		LocalizedAssetDatabase assetDb = settings.GetAssetDatabase();
		assetDb.TableProvider = provider;
		assetDb.DefaultTable = "AssetTable";

		Action<Locale> registerTables = delegate(Locale locale)
		{
			if (locale == null)
			{
				return;
			}
			string code = locale.Identifier.Code;
			StringTable st;
			if (s_StringTables.TryGetValue(code, out st))
			{
				SeedTable(stringDb, st);
			}
			AssetTable at;
			if (s_AssetTables.TryGetValue(code, out at))
			{
				SeedTable(assetDb, at);
			}
		};

		settings.OnSelectedLocaleChanged += registerTables;
		settings.SetSelectedLocale(startLocale);
		// Selecting a locale clears the database table caches, so seed the tables after it and again on every locale change.
		registerTables(startLocale);
		Debug.Log("FullGameBootstrap: localization configured (locales=" + localeInfos.Count + ", UI keys=" + uiKeyIds.Count + ", starting=" + startCode + ")");
	}

	private static string SystemLocaleCode()
	{
		switch (Application.systemLanguage)
		{
		case SystemLanguage.Chinese:
		case SystemLanguage.ChineseSimplified:
			return "zh-Hans";
		case SystemLanguage.ChineseTraditional:
			return "zh-Hant";
		case SystemLanguage.Czech:
			return "cs";
		case SystemLanguage.Dutch:
			return "nl";
		case SystemLanguage.French:
			return "fr";
		case SystemLanguage.German:
			return "de";
		case SystemLanguage.Japanese:
			return "ja";
		case SystemLanguage.Korean:
			return "ko";
		case SystemLanguage.Polish:
			return "pl";
		case SystemLanguage.Portuguese:
			return "pt-BR";
		case SystemLanguage.Romanian:
			return "ro";
		case SystemLanguage.Russian:
			return "ru";
		case SystemLanguage.Spanish:
			return "es";
		case SystemLanguage.Turkish:
			return "tr";
		case SystemLanguage.Ukrainian:
			return "uk";
		case SystemLanguage.Vietnamese:
			return "vi";
		default:
			return s_DefaultCode;
		}
	}

	private static void SetSharedGuid(SharedTableData shared, Guid guid)
	{
		PropertyInfo p = typeof(SharedTableData).GetProperty("TableCollectionNameGuid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (p != null && p.CanWrite)
		{
			p.SetValue(shared, guid);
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
	private readonly Dictionary<string, StringTable> m_StringTables;
	private readonly Dictionary<string, AssetTable> m_AssetTables;
	private readonly string m_DefaultCode;

	public FullGameTableProvider(Dictionary<string, StringTable> stringTables, Dictionary<string, AssetTable> assetTables, string defaultCode)
	{
		m_StringTables = stringTables;
		m_AssetTables = assetTables;
		m_DefaultCode = defaultCode;
	}

	private static T Lookup<T>(Dictionary<string, T> tables, string code, string defaultCode) where T : class
	{
		T table;
		if (!string.IsNullOrEmpty(code) && tables.TryGetValue(code, out table))
		{
			return table;
		}
		if (tables.TryGetValue(defaultCode, out table))
		{
			return table;
		}
		foreach (T value in tables.Values)
		{
			return value;
		}
		return null;
	}

	public AsyncOperationHandle<TTable> ProvideTableAsync<TTable>(string tableCollectionName, Locale locale) where TTable : LocalizationTable
	{
		string code = (locale != null) ? locale.Identifier.Code : null;
		if (typeof(TTable) == typeof(StringTable) && tableCollectionName == "UI")
		{
			StringTable table = Lookup(m_StringTables, code, m_DefaultCode);
			if (table != null)
			{
				return Addressables.ResourceManager.CreateCompletedOperation(table as TTable, null);
			}
		}
		if (typeof(TTable) == typeof(AssetTable) && tableCollectionName == "AssetTable")
		{
			AssetTable table = Lookup(m_AssetTables, code, m_DefaultCode);
			if (table != null)
			{
				return Addressables.ResourceManager.CreateCompletedOperation(table as TTable, null);
			}
		}
		return default(AsyncOperationHandle<TTable>);
	}
}
