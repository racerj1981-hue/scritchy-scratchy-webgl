// Restores serialized fields of three remaining hollow game components in Game.unity:
// SuperJackpotManager (&7821), TheMachine (&8256), EndingManager (&9139).
// Adds an inactive placeholder GameObject "Final Chance Baked" (&990001/&990002) under Ending Manager for finalChanceBaked.
// usage: bun run fix_scenes3.ts [--check]
import { readFileSync, writeFileSync, copyFileSync, existsSync } from "fs";

const T = "C:/Users/JWT05/AppData/Local/Temp/";
const WS = "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/";
const ONLY_CHECK = process.argv.includes("--check");
const FILE = WS + "Scenes/Game.unity";
const BACKUP = T + "scene_backup_v27/Game.unity";

const locId = new Map<string, string>();
for (const l of readFileSync(WS + "Resources/full_localization.txt", "utf8").split(/\r?\n/)) {
  if (l.startsWith("#") || !l.trim()) continue;
  const p = l.split("\t");
  if (p.length < 4) continue;
  if (p[0] === "S" && p[1] === "UI") locId.set(p[2], Buffer.from(p[3], "base64").toString("utf8"));
}
const UI_GUID = "8f4d7235ab4f5644981ae2170cfd4813";
type Field = { name: string; lines: string[] };
const R = (id: string | number) => `{fileID: ${id}}`;
const C = (r: number, g: number, b: number, a: number) => `{r: ${r}, g: ${g}, b: ${b}, a: ${a}}`;
const locLines = (name: string, key: string): Field => {
  const id = locId.get(key);
  if (!id || !/^\d+$/.test(id)) throw new Error("bad loc id for key: " + key + " -> " + id);
  return {
    name,
    lines: [
      `  ${name}:`,
      `    m_TableReference:`,
      `      m_TableCollectionName: GUID:${UI_GUID}`,
      `    m_TableEntryReference:`,
      `      m_KeyId: ${id}`,
      `      m_Key: ${key}`,
      `    m_FallbackState: 0`,
      `    m_WaitForCompletion: 0`,
      `    m_LocalVariables: []`,
    ],
  };
};
const F = (name: string, value: string): Field => ({ name, lines: [`  ${name}: ${value}`] });
const Flist = (name: string, values: string[]): Field => ({ name, lines: values.length ? [`  ${name}:`, ...values.map((v) => `  - ${v}`)] : [`  ${name}: []`] });
const Floc = locLines;
const audio = (guid: string) => `{fileID: 8300000, guid: ${guid}, type: 3}`;
const sprite = (guid: string) => `{fileID: 21300000, guid: ${guid}, type: 2}`;

const text = readFileSync(FILE, "utf8").replace(/\r\n/g, "\n");
type Doc = { cls: string; id: string; header: string; lines: string[] };
function parseDocs(t: string): { head: string[]; docs: Doc[] } {
  const lines = t.split("\n");
  const head: string[] = [];
  const docs: Doc[] = [];
  let i = 0;
  while (i < lines.length && !lines[i].startsWith("--- !u!")) { head.push(lines[i]); i++; }
  while (i < lines.length) {
    const m = lines[i].match(/^--- !u!(\d+) &(-?\d+)(.*)$/);
    if (!m) { i++; continue; }
    const header = lines[i];
    const body: string[] = [header]; i++;
    while (i < lines.length && !lines[i].startsWith("--- !u!")) { body.push(lines[i]); i++; }
    docs.push({ cls: m[1], id: m[2], header, lines: body });
  }
  return { head, docs };
}
const { head, docs } = parseDocs(text);
const byId = new Map<string, Doc>();
for (const d of docs) byId.set(d.id, d);

function addFields(anchor: string, fields: Field[]) {
  const d = byId.get(anchor);
  if (!d) throw new Error("doc not found &" + anchor);
  const eci = d.lines.findIndex((l) => l === "  m_EditorClassIdentifier:");
  if (eci < 0) throw new Error("no m_EditorClassIdentifier in &" + anchor);
  for (const f of fields) {
    const existing = d.lines.findIndex((l) => l.startsWith("  " + f.name + ":"));
    if (existing > 0) { console.log("  WARN &" + anchor + " already has field " + f.name + " -> skipping"); continue; }
    d.lines.push(...f.lines);
  }
}

// ---------- SuperJackpotManager &7821 ----------
addFields("7821", [
  F("bgFadeDuration", "1"),
  F("ticketSpawnPosY", "5"),
  F("ticketMoveDuration", "1"),
  F("cameraZoomSize", "1"),
  F("ticketMoveInEase", "6"),
  F("ticketMoveOutEase", "5"),
  F("superJackpotBG", R("2267")),
  F("mainCanvasGroup", R("5780")),
  F("drumRollAudioSource", R("2174")),
  F("defaultDrumRoll", audio("5f93f97f64cd0c24993f04604512639e")), // holdButton.ogg (drum roll loop)
  F("deepDrumRoll", audio("0240c39df12eb024eb77a7aece301d14")), // holdButtonDeep.ogg (deep drum roll loop)
  F("superJackpotPopup", R("7749")),
  F("superJackpotPopupCountLabel", R("5903")),
  F("superJackpotPopupJPIcon", R("8873")),
  Floc("superJackpotString", "Super Jackpot"),
]);

// ---------- TheMachine &8256 ----------
addFields("8256", [
  F("processingDuration", "30"),
  F("feedButton", R("7929")),
  F("feedButtonLabel", R("5979")),
  F("progressBar", R("6805")),
  F("soulsLabel", R("6069")),
  F("moneyMultLabel", R("5836")),
  F("feedSound", audio("9341f49f60c1cf844b14f54deb6ef4ce")), // feedTheMachine.ogg
  F("machinePoweringUpSound", audio("8842753f35825a744881b6ac50eff3bd")), // machinePoweringUp.ogg
  F("machinePoweringDownSound", audio("c5790507e67cf644daf1411479855470")), // machinePoweringDown.ogg
  F("levelUpSound", audio("f1d6b6595cf36f3468480f9c5bd121d8")), // levelUp.ogg
  Floc("feedString", "Feed button label"),
  Floc("maxedString", "Upgrade Maxed Out"),
  F("buttonDisabledColor", C(0.62, 0.62, 0.62, 1)),
  F("labelBounceScale", "0.2"),
  F("labelBounceDuration", "0.4"),
]);

// ---------- EndingManager &9139 ----------
addFields("9139", [
  F("horizon", R("2272")),
  F("backgroundShake", R("537")),
  Flist("objectsToDisable", []),
  Flist("scratchingSlots", [R("8334"), R("9127"), R("6548")]), // Table, Floor, Final Chance Win scratch slots
  Flist("cursorIcons", [sprite("dffe32dfafbce2249878371dd506025d")]), // Cursor_Default
  Flist("cursorIconsPressed", [sprite("c48190252247b4c49a6f8c00014d4bb1")]), // Cursor_Default_Click
  F("winPopup", R("7928")),
  Floc("winString", "Won Everything"),
  F("finalChanceBaked", R("990001")),
  F("finalCredits", R("8932")),
  F("creditsScroller", R("6907")),
  F("horizonFadeStartScratchRatio", "0.42"),
  F("enableNextSlotDelay", "1"),
  F("startCreditsDelay", "2"),
  F("horizonMinAlphaBeforeFullyScratched", "0.2"),
  F("horizonFinalFadeDuration", "0.2"),
  Flist("finalChanceWinChances", []),
  F("finalCanvasGroup", R("5769")),
  F("finalTimeLabel", R("6310")),
  F("finalTimeLabelAllJackpotsColor", C(1, 0.78431374, 0, 1)),
  F("finalTimeLabelAllSuperJackpotsColor", C(1, 0.35, 0.85, 1)),
  F("prestigeButton", R("8551")),
  F("mainMenuButton", R("7994")),
  Floc("youveEarnedString", "Demo Complete Title"),
  F("finalThanksLabel", R("6228")),
  Floc("thanksString", "Final Thanks For Playing"),
  F("finalBlackBackground", R("1889")),
  F("scratchParticles", R("2208")),
  F("shockwaveParticles", R("2206")),
  Flist("shakingObjects", [R("8276"), R("8868")]),
  F("beachEnding", R("7960")),
  Flist("beachSlots", [R("7315"), R("7600"), R("8484"), R("8282"), R("8531"), R("6594")]), // City, Hills, Sun, Vault, HQ, Corp
  F("secondEnding", R("6818")),
]);

// ---------- placeholder GameObject for finalChanceBaked ----------
if (!byId.has("990001")) {
  const parent = byId.get("2065"); // Ending Manager Transform
  if (!parent) throw new Error("Ending Manager Transform &2065 not found");
  const ci = parent.lines.findIndex((l) => l === "  m_Children:");
  if (ci < 0) throw new Error("no m_Children in &2065");
  let j = ci + 1;
  while (j < parent.lines.length && parent.lines[j].startsWith("  - ")) j++;
  parent.lines.splice(j, 0, "  - {fileID: 990002}");
  const goLines = [
    "--- !u!1 &990001",
    "GameObject:",
    "  serializedVersion: 6",
    "  m_ObjectHideFlags: 0",
    "  m_CorrespondingSourceObject: {fileID: 0}",
    "  m_PrefabInstance: {fileID: 0}",
    "  m_PrefabAsset: {fileID: 0}",
    "  m_Component:",
    "  - component: {fileID: 990002}",
    "  m_Layer: 0",
    "  m_Name: Final Chance Baked",
    "  m_TagString: Untagged",
    "  m_Icon: {fileID: 0}",
    "  m_NavMeshLayer: 0",
    "  m_StaticEditorFlags: 0",
    "  m_IsActive: 0",
  ];
  const trLines = [
    "--- !u!4 &990002",
    "Transform:",
    "  serializedVersion: 2",
    "  m_ObjectHideFlags: 0",
    "  m_CorrespondingSourceObject: {fileID: 0}",
    "  m_PrefabInstance: {fileID: 0}",
    "  m_PrefabAsset: {fileID: 0}",
    "  m_GameObject: {fileID: 990001}",
    "  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}",
    "  m_LocalPosition: {x: 0, y: 0, z: 0}",
    "  m_LocalScale: {x: 1, y: 1, z: 1}",
    "  m_ConstrainProportionsScale: 0",
    "  m_Children: []",
    "  m_Father: {fileID: 2065}",
    "  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}",
  ];
  docs.push({ cls: "1", id: "990001", header: goLines[0], lines: goLines });
  docs.push({ cls: "4", id: "990002", header: trLines[0], lines: trLines });
  console.log("  added placeholder GO &990001/&990002 under Ending Manager");
}

if (!ONLY_CHECK) {
  if (!existsSync(BACKUP)) { const dir = BACKUP.slice(0, BACKUP.lastIndexOf("/")); if (!existsSync(dir)) { const { mkdirSync } = await import("fs"); mkdirSync(dir, { recursive: true }); } copyFileSync(FILE, BACKUP); }
  writeFileSync(FILE, head.concat(...docs.map((d) => d.lines)).join("\n"));
}
console.log(ONLY_CHECK ? "CHECK ONLY (no writes)" : "DONE");
