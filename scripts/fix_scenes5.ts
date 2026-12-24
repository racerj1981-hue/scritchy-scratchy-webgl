// Removes the LocalizeSpriteEvent components that hide the logo when the localized sprite
// bundle is missing (WebGL rebuild): Game.unity &7939 (pause menu logo, GO 1457) and
// Main Menu.unity &1917 + its LocalizedLogo &1985 (main menu logo, GO 76). The default
// logo sprite already assigned in the scene stays visible.
// usage: bun run fix_scenes5.ts [--check]
import { readFileSync, writeFileSync, copyFileSync, existsSync, mkdirSync } from "fs";

const T = "C:/Users/JWT05/AppData/Local/Temp/";
const WS = "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/";
const ONLY_CHECK = process.argv.includes("--check");
const BACKUP = T + "scene_backup_v29/";

type Editor = { scene: string; ids: string[] };
const EDITS: Editor[] = [
  { scene: "Scenes/Game.unity", ids: ["7939"] },
  { scene: "Scenes/Main Menu.unity", ids: ["1917", "1985"] },
];

type Doc = { cls: string; id: string; header: string; lines: string[] };

function parseDocs(t: string): { head: string[]; docs: Doc[]; trailing: string } {
  const lines = t.split("\n");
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
  return { head, docs, trailing: "" };
}

let changedAny = false;
for (const ed of EDITS) {
  const file = WS + ed.scene;
  const raw = readFileSync(file, "utf8");
  const text = raw.replace(/\r\n/g, "\n");
  const { head, docs } = parseDocs(text);
  const byId = new Map(docs.map((d) => [d.id, d]));
  const plan: { id: string; doc: Doc }[] = [];
  for (const id of ed.ids) {
    const doc = byId.get(id);
    if (!doc) { console.log(ed.scene + ": &" + id + " already removed"); continue; }
    if (!/^--- !u!114 /.test(doc.header)) throw new Error(ed.scene + ": &" + id + " is not a MonoBehaviour");
    plan.push({ id, doc });
  }
  if (plan.length === 0) continue;
  if (ONLY_CHECK) { console.log("CHECK FAIL " + ed.scene + ": still contains " + plan.map((p) => "&" + p.id).join(", ")); changedAny = true; continue; }

  if (!existsSync(BACKUP)) mkdirSync(BACKUP, { recursive: true });
  const backupFile = BACKUP + ed.scene.replace(/\//g, "_");
  if (!existsSync(backupFile)) copyFileSync(file, backupFile);

  const removeIds = new Set(plan.map((p) => p.id));
  // Remove the component blocks completely.
  const keptDocs = docs.filter((d) => !removeIds.has(d.id));
  // Remove the matching entries from every GameObject's m_Component list.
  let removedRefs = 0;
  for (const d of keptDocs) {
    if (!d.lines.some((l) => l.startsWith("  - component: {fileID:"))) continue;
    const before = d.lines.length;
    d.lines = d.lines.filter((l) => {
      const m = l.match(/^  - component: \{fileID: (\d+)\}$/);
      return !(m && removeIds.has(m[1]));
    });
    removedRefs += before - d.lines.length;
  }
  if (removedRefs !== plan.length) {
    console.log("  warn: " + ed.scene + " removed " + removedRefs + " component list entries for " + plan.length + " components");
  }
  const out = [...head, ...keptDocs.flatMap((d) => d.lines)].join("\n");
  for (const id of ed.ids) {
    const re = new RegExp("\\{fileID: " + id + "\\}");
    if (re.test(out.replace(/  m_GameObject: \{fileID: \d+\}/g, (s) => s))) {
      // Only fail on references that remain outside unrelated GameObject/Transform ids; our ids are in
      // the high range and only referenced by the removed components.
      const leftover: string[] = [];
      const ls = out.split("\n");
      for (let k = 0; k < ls.length; k++) {
        if (ls[k].includes("{fileID: " + id + "}")) leftover.push((k + 1) + ": " + ls[k].trim());
      }
      if (leftover.length) console.log("  note: " + ed.scene + " references to &" + id + " left: " + leftover.join(" | "));
    }
  }
  writeFileSync(file, out, "utf8");
  console.log("fixed " + ed.scene + ": removed " + plan.map((p) => "&" + p.id).join(", "));
}
if (ONLY_CHECK) {
  console.log(changedAny ? "CHECK: needs fix" : "CHECK: OK");
  process.exit(changedAny ? 1 : 0);
}
