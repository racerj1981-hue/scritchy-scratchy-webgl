import UnityPy, base64, os, glob

root = "C:/Program Files (x86)/Steam/steamapps/common/Scritchy Scratchy/ScritchyScratchy_Data/StreamingAssets/aa/StandaloneWindows64/"
outs = [
    "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/Resources/full_localization.txt",
    "C:/Users/JWT05/AppData/Local/Temp/ssbuild/Assets/Resources/full_localization.txt",
]


def mb_trees(fn):
    env = UnityPy.load(root + fn)
    for obj in env.objects:
        if obj.type.name == "MonoBehaviour":
            yield obj.read_typetree()


def find_tree(fn, name):
    for t in mb_trees(fn):
        if t.get("m_Name") == name:
            return t
    raise RuntimeError("not found: " + name + " in " + fn)


def b64(value):
    return base64.b64encode(str(value).encode("utf-8")).decode("ascii")


# Shared table data (key -> id) and table GUIDs.
ui_shared = find_tree("localization-assets-shared_assets_all.bundle", "UI Shared Data")
asset_shared = find_tree("localization-assets-shared_assets_all.bundle", "AssetTable Shared Data")
ui_guid = ui_shared["m_TableCollectionNameGuidString"]
asset_guid = asset_shared["m_TableCollectionNameGuidString"]
ui_keys = [(e["m_Key"], e["m_Id"]) for e in ui_shared["m_Entries"]]
ui_key_ids = {kid for _, kid in ui_keys}

# Locale definitions (code, English name, sort order).
locales = []
for t in mb_trees("localization-locales_assets_all.bundle"):
    code = t["m_Identifier"]["m_Code"]
    locales.append((code, t["m_LocaleName"], t.get("m_SortOrder", 10000)))
locales.sort(key=lambda x: (0 if x[0] == "en" else 1, x[1]))

# String tables for every locale.
ui_tables = {}
for path in sorted(glob.glob(root + "localization-string-tables-*.bundle")):
    fn = os.path.basename(path)
    for t in mb_trees(fn):
        name = t.get("m_Name", "")
        if name.startswith("UI_"):
            code = t["m_LocaleId"]["m_Code"]
            ui_tables[code] = {r["m_Id"]: (r.get("m_Localized") or "") for r in t.get("m_TableData", [])}

missing_locales = [code for code, _, _ in locales if code not in ui_tables]
if missing_locales:
    raise RuntimeError("missing string tables for: " + ", ".join(missing_locales))

en_table = ui_tables["en"]
all_ids = set(en_table)
for code in ui_tables:
    all_ids.update(ui_tables[code])
orphan_ids = sorted(all_ids - ui_key_ids)

lines = ["# full game localization (all locales) for the reconstructed WebGL build"]


def add(kind, *cols):
    head = list(cols[:-1])
    value = b64(cols[-1])
    lines.append("\t".join([kind] + head + [value]))


add("G", "GUID", ui_guid, "UI")
add("G", "GUID", asset_guid, "AssetTable")
for key, kid in ui_keys:
    add("S", "UI", key, str(kid))
for e in asset_shared["m_Entries"]:
    add("S", "AssetTable", e["m_Key"], str(e["m_Id"]))
for code, name, sort in locales:
    lines.append("L\t%s\t%s\t%s" % (code, b64(name), sort))

for code, name, sort in locales:
    table = ui_tables[code]
    for key, kid in ui_keys:
        value = table.get(kid)
        if value is None or value == "":
            value = en_table.get(kid, "")
        add("T", "UI", code, key, value)
    for oid in orphan_ids:
        value = table.get(oid)
        if value is None or value == "":
            value = en_table.get(oid, "")
        add("U", "UI", code, str(oid), value)

for out in outs:
    os.makedirs(os.path.dirname(out), exist_ok=True)
    open(out, "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
    print("wrote", out, "lines", len(lines), "bytes", os.path.getsize(out))
print("locales:", [c for c, _, _ in locales])
print("counts:", {k: sum(1 for l in lines[1:] if l.startswith(k + "\t")) for k in ["G", "S", "L", "T", "U"]})
