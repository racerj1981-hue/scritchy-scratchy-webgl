// Replaces guessed serialized fields with values recovered from the desktop build's
// raw MonoBehaviour data (level1): EndingManager &9139, SuperJackpotManager &7821,
// TheMachine &8256, ChallengeInfoPanel &8906/&6936, PrestigeManager &8354,
// ProgressionManager &8192. Removes the temporary finalChanceBaked placeholder.
// usage: bun run fix_scenes6.ts [--check]
import { readFileSync, writeFileSync, copyFileSync, existsSync, mkdirSync } from "fs";

const T = "C:/Users/JWT05/AppData/Local/Temp/";
const WS = "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/";
const ONLY_CHECK = process.argv.includes("--check");
const FILE = WS + "Scenes/Game.unity";
const BACKUP = T + "scene_backup_v30/Game.unity";

type Doc = { cls: string; id: string; header: string; lines: string[] };

const rawText = readFileSync(FILE, "utf8").replace(/\r\n/g, "\n");
const lines = rawText.split("\n");
const head: string[] = [];
const docs: Doc[] = [];
let i = 0;
while (i < lines.length && !lines[i].startsWith("--- !u!")) head.push(lines[i++]);
while (i < lines.length) {
  const m = lines[i].match(/^--- !u!(\d+) &(-?\d+)(.*)$/);
  if (!m) { i++; continue; }
  const header = lines[i];
  const body: string[] = [header];
  i++;
  while (i < lines.length && !lines[i].startsWith("--- !u!")) body.push(lines[i++]);
  docs.push({ cls: m[1], id: m[2], header, lines: body });
}
const byId = new Map<string, Doc>();
for (const d of docs) byId.set(d.id, d);

let errors = 0;
const notes: string[] = [];

function setScalar(anchor: string, name: string, value: string) {
  const d = byId.get(anchor);
  if (!d) { console.log("ERR missing doc &" + anchor); errors++; return; }
  const idx = d.lines.findIndex((l) => l.startsWith("  " + name + ":"));
  if (idx < 0) { console.log("ERR &" + anchor + " missing field " + name); errors++; return; }
  const want = "  " + name + ": " + value;
  if (d.lines[idx] !== want) { d.lines[idx] = want; notes.push("&" + anchor + "." + name + " = " + value); }
}

function setRaw(anchor: string, name: string, valueLines: string[]) {
  const d = byId.get(anchor);
  if (!d) { console.log("ERR missing doc &" + anchor); errors++; return; }
  const idx = d.lines.findIndex((l) => l.startsWith("  " + name + ":"));
  if (idx < 0) { console.log("ERR &" + anchor + " missing field " + name); errors++; return; }
  let end = idx + 1;
  while (end < d.lines.length && /^  (- |  )/.test(d.lines[end])) end++;
  const old = d.lines.slice(idx, end);
  if (old.join("\n") === valueLines.join("\n")) return;
  d.lines.splice(idx, end - idx, ...valueLines);
  notes.push("&" + anchor + "." + name + " = [" + (valueLines.length - 1) + " lines]");
}

const R = (id: string | number) => `{fileID: ${id}}`;
const sprite = (guid: string) => `{fileID: 21300000, guid: ${guid}, type: 2}`;
const audio = (guid: string) => `{fileID: 8300000, guid: ${guid}, type: 3}`;
function setList(anchor: string, name: string, items: string[]) {
  setRaw(anchor, name, [`  ${name}:`, ...items.map((v) => "  - " + v)]);
}
function setLocKey(anchor: string, name: string, keyId: string, key: string) {
  const d = byId.get(anchor);
  if (!d) { console.log("ERR missing doc &" + anchor); errors++; return; }
  const idx = d.lines.findIndex((l) => l.startsWith("  " + name + ":"));
  if (idx < 0) { console.log("ERR &" + anchor + " missing loc " + name); errors++; return; }
  let end = idx + 1;
  while (end < d.lines.length && /^    /.test(d.lines[end])) end++;
  let changed = false;
  for (let k = idx + 1; k < end; k++) {
    if (d.lines[k].startsWith("      m_KeyId: ") && d.lines[k] !== "      m_KeyId: " + keyId) { d.lines[k] = "      m_KeyId: " + keyId; changed = true; }
    if (d.lines[k].startsWith("      m_Key: ") && d.lines[k] !== "      m_Key: " + key) { d.lines[k] = "      m_Key: " + key; changed = true; }
  }
  if (changed) notes.push("&" + anchor + "." + name + " key = " + key + " (" + keyId + ")");
}

// ---------- EndingManager &9139 (raw desktop values) ----------
setList("9139", "objectsToDisable", [R(3), R(1606), R(172), R(1), R(2)]);
setList("9139", "scratchingSlots", [R(6548), R(8334), R(9127), R(7315), R(7600), R(8484)]);
setList("9139", "cursorIcons", [
  sprite("e50cf18f06a3a5441b9515d5a82367d6"), // Ending_Cursor1
  sprite("ee9c3df5993dd4a48bc492ccfd97f6d3"), // Ending_Cursor2
  sprite("d49eb759e1de4094d96c8c920b79bb6a"), // Ending_Cursor3
  sprite("79d08e7e04eabfd45aec40e62e645789"), // Ending_Cursor4
  sprite("0a8c7c91712e5fd43b2b1249ff56ed3c"), // Ending_Cursor5
  sprite("99157aca5dc257a4fb7b5e8fc86ecacf"), // Ending_Cursor6
]);
setList("9139", "cursorIconsPressed", [
  sprite("922004a2e57709348b5380f6c6cdff51"), // Ending_Cursor1_Click
  sprite("25de7888d1c12e24083d5432df475f89"), // Ending_Cursor2_Click
  sprite("494bba7d9274d02468d9a04ed508d559"), // Ending_Cursor3_Click
  sprite("8ec15f7cc6bf4ff4882a32b7254b9116"), // Ending_Cursor4_Click
  sprite("47cb8b80f90904845a7271579346705f"), // Ending_Cursor5_Click
  sprite("9ad9ce432cd3a0442b3ad36487f65b2e"), // Ending_Cursor6_Click
]);
setScalar("9139", "finalChanceBaked", R(778));
setScalar("9139", "startCreditsDelay", "3");
setList("9139", "finalChanceWinChances", ["0.2", "0.5", "1", "2", "4", "6", "10"]);
setScalar("9139", "finalTimeLabelAllJackpotsColor", "{r: 0.99607843, g: 0.78039217, b: 0.043137256, a: 1}");
setScalar("9139", "finalTimeLabelAllSuperJackpotsColor", "{r: 0.043137256, g: 0.9882353, b: 0.99607843, a: 1}");
setScalar("9139", "scratchParticles", R(2207));
setList("9139", "beachSlots", [R(6548), R(8334), R(9127), R(6594), R(8531), R(8282)]);

// Remove temporary placeholder GO &990001 and Transform &990002.
const parent = byId.get("2065");
if (parent) {
  const before = parent.lines.length;
  parent.lines = parent.lines.filter((l) => l !== "  - {fileID: 990002}");
  if (parent.lines.length !== before) notes.push("removed &990002 from Ending Manager Transform children");
}
for (const pid of ["990001", "990002"]) {
  const idx = docs.findIndex((d) => d.id === pid);
  if (idx >= 0) { docs.splice(idx, 1); byId.delete(pid); notes.push("removed placeholder doc &" + pid); }
}

// ---------- SuperJackpotManager &7821 ----------
setScalar("7821", "ticketSpawnPosY", "3");
setScalar("7821", "cameraZoomSize", "1.2");
setScalar("7821", "ticketMoveInEase", "7");
setScalar("7821", "mainCanvasGroup", R(5765));
setScalar("7821", "defaultDrumRoll", audio("d29914f37b4f2e845a7e52c9b9cced35")); // drumRollLoop.ogg
setScalar("7821", "deepDrumRoll", audio("962f73bb60e16fe409803c8eb26b9705")); // drumRollLoopDeep.ogg

// ---------- TheMachine &8256 ----------
setScalar("8256", "buttonDisabledColor", "{r: 0.40784314, g: 0.40784314, b: 0.40784314, a: 1}");

// ---------- ChallengeInfoPanel &8906 / &6936 ----------
for (const anchor of ["8906", "6936"]) {
  setLocKey(anchor, "notAvailableInDemoString", "109033756034244608", "Available in full game");
}

// ---------- PrestigeManager &8354 ----------
setScalar("8354", "deathSoundDelay", "0.2");
setScalar("8354", "phoneRingingDelay", "1.5");
setScalar("8354", "pickupPhoneDelay", "4");
setScalar("8354", "prestigePanelButton", R(1932));
setScalar("8354", "prestigeButton", R(6372));
setScalar("8354", "prestigeButtonLabel", R(6234));
setScalar("8354", "prestigeMusicDelayOnDeath", "2");

// ---------- ProgressionManager &8192 ----------
setScalar("8192", "upgradeShop", R(451));

const remaining = [...byId.values()].some((d) => /\{fileID: 99000[12]\}/.test(d.lines.join("\n")));
if (remaining) { console.log("ERR references to placeholder remain"); errors++; }

console.log("changes:", notes.length);
for (const n of notes) console.log("  " + n);

if (ONLY_CHECK) {
  if (errors || notes.length) { console.log("CHECK: needs fix"); process.exit(1); }
  console.log("CHECK: OK");
  process.exit(0);
}
if (errors) { console.log("ABORT: errors, scene not written"); process.exit(1); }
if (!existsSync(BACKUP)) {
  const dir = BACKUP.slice(0, BACKUP.lastIndexOf("/"));
  if (!existsSync(dir)) mkdirSync(dir, { recursive: true });
  copyFileSync(FILE, BACKUP);
}
writeFileSync(FILE, [...head, ...docs.flatMap((d) => d.lines)].join("\n"), "utf8");
console.log("DONE");
