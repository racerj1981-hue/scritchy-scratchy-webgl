import fs from "fs";

const R = "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/Scenes/";
const check = process.argv.includes("--check");
const backupDir = "C:/Users/JWT05/AppData/Local/Temp/scene_backup_v24/";
if (!check && !fs.existsSync(backupDir)) fs.mkdirSync(backupDir, { recursive: true });

function docRange(t: string, anchor: string): [number, number] | null {
  const key = "--- !u!" ; let pos = 0;
  while (true) {
    const i = t.indexOf(key, pos); if (i < 0) return null;
    let e = t.indexOf("\n--- !u!", i + 4); if (e < 0) e = t.length;
    const header = t.slice(i, t.indexOf("\n", i));
    if (header.endsWith("&" + anchor)) return [i, e];
    pos = e;
  }
}

function editDoc(file: string, anchor: string, fn: (doc: string) => string): boolean {
  const p = R + file;
  let t = fs.readFileSync(p, "utf8").replace(/\r\n/g, "\n");
  const r = docRange(t, anchor);
  if (!r) { console.log("MISSING DOC", file, anchor); return false; }
  const doc = t.slice(r[0], r[1]);
  const nd = fn(doc);
  if (nd === doc) return false;
  if (!check) {
    const bak = backupDir + file;
    if (!fs.existsSync(bak)) fs.writeFileSync(bak, fs.readFileSync(p));
    fs.writeFileSync(p, t.slice(0, r[0]) + nd + t.slice(r[1]));
  }
  return true;
}

function ls(id: string, key: string): string {
  return key;
}

let changes = 0;

// 1. ProgressionManager fields in Game scene (&8192)
{
  const fields = [
    "  progressionBar: {fileID: 6732}",
    "  progressionBarLabel: {fileID: 6189}",
    "  textSpacing: 4",
    "  upgradeShop: {fileID: 180}",
    "  unlockedItemString:",
    "    m_TableReference:",
    "      m_TableCollectionName: GUID:8f4d7235ab4f5644981ae2170cfd4813",
    "    m_TableEntryReference:",
    "      m_KeyId: 11949201858627",
    "      m_Key: Unlocked New Item",
    "    m_FallbackState: 0",
    "    m_WaitForCompletion: 0",
    "    m_LocalVariables: []",
    "  maxedOutString:",
    "    m_TableReference:",
    "      m_TableCollectionName: GUID:8f4d7235ab4f5644981ae2170cfd4813",
    "    m_TableEntryReference:",
    "      m_KeyId: 44127122006016",
    "      m_Key: Upgrade Maxed Out",
    "    m_FallbackState: 0",
    "    m_WaitForCompletion: 0",
    "    m_LocalVariables: []",
    "  catalogNumLabel:",
    "    m_TableReference:",
    "      m_TableCollectionName: GUID:8f4d7235ab4f5644981ae2170cfd4813",
    "    m_TableEntryReference:",
    "      m_KeyId: 27998845014024192",
    "      m_Key: Catalog number label",
    "    m_FallbackState: 0",
    "    m_WaitForCompletion: 0",
    "    m_LocalVariables: []",
    "  upgradesString:",
    "    m_TableReference:",
    "      m_TableCollectionName: GUID:8f4d7235ab4f5644981ae2170cfd4813",
    "    m_TableEntryReference:",
    "      m_KeyId: 11949201858622",
    "      m_Key: Upgrades Title",
    "    m_FallbackState: 0",
    "    m_WaitForCompletion: 0",
    "    m_LocalVariables: []",
  ];
  const ok = editDoc("Game.unity", "8192", (doc) => {
    if (doc.includes("\n  progressionBar:")) return doc;
    const marker = "\n  m_EditorClassIdentifier:";
    const i = doc.indexOf(marker);
    if (i < 0) { console.log("marker not found &8192"); return doc; }
    const at = i + marker.length;
    return doc.slice(0, at) + "\n" + fields.join("\n") + doc.slice(at);
  });
  if (ok) { changes++; console.log((check ? "WOULDFIX" : "FIXED") + " Game &8192 ProgressionManager fields"); }
}

// 2. Pause menu logo (Game GO 1457): deactivate to hide the placeholder grey box (localized logo sprite is not in the WebGL bundles)
{
  const ok = editDoc("Game.unity", "1457", (doc) => {
    if (!doc.startsWith("--- !u!1 &1457\nGameObject:")) return doc;
    if (doc.includes("\n  m_IsActive: 0")) return doc;
    return doc.replace(/\n  m_IsActive: 1(\n|$)/, "\n  m_IsActive: 0$1");
  });
  if (ok) { changes++; console.log((check ? "WOULDFIX" : "FIXED") + " Game GO1457 pause logo hidden"); }
}

// 3. Baked TMP texts in Persistent scene
const textFixes: [string, string, string][] = [
  ["1415", "Export", "Import"],
  ["1457", "Import", "Restore progress"],
  ["1382", "Restore progress", "Deleted saves"],
  ["1348", "Exports / imports save data from clipboard", "Use a code to move your save between devices"],
  ["1430", "Thank you for playing our demo!", "Export save"],
  ["1354", "Thank you for playing our demo!", "Import save"],
  ["1362", "Continue", "Back"],
  ["1375", "Continue", "Import"],
  ["1439", "Continue", "Back"],
];
for (const [anchor, from, to] of textFixes) {
  const ok = editDoc("Persistent.unity", anchor, (doc) => {
    if (doc.includes("  m_text: " + to + "\n") || doc.endsWith("  m_text: " + to)) return doc;
    const oldLine = "  m_text: " + from;
    if (doc.includes(oldLine)) {
      return doc.replace(oldLine, "  m_text: " + to);
    }
    return doc;
  });
  if (ok) { changes++; console.log((check ? "WOULDFIX" : "FIXED") + " Persistent &" + anchor + " text '" + from + "' -> '" + to + "'"); }
}

console.log("changes=" + changes);
