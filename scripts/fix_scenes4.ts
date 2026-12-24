// Restores serialized fields of the remaining hollow game components in Game.unity:
// ChallengeInfoPanel (&8906, &6936), LoanGroup (&6511, &6768, &7677) and PlayerCashOut (&8326).
// usage: bun run fix_scenes4.ts [--check]
import { readFileSync, writeFileSync, copyFileSync, existsSync, mkdirSync } from "fs";

const T = "C:/Users/JWT05/AppData/Local/Temp/";
const WS = "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/";
const ONLY_CHECK = process.argv.includes("--check");
const FILE = WS + "Scenes/Game.unity";
const BACKUP = T + "scene_backup_v28/Game.unity";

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
const sprite = (guid: string) => `{fileID: 21300000, guid: ${guid}, type: 2}`;
const LOCK_SPRITE = sprite("2fdd7d1ae28f3474c83f4e65d492bbc2"); // Lock icon white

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

function challengeInfo(title: string, icon: string, desc: string, reward: string, best: string, high: string, button: string): Field[] {
  return [
    F("titleLabel", R(title)),
    F("icon", R(icon)),
    F("descriptionLabel", R(desc)),
    F("rewardLabel", R(reward)),
    F("bestTimeLabel", R(best)),
    F("highScoreLabel", R(high)),
    locLines("rewardString", "Challenge Reward"),
    F("button", R(button)),
    F("lockSprite", LOCK_SPRITE),
    locLines("notAvailableInDemoString", "Not available in demo"),
    locLines("comingSoonString", "Coming Soon Shop Panel"),
  ];
}

// ---------- ChallengeInfoPanel &8906 (GO 1442, ChallengesPanel) ----------
addFields("8906", challengeInfo("6298", "7342", "5807", "6250", "6002", "6019", "8252"));
// ---------- ChallengeInfoPanel &6936 (GO 1982, ChallengeDetailsPanel) ----------
addFields("6936", challengeInfo("5840", "6399", "5850", "5944", "6174", "6183", "9073"));

function loanGroup(num: string, amount: string, desc: string, button: string): Field[] {
  return [
    F("loanNumLabel", R(num)),
    F("amountLabel", R(amount)),
    F("descriptionLabel", R(desc)),
    locLines("loanNumString", "Loan number label"),
    F("payOffButton", R(button)),
  ];
}
// ---------- LoanGroup &6511 (GO 1763 "Loan Group") ----------
addFields("6511", loanGroup("5795", "5921", "5818", "8497"));
// ---------- LoanGroup &6768 (GO 1717 "Loan Group (2)") ----------
addFields("6768", loanGroup("5922", "5794", "5906", "9134"));
// ---------- LoanGroup &7677 (GO 916 "Loan Group (1)") ----------
addFields("7677", loanGroup("6109", "6158", "6117", "7149"));

// ---------- PlayerCashOut &8326 (GO 1619 "'- PLAYER -'") ----------
addFields("8326", [
  F("jackpotPopup", R("6489")), // ItemUnlockPopup "Jackpot Popup"
  F("jackpotPopupJPCountLabel", R("6085")), // TMP "JP Count Label" under Jackpot Popup/Panel/Scale/JP Group
  locLines("jackpotString", "Jackpot"),
  F("totalBankruptcyPopup", R("8267")), // ItemUnlockPopup "Total Bankruptcy Popup"
  locLines("totalBankruptcyString", "Bankrupt popup"),
]);

if (!ONLY_CHECK) {
  if (!existsSync(BACKUP)) { const dir = BACKUP.slice(0, BACKUP.lastIndexOf("/")); if (!existsSync(dir)) mkdirSync(dir, { recursive: true }); copyFileSync(FILE, BACKUP); }
  writeFileSync(FILE, head.concat(...docs.map((d) => d.lines)).join("\n"));
}
console.log(ONLY_CHECK ? "CHECK ONLY (no writes)" : "DONE");
