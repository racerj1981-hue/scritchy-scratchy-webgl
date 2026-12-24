// Restores serialized fields of hollow MonoBehaviour components in the reconstructed Unity scenes.
// usage: bun run fix_scenes.ts [--check]
import { readFileSync, writeFileSync } from "fs";

const T = "C:/Users/JWT05/AppData/Local/Temp/";
const WS = "C:/Users/JWT05/.config/freebuff-desktop/local-projects/7c046150-0148-43e9-b886-ab3520986404/ScritchyScratchy_FullUnityProject/Assets/";
const ONLY_CHECK = process.argv.includes("--check");

// ---------- localization ----------
const locK = new Map<string, string>(), locId = new Map<string, string>();
for (const l of readFileSync(WS + "Resources/full_localization.txt", "utf8").split(/\r?\n/)) {
  if (l.startsWith("#") || !l.trim()) continue;
  const p = l.split("\t");
  if (p.length < 4) continue;
  if (p[0] === "K" && p[1] === "UI") locK.set(p[2], Buffer.from(p[3], "base64").toString("utf8"));
  if (p[0] === "S" && p[1] === "UI") locId.set(p[2], Buffer.from(p[3], "base64").toString("utf8"));
}
const UI_GUID = "8f4d7235ab4f5644981ae2170cfd4813";

// ---------- yaml helpers ----------
type Field = { name: string; lines: string[] };
const R = (id: string | number) => `{fileID: ${id}}`;
const C = (r: number, g: number, b: number, a: number) => `{r: ${r}, g: ${g}, b: ${b}, a: ${a}}`;
const locLines = (name: string, key: string): Field => {
  const id = locId.get(key);
  if (!id || !/^\d+$/.test(id)) throw new Error("bad loc id for key: " + key + " -> " + id);
  if (!/^[A-Za-z0-9][A-Za-z0-9 _.-]*$/.test(key)) throw new Error("unsafe key: " + key);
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
const locItem = (key: string): string[] => {
  const f = locLines("", key);
  // list item style: "- m_TableReference:" then following lines indented by 4
  const out = ["  - m_TableReference:", `      m_TableCollectionName: GUID:${UI_GUID}`, "    m_TableEntryReference:"];
  out.push(f.lines[4].replace("      ", "      "));
  out.push(f.lines[5]);
  out.push("    m_FallbackState: 0", "    m_WaitForCompletion: 0", "    m_LocalVariables: []");
  return out;
};
const F = (name: string, value: string): Field => ({ name, lines: [`  ${name}: ${value}`] });
const Fq = (name: string, value: string): Field => ({ name, lines: [`  ${name}: '${value}'`] });
const Flist = (name: string, values: string[]): Field => ({ name, lines: [`  ${name}:`, ...values.map((v) => `  - ${v}`)] });
const Floc = locLines;
const FlocList = (name: string, keys: string[]): Field => ({ name, lines: [`  ${name}:`, ...keys.flatMap((k) => locItem(k))] });

// ---------- scene editing ----------
type Doc = { cls: string; id: string; lines: string[] };
function parseDocs(text: string): { head: string[]; docs: Doc[] } {
  const lines = text.replace(/\r\n/g, "\n").split("\n");
  const head: string[] = [];
  const docs: Doc[] = [];
  let i = 0;
  while (i < lines.length && !lines[i].startsWith("--- !u!")) { head.push(lines[i]); i++; }
  while (i < lines.length) {
    const m = lines[i].match(/^--- !u!(\d+) &(-?\d+)/);
    if (!m) { i++; continue; }
    const body: string[] = [lines[i]]; i++;
    while (i < lines.length && !lines[i].startsWith("--- !u!")) { body.push(lines[i]); i++; }
    docs.push({ cls: m[1], id: m[2], lines: body });
  }
  return { head, docs };
}
function applyEdits(file: string, goActive: string[], edits: { anchor: string; fields: Field[] }[], extraEdits: { anchor: string; fn: (lines: string[]) => void }[] = []) {
  const full = file;
  const text = readFileSync(full, "utf8").replace(/\r\n/g, "\n");
  const { head, docs } = parseDocs(text);
  const byId = new Map<string, Doc>();
  for (const d of docs) byId.set(d.id, d);
  for (const go of goActive) {
    const d = byId.get(go);
    if (!d || d.cls !== "1") throw new Error("GO not found " + go);
    const idx = d.lines.findIndex((l) => l === "  m_IsActive: 0");
    if (idx < 0) { console.log("  GO " + go + " already active"); continue; }
    d.lines[idx] = "  m_IsActive: 1";
  }
  for (const e of edits) {
    const d = byId.get(e.anchor);
    if (!d) throw new Error("doc not found &" + e.anchor);
    const eci = d.lines.findIndex((l) => l === "  m_EditorClassIdentifier:");
    if (eci < 0) throw new Error("no m_EditorClassIdentifier in &" + e.anchor);
    // drop any existing lines for the same field name (should not exist in hollow docs)
    for (const f of e.fields) {
      const existing = d.lines.findIndex((l) => l.startsWith("  " + f.name + ":"));
      if (existing > eci) { console.log("  WARN &" + e.anchor + " already has field " + f.name + " -> skipping"); continue; }
      d.lines.push(...f.lines);
    }
  }
  for (const x of extraEdits) {
    const d = byId.get(x.anchor);
    if (!d) throw new Error("doc not found &" + x.anchor);
    x.fn(d.lines);
  }
  if (!ONLY_CHECK) writeFileSync(full, head.concat(...docs.map((d) => d.lines)).join("\n"));
}

// ---------- scene maps ----------
function loadSm(key: string) {
  const sm = JSON.parse(readFileSync(T + "scenemap_" + (key === "g" ? "game" : key === "p" ? "persist" : "menu") + ".json", "utf8"));
  const mono = new Map<string, string>();
  for (const l of readFileSync(T + "monoscript_map.tsv", "utf8").split(/\r?\n/)) {
    const p = l.split("\t");
    if (p.length >= 2 && p[1] && p[1] !== "fileID0") mono.set(p[1], p[0]);
  }
  return { sm, mono };
}
type Sm = { gos: Record<string, any>; comps: Record<string, any> };

// ---------- GAME ----------
function gameEdits() {
  const { sm, mono } = loadSm("g");
  const edits: { anchor: string; fields: Field[] }[] = [];

  // -- BadgeCollection &8428
  edits.push({
    anchor: "8428",
    fields: [
      F("panel", R(sm.gos["644"].tr)),
      F("badgePanelPrefab", "{fileID: 114869443570152219, guid: eea882eb747f4dd4994930ec785437ac, type: 2}"),
      F("badgePanelParent", R(sm.gos["1298"].tr)),
      F("blackscreen", R("8040")),
      F("blackscreenAlpha", "0.88"),
      F("infoPanel", R("8998")),
      F("notAvailableInDemoPanelCount", "30"),
      F("backButton", R("8677")),
      Floc("claimButtonString", "Claim reward"),
      F("tokensLabel", R("6262")),
      F("tokensGroup", R(sm.gos["976"].tr)),
      F("scrollRect", R("7693")),
      F("tokensBounceScale", "0.2"),
      F("tokensBounceDuration", "0.4"),
      F("outsideScreenPos", R(sm.gos["1435"].tr)),
      F("flyInDuration", "0.5"),
      F("flyInEase", "27"),
      F("flyOutDuration", "0.3"),
      F("flyOutEase", "2"),
    ],
  });

  // -- BadgeInfoPanel &8998
  edits.push({
    anchor: "8998",
    fields: [
      F("titleLabel", R("6265")),
      F("icon", R("8557")),
      F("descriptionLabel", R("5896")),
      F("rewardLabel", R("5861")),
      F("claimedLabel", R("5930")),
      Floc("rewardString", "Challenge Reward"),
      F("button", R("7307")),
      Floc("notAvailableInDemoString", "Not available in demo"),
    ],
  });

  // -- NightMarketInfoPanel &6363
  edits.push({
    anchor: "6363",
    fields: [
      F("titleLabel", R("6125")),
      F("icon", R("6958")),
      F("descriptionLabel", R("5940")),
      F("priceLabel", R("6005")),
      F("button", R("8814")),
      F("buttonLabel", R("6053")),
      Floc("notAvailableInDemoString", "Not available in demo"),
      Floc("priceString", "Shop item price"),
      Floc("buyButtonString", "Buy button"),
      Floc("equipButtonString", "Equip button"),
      Floc("unequipButtonString", "Unequip button"),
    ],
  });

  // -- PrestigeManager &8354
  edits.push({
    anchor: "8354",
    fields: [
      F("deathSoundDelay", "0.4"),
      F("phoneRingingDelay", "3"),
      F("pickupPhoneDelay", "3"),
      F("whiteScreenFadeDuration", "1"),
      F("vignette", R("8720")),
      F("whiteScreen", R("8945")),
      F("prestigePanelButton", R("500")),
      F("prestigeButton", R("8551")),
      F("prestigeWarningPopup", R("7413")),
      F("prestigeCurrencyMult", "5"),
      F("demoCompletePopup", R("7873")),
      F("prestigeButtonLabel", R("5858")),
      Floc("prestigeButtonString", "Prestige Button"),
      F("prestigeMusicDelayOnDeath", "1"),
    ],
  });

  // -- PrestigeUpgradeInfoPanel &7180
  edits.push({
    anchor: "7180",
    fields: [
      F("titleLabel", R("5976")),
      F("descriptionLabel", R("6206")),
      F("effectIncreaseLabel", R("5876")),
      F("priceGroup", R("1221")),
      F("priceLabel", R("6154")),
      F("icon", R("8770")),
      Floc("upgradeMaxedString", "Upgrade Maxed Out"),
      Floc("currentValueString", "Current upgrade value"),
      F("cantAffordColor", C(1, 0.22352941, 0.28235295, 1)),
      F("priceBounceScale", "0.2"),
      F("priceBounceDuration", "0.4"),
      Floc("notAvailableInDemoString", "Not available in demo"),
      F("questionMarkSprite", "{fileID: 21300000, guid: e648eb47b9b111e419eb7eecd11ba6ca, type: 2}"),
      F("button", R("7667")),
      F("currencyIcon", R("7427")),
    ],
  });

  // -- Popup &7873 (Demo Complete Popup)
  edits.push({
    anchor: "7873",
    fields: [
      F("panel", R("1050")),
      F("titleLabel", R("6279")),
      F("descriptionLabel", R("6257")),
      F("steamDescription", R("0")),
      F("button", R("0")),
      F("buttonLabel", R("5869")),
      F("blackscreen", R("0")),
      F("blackscreenAlpha", "0.63"),
      F("screenFit", R("0")),
      F("youveEarnedLabel", R("6056")),
      F("buyButton", R("7496")),
      F("discordButton", R("6959")),
      F("continueButton", R("8398")),
      Floc("youveEarnedString", "Demo Complete Title"),
      F("scaleInDuration", "0.4"),
      F("scaleInEase", "27"),
      F("scaleOutDuration", "0.4"),
      F("scaleOutEase", "2"),
    ],
  });
  // -- Popup &7888 (Prestige Confirm Popup)
  edits.push({
    anchor: "7888",
    fields: [
      F("panel", R("1793")),
      F("titleLabel", R("5984")),
      F("descriptionLabel", R("6195")),
      F("steamDescription", R("0")),
      F("button", R("6932")),
      F("buttonLabel", R("6130")),
      F("blackscreen", R("0")),
      F("blackscreenAlpha", "0.63"),
      F("screenFit", R("0")),
      F("youveEarnedLabel", R("0")),
      F("buyButton", R("0")),
      F("discordButton", R("0")),
      F("continueButton", R("0")),
      F("scaleInDuration", "0.4"),
      F("scaleInEase", "27"),
      F("scaleOutDuration", "0.4"),
      F("scaleOutEase", "2"),
    ],
  });
  // -- Popup &8714 (Wrist Protection Popup)
  edits.push({
    anchor: "8714",
    fields: [
      F("panel", R("1695")),
      F("titleLabel", R("5920")),
      F("descriptionLabel", R("6276")),
      F("steamDescription", R("0")),
      F("button", R("0")),
      F("buttonLabel", R("0")),
      F("blackscreen", R("8265")),
      F("blackscreenAlpha", "0.63"),
      F("screenFit", R("7386")),
      F("youveEarnedLabel", R("0")),
      F("buyButton", R("0")),
      F("discordButton", R("0")),
      F("continueButton", R("0")),
      F("scaleInDuration", "0.4"),
      F("scaleInEase", "27"),
      F("scaleOutDuration", "0.4"),
      F("scaleOutEase", "2"),
    ],
  });

  // -- LocalizedStringWithValue (game)
  const lswv = (anchor: string, go: string, key: string, value: string) => {
    const g = sm.gos[go];
    let tmp = "";
    for (const a of g.comps) { const c = sm.comps[a]; if (c && c.guid === "f4688fdb7df04437aeb418b961361dc5") tmp = a; }
    if (!tmp) throw new Error("no TMP on GO " + go);
    edits.push({ anchor, fields: [F("label", R(tmp)), Floc("localizedString", key), Fq("value", value)] });
  };
  lswv("7284", "950", "Wrist accessibility popup description 2", "Q");
  lswv("6552", "1825", "Catalog number label", "1");
  lswv("6857", "1548", "Catalog number label", "3");
  lswv("7260", "1338", "Catalog number label", "4");
  lswv("7487", "972", "Catalog number label", "4");
  lswv("7924", "787", "Catalog number label", "2");
  lswv("8350", "599", "Catalog number label", "2");
  lswv("8501", "449", "Catalog number label", "5");
  lswv("9095", "110", "Catalog number label", "3");

  // -- PrestigeUpgradePanel x35
  const panels: { anchor: string; go: string; name: string; x: number; y: number; branch: string }[] = [];
  for (const a in sm.comps) {
    const c = sm.comps[a];
    if (c.guid === "b44e8e0fd3817104c9e8289429cebf0a" && mono.get(c.script) === "PrestigeUpgradePanel") {
      const go = c.go;
      let x = 0, y = 0, cur = go, n = 0, branch = "";
      let prev = "";
      while (cur && n++ < 40) {
        const g = sm.gos[cur];
        x += g.pos[0]; y += g.pos[1];
        const par = g.parentGo;
        if (par && sm.gos[par].name === "Branches") branch = g.name;
        prev = cur; cur = par;
      }
      panels.push({ anchor: a, go, name: sm.gos[go].name, x, y, branch });
    }
  }
  if (panels.length !== 35) throw new Error("expected 35 PrestigeUpgradePanel, got " + panels.length);
  const branches = ["Branch", "Branch (1)", "Branch (2)"];
  const branchIdx = (b: string) => branches.indexOf(b);
  for (const p of panels) if (p.branch !== "Death Prestige" && branchIdx(p.branch) < 0) throw new Error("unknown branch " + p.branch + " for &" + p.anchor);
  const nonDeath = panels.filter((p) => p.branch !== "Death Prestige");
  nonDeath.sort((a, b) => branchIdx(a.branch) - branchIdx(b.branch) || a.x - b.x || b.y - a.y);
  const death = panels.filter((p) => p.branch === "Death Prestige").sort((a, b) => b.y - a.y);
  if (nonDeath.length !== 31 || death.length !== 4) throw new Error("unexpected panel split " + nonDeath.length + "/" + death.length);

  const perkJson = JSON.parse(readFileSync(WS + "TextAsset/PerkData.json", "utf8"));
  const perkKeys = Object.keys(perkJson);
  if (perkKeys.length !== 35) throw new Error("expected 35 perks");
  const enumTxt = readFileSync(T + "clsf/PerkType.cs", "utf8");
  const perkEnum = new Map<string, number>();
  for (const m of enumTxt.matchAll(/^\s*(\w+) = (-?\d+),?$/gm)) perkEnum.set(m[1], parseInt(m[2]));
  const perkTypeOf = (key: string): number => {
    const t = perkJson[key].type;
    if (!perkEnum.has(t)) throw new Error("enum missing for perk type " + t);
    return perkEnum.get(t)!;
  };

  // columns per branch for unlockedAfter
  const cols = new Map<string, Map<number, typeof panels>>();
  for (const p of nonDeath) {
    if (!cols.has(p.branch)) cols.set(p.branch, new Map());
    const cm = cols.get(p.branch)!;
    const kx = Math.round(p.x * 10);
    if (!cm.has(kx)) cm.set(kx, []);
    cm.get(kx)!.push(p);
  }
  for (const cm of cols.values()) for (const list of cm.values()) list.sort((a, b) => b.y - a.y);
  const columnOf = (p: (typeof panels)[0]) => Math.round(p.x * 10);
  const unlockedAfterOf = (p: (typeof panels)[0]): string[] => {
    const cm = cols.get(p.branch)!;
    const xs = [...cm.keys()].sort((a, b) => a - b);
    const i = xs.indexOf(columnOf(p));
    if (i <= 0) return [];
    return cm.get(xs[i - 1])!.map((q) => q.anchor);
  };

  const panelChild = (go: string, name: string): string => {
    const g = sm.gos[go];
    const c = g.children.filter((ch: string) => sm.gos[ch].name === name);
    if (c.length !== 1) throw new Error(`GO ${go} (${g.name}): child "${name}" count=${c.length}`);
    return c[0];
  };
  const compOn = (go: string, pred: (c: any) => boolean, label: string): string => {
    const g = sm.gos[go];
    for (const a of g.comps) { const c = sm.comps[a]; if (c && pred(c)) return a; }
    throw new Error(`GO ${go} (${g.name}): no comp ${label}`);
  };
  const isImg = (c: any) => c.guid === "fe87c0e1cc204ed48ad3b37840f39efc";
  const isTmp = (c: any) => c.guid === "f4688fdb7df04437aeb418b961361dc5";
  const isBtn = (c: any) => c.guid === "4e29b1a8efbd4b44bb3f3716e73f07ff";

  const makePanelEdit = (p: (typeof panels)[0], perkKey: string, deathNum: number) => {
    const go = p.go;
    const btn = compOn(go, isBtn, "Button");
    const bg = compOn(panelChild(go, "BG"), isImg, "Image");
    const gold = compOn(panelChild(go, "Gold Outline"), isImg, "Image");
    const outline = compOn(panelChild(go, "Outline"), isImg, "Image");
    const icon = compOn(panelChild(go, "Icon"), isImg, "Image");
    const lock = compOn(panelChild(go, "Lock"), isImg, "Image");
    const qm = compOn(panelChild(go, "QuestionMark Icon"), isImg, "Image");
    const count = compOn(panelChild(go, "Count Label"), isTmp, "TMP");
    const unlocked = deathNum > 0 ? [] : unlockedAfterOf(p).map(R);
    const fields: Field[] = [
      F("perk", String(perkTypeOf(perkKey))),
      F("button", R(btn)),
      F("bg", R(bg)),
      F("icon", R(icon)),
      F("questionMarkIcon", R(qm)),
      F("lockImage", R(lock)),
      F("goldOutline", R(gold)),
      F("outline", R(outline)),
      F("countLabel", R(count)),
      F("bgDefaultColor", C(0.09772159, 0.33962262, 0.32579973, 1)),
      F("bgLockedColor", C(0.14901961, 0.14901961, 0.16862746, 1)),
      F("dormantIconTint", C(0.4, 0.4, 0.4, 1)),
      Floc("maxStringShort", "Upgrade Maxed Out short"),
      unlocked.length ? Flist("unlockedAfter", unlocked) : F("unlockedAfter", "[]"),
      F("deathPrestigeNum", String(deathNum)),
    ];
    return { anchor: p.anchor, fields };
  };
  nonDeath.forEach((p, i) => {
    const key = perkKeys[i];
    edits.push(makePanelEdit(p, key, 0));
    console.log(`  panel &${p.anchor} GO ${p.go} ${p.branch.padEnd(12)} (${p.x.toFixed(1)},${p.y.toFixed(1)}) -> perk ${i} ${key} (type ${perkTypeOf(key)}) after [${unlockedAfterOf(p).join(",")}]`);
  });
  death.forEach((p, i) => {
    const key = perkKeys[31 + i];
    edits.push(makePanelEdit(p, key, i + 1));
    console.log(`  panel &${p.anchor} GO ${p.go} Death(${p.x.toFixed(1)},${p.y.toFixed(1)}) -> death ${i + 1} perk ${31 + i} ${key} (type ${perkTypeOf(key)})`);
  });

  return { edits, goActive: [] as string[], extra: [] as any[] };
}

// ---------- PERSISTENT ----------
function persistEdits() {
  const { sm, mono } = loadSm("p");
  const edits: { anchor: string; fields: Field[] }[] = [];

  // SaveDataPanel &1722
  edits.push({
    anchor: "1722",
    fields: [
      F("exportButton", R("1477")),
      F("importButton", R("1602")),
      F("restoreButton", R("1553")),
      F("deletedSavesButton", R("2233")),
      F("label", R("1348")),
      F("labelLocalized", R("1604")),
      Floc("defaultHint", "Save Data Default Hint"),
      F("exportPopup", R("2083")),
      F("importPopup", R("1742")),
      F("restoreWarningPopup", R("2011")),
      F("restoreActPopup", R("1699")),
      F("restoreConfirmPopup", R("1490")),
      F("deletedSavePopup", R("1838")),
      F("noticePopup", R("1905")),
      Floc("nothingToRestoreString", "Save Restore Up To Date"),
      Floc("restoreFailedString", "Save Restore Failed"),
      Floc("deletedSaveFailedString", "Deleted Save Restore Failed"),
    ],
  });

  // ExportSavePopup &2083
  edits.push({
    anchor: "2083",
    fields: [
      F("panel", R("375")),
      F("inputBlocker", R("207")),
      F("button", R("2006")),
      F("scaleInDuration", "0.4"),
      F("scaleInEase", "27"),
      F("scaleOutDuration", "0.4"),
      F("scaleOutEase", "2"),
      F("label", R("1438")),
      F("labelLocalized", R("1899")),
      Floc("uploadingSaveString", "Save Data Uploading"),
      Floc("uploadingFailedString", "Save Data Failed Upload"),
      Floc("uploadingSuccessString", "Save Data Success Upload"),
      F("codeExpiresLabel", R("437")),
    ],
  });

  // ImportSavePopup &1742
  edits.push({
    anchor: "1742",
    fields: [
      F("panel", R("257")),
      F("inputBlocker", R("461")),
      F("button", R("1656")),
      F("importButton", R("2131")),
      F("codeInputfield", R("2112")),
      F("saveConflictPopup", R("1565")),
      F("canvasGroup", R("1329")),
      F("scaleInDuration", "0.4"),
      F("scaleInEase", "27"),
      F("scaleOutDuration", "0.4"),
      F("scaleOutEase", "2"),
      F("label", R("1341")),
      F("labelLocalized", R("2176")),
      Floc("downloadingInfoString", "Save Data Downloading Info"),
      Floc("downloadingSaveString", "Save Data Downloading"),
      Floc("downloadingInvalidCodeString", "Save Data Invalid Code"),
      Floc("downloadingFailedString", "Save Data Failed Download"),
      Floc("fullSaveString", "Save Import Failed"),
    ],
  });

  // RestoreConfirmPopup &1490
  edits.push({
    anchor: "1490",
    fields: [
      F("panel", R("125")),
      F("scaleInDuration", "0.4"),
      F("scaleInEase", "27"),
      F("scaleOutDuration", "0.4"),
      F("scaleOutEase", "2"),
      F("proceedButton", R("2249")),
      F("cancelButton", R("1620")),
      F("introLabel", R("1390")),
      F("statsLabel", R("1429")),
      F("questionLabel", R("1372")),
      Floc("introString", "Save Restore Confirm Intro"),
      Floc("questionString", "Save Restore Confirm Question"),
      Floc("actLine", "Save Restore Line Act"),
      Floc("jpLine", "Save Restore Line JP"),
      Floc("treeLine", "Save Restore Line Tree"),
      Floc("tokensLine", "Save Restore Line Tokens"),
      Floc("badgesLine", "Save Restore Line Badges"),
      Floc("challengesLine", "Save Restore Line Challenges"),
      Floc("allChallengesLine", "Save Restore Line All Challenges"),
      Floc("endingLine", "Save Restore Line Ending"),
    ],
  });

  // RestoreActPopup &1699
  edits.push({
    anchor: "1699",
    fields: [
      F("panel", R("237")),
      F("scaleInDuration", "0.4"),
      F("scaleInEase", "27"),
      F("scaleOutDuration", "0.4"),
      F("scaleOutEase", "2"),
      F("cancelButton", R("1651")),
      F("questionLabel", R("1422")),
      Floc("questionString", "Save Restore Act Question"),
      Flist("actButtons", [R("2110"), R("2136"), R("1678"), R("1618"), R("1762")]),
    ],
  });

  // NewGraphicsSettings &1844
  edits.push({
    anchor: "1844",
    fields: [
      F("fpsCapLeftButton", R("1958")),
      F("fpsCapRightButton", R("1880")),
      F("fpsCapLabel", R("1396")),
      F("vsyncToggle", R("1599")),
      Floc("fpsCapString", "Fps cap setting"),
      Floc("fpsUncappedString", "Fps cap uncapped setting"),
      F("applyButton", R("1533")),
      F("cancelButton", R("1749")),
    ],
  });

  // MobileFpsSettings &2142
  edits.push({
    anchor: "2142",
    fields: [
      F("leftButton", R("1720")),
      F("rightButton", R("1507")),
      F("label", R("1442")),
      Floc("fpsCapString", "Fps cap setting"),
    ],
  });

  // WristProtectionManager &1924
  edits.push({
    anchor: "1924",
    fields: [
      F("modeLabel", R("1423")),
      F("modeLabelLocalized", R("1478")),
      F("cycleLeftButton", R("1944")),
      F("cycleRightButton", R("2045")),
      FlocList("modeStrings", ["Wrist Protection Mode Classic", "Wrist Protection Mode Hover", "Wrist Protection Mode Click and hold"]),
    ],
  });

  // LocalizedStringWithValue &2188 (Controls hint)
  edits.push({
    anchor: "2188",
    fields: [F("label", R("1432")), Floc("localizedString", "Shortcut button hint"), Fq("value", "Q")],
  });

  return { edits, goActive: ["167", "447", "302", "147"], extra: [] as any[] };
}

// ---------- MAIN MENU ----------
function menuEdits() {
  const edits: { anchor: string; fields: Field[] }[] = [];
  const base = (panel: string, title: string, desc: string, button: string, buttonLabel: string): Field[] => [
    F("panel", R(panel)),
    F("titleLabel", R(title)),
    F("descriptionLabel", R(desc)),
    F("steamDescription", R("0")),
    F("button", R(button)),
    F("buttonLabel", R(buttonLabel)),
    F("blackscreen", R("0")),
    F("blackscreenAlpha", "0.63"),
    F("screenFit", R("0")),
    F("youveEarnedLabel", R("0")),
    F("buyButton", R("0")),
    F("discordButton", R("0")),
    F("continueButton", R("0")),
    F("scaleInDuration", "0.4"),
    F("scaleInEase", "27"),
    F("scaleOutDuration", "0.4"),
    F("scaleOutEase", "2"),
  ];
  // Data Consent Popup &1763 (GO 71)
  edits.push({ anchor: "1763", fields: base("303", "0", "1555", "2001", "1471") });
  // Save Error Popup &1767 (GO 110)
  edits.push({ anchor: "1767", fields: base("339", "1602", "1426", "1774", "1496") });
  // Intro Popup &1847 (GO 365)
  const intro = base("400", "1587", "1577", "1947", "1452");
  intro.find((f) => f.name === "buyButton")!.lines = ["  buyButton: {fileID: 2071}"];
  edits.push({ anchor: "1847", fields: intro });
  // Full Save Popup &1871 (GO 27)
  edits.push({ anchor: "1871", fields: base("436", "1524", "0", "1764", "1541") });
  // PurchaseFailedPopup &1872 (GO 28)
  edits.push({ anchor: "1872", fields: base("435", "1525", "0", "1765", "1540") });
  return { edits, goActive: [] as string[], extra: [] as any[] };
}

for (const [key, file, fn] of [
  ["g", WS + "Scenes/Game.unity", gameEdits],
  ["p", WS + "Scenes/Persistent.unity", persistEdits],
  ["m", WS + "Scenes/Main Menu.unity", menuEdits],
] as [string, string, () => { edits: { anchor: string; fields: Field[] }[]; goActive: string[]; extra: any[] }][]) {
  console.log("==== " + key + " " + file);
  const { edits, goActive, extra } = fn();
  console.log("  edits: " + edits.length + " goActive: [" + goActive.join(",") + "]");
  applyEdits(file, goActive, edits, extra);
}
console.log(ONLY_CHECK ? "CHECK ONLY (no writes)" : "DONE");
