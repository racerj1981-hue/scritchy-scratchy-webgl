// Scan scenes + prefabs for ScritchyGame MonoBehaviours with zero serialized fields.
import { readFileSync, readdirSync, statSync, existsSync } from "fs";
import { join } from "path";
const WS = "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/";
const T = "C:/Users/JWT05/AppData/Local/Temp/";
const mono = new Map<string, string>();
for (const l of readFileSync(T + "monoscript_map.tsv", "utf8").split(/\r?\n/)) { const p = l.split("\t"); if (p.length >= 2 && p[1] && p[1] !== "fileID0") mono.set(p[1], p[0]); }
const SCRIPT_GUID = "b44e8e0fd3817104c9e8289429cebf0a";
const SKIP = new Set(["m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "m_GameObject", "m_Enabled", "m_EditorHideFlags", "m_Script", "m_Name", "m_EditorClassIdentifier"]);
const sfCache = new Map<string, number>();
function sfCount(cls: string): number {
  if (sfCache.has(cls)) return sfCache.get(cls)!;
  const f = T + "clsf/" + cls + ".cs";
  let n = 0;
  if (existsSync(f)) {
    const t = readFileSync(f, "utf8").split(/\r?\n/);
    for (let i = 0; i < t.length; i++) if (t[i].trim() === "[SerializeField]") { for (let j = i + 1; j < Math.min(i + 4, t.length); j++) { const s = t[j].trim(); if (s && !s.startsWith("[") && !s.startsWith("//") && !s.includes("(")) { n++; break; } } }
  } else n = -1;
  sfCache.set(cls, n);
  return n;
}
const files: string[] = [];
function walk(d: string) { for (const n of readdirSync(d)) { const p = join(d, n); let st; try { st = statSync(p); } catch { continue; } if (st.isDirectory()) { if (n === "Editor" || n === "AddressableAssetsData") continue; walk(p); } else if (p.endsWith(".unity") || p.endsWith(".prefab")) files.push(p); } }
walk(WS);
const totals = new Map<string, { present: number; hollow: number; sf: number }>();
const rows: string[] = [];
for (const abs of files) {
  const rel = abs.slice(WS.length);
  const text = readFileSync(abs, "utf8").replace(/\r\n/g, "\n");
  const parts = text.split(/^--- !u!/m).slice(1);
  const docs = new Map<string, string>();
  for (const part of parts) { const m = part.match(/^(\d+) &(-?\d+)([^\n]*)\n/); if (!m) continue; docs.set(m[2], m[3].includes("stripped") ? "" : part); }
  const goNames = new Map<string, string>();
  for (const [id, p] of docs) { if (p.startsWith("1 &")) { const n = p.match(/\n  m_Name: ?(.*)/); goNames.set(id, n ? n[1].trim() : "?"); } }
  for (const [id, p] of docs) {
    if (!p.startsWith("114 &")) continue;
    const sm = p.match(/m_Script: \{fileID: (-?\d+), guid: ([0-9a-f]+)/); if (!sm || sm[2] !== SCRIPT_GUID) continue;
    const cls = mono.get(sm[1]); if (!cls) continue;
    const gm = p.match(/m_GameObject: \{fileID: (-?\d+)\}/); const go = gm ? gm[1] : "?";
    const fields = [...p.matchAll(/^  ([A-Za-z_][A-Za-z0-9_]*):/gm)].map((x) => x[1]).filter((x) => !SKIP.has(x));
    const e = totals.get(cls) || { present: 0, hollow: 0, sf: sfCount(cls) };
    if (fields.length === 0) { e.hollow++; if (e.sf > 0) rows.push(rel + " | " + cls + " sf=" + e.sf + " | GO " + go + " \"" + (goNames.get(go) || "?") + "\" | &" + id); }
    else e.present++;
    totals.set(cls, e);
  }
}
console.log("---- hollow rows count=" + rows.length);
for (const r of rows) console.log(r);
console.log("---- summary (class present/hollow/sf):");
for (const [c, e] of [...totals.entries()].sort()) if (e.sf > 0 && e.hollow > 0) console.log(c, "present=" + e.present, "hollow=" + e.hollow, "sf=" + e.sf);
