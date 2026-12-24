// Changes the PNG texture import type from Sprite (8) to Default (0) when the same
// folder has a matching extracted Sprite .asset. Both would otherwise produce a Sprite
// with the same name in Resources.LoadAll<Sprite>, which makes StaticData log
// "Duplicate asset name" for every sprite and makes the loaded sprite order undefined.
// All references to these PNGs are texture references from the .asset Sprites (no scene
// or prefab references the PNG-generated Sprite sub-asset), so only the .asset Sprite remains.
// usage: bun run fix_sprite_imports.ts [--check] [--root <unity project assets dir>]
import { readdirSync, statSync, readFileSync, writeFileSync, existsSync } from "fs";
import { join, basename } from "path";

const WS = "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/Resources";
const args = process.argv.slice(2);
const ONLY_CHECK = args.includes("--check");
let ROOT = WS;
const ri = args.indexOf("--root");
if (ri >= 0 && args[ri + 1]) ROOT = args[ri + 1];

function walk(dir: string): string[] {
  const out: string[] = [];
  for (const name of readdirSync(dir)) {
    const p = join(dir, name);
    if (statSync(p).isDirectory()) out.push(...walk(p));
    else out.push(p);
  }
  return out;
}

let changed = 0, already = 0, total = 0, missingMeta = 0;
for (const png of walk(ROOT)) {
  if (!png.toLowerCase().endsWith(".png") || png.endsWith(".png.meta")) continue;
  const asset = png.slice(0, -4) + ".asset";
  if (!existsSync(asset)) continue;
  total++;
  const meta = png + ".meta";
  if (!existsSync(meta)) { missingMeta++; continue; }
  const raw = readFileSync(meta, "utf8");
  const text = raw.replace(/\r\n/g, "\n");
  if (/^  textureType: 0$/m.test(text)) { already++; continue; }
  if (!/^  textureType: 8$/m.test(text) || !/^  spriteMode: 1$/m.test(text)) {
    console.log("  skip (unexpected importer values): " + png);
    continue;
  }
  const out = text.replace(/^  textureType: 8$/m, "  textureType: 0").replace(/^  spriteMode: 1$/m, "  spriteMode: 0");
  changed++;
  if (!ONLY_CHECK) writeFileSync(meta, out, "utf8");
}
console.log((ONLY_CHECK ? "CHECK " : "FIXED ") + "root=" + ROOT + " pairs=" + total + " changed=" + changed + " alreadyDefault=" + already + " missingMeta=" + missingMeta);
if (ONLY_CHECK && changed > 0) process.exit(1);
