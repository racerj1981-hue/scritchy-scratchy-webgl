using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Pointer = UnityEngine.InputSystem.Pointer;

// Runtime helpers called from IL patches applied to ScritchyGame.dll.
// Compiled with Roslyn csc against ScritchyGame.dll, UnityEngine.CoreModule and Unity.InputSystem.
public static class Patches
{
    private const float Deg2Rad = 0.017453292f;
    private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static object NewLocalizedString(string table, string key)
    {
        Assembly locAsm = Assembly.Load("Unity.Localization");
        Type locStringType = locAsm.GetType("UnityEngine.Localization.LocalizedString");
        Type tableRefType = locAsm.GetType("UnityEngine.Localization.Tables.TableReference");
        Type entryRefType = locAsm.GetType("UnityEngine.Localization.Tables.TableEntryReference");
        MethodInfo tableOp = tableRefType.GetMethod("op_Implicit", new Type[] { typeof(string) });
        MethodInfo entryOp = entryRefType.GetMethod("op_Implicit", new Type[] { typeof(string) });
        object tr = tableOp.Invoke(null, new object[] { table });
        object er = entryOp.Invoke(null, new object[] { key });
        ConstructorInfo ctor = locStringType.GetConstructor(new Type[] { tableRefType, entryRefType });
        return ctor.Invoke(new object[] { tr, er });
    }

    public static Task CompletedTask()
    {
        return Task.FromResult(0);
    }

    private static void SetField(object obj, string name, object value)
    {
        FieldInfo f = obj.GetType().GetField(name, Inst);
        if (f != null)
        {
            f.SetValue(obj, value);
        }
    }

    private static object GetField(object obj, string name)
    {
        FieldInfo f = obj.GetType().GetField(name, Inst);
        return f != null ? f.GetValue(obj) : null;
    }

    private static void SetProp(object obj, string name, object value)
    {
        PropertyInfo p = obj.GetType().GetProperty(name, Inst);
        if (p != null)
        {
            p.SetValue(obj, value, null);
            return;
        }
        SetField(obj, "<" + name + ">k__BackingField", value);
    }

    private static object GetProp(object obj, string name)
    {
        PropertyInfo p = obj.GetType().GetProperty(name, Inst);
        if (p != null)
        {
            return p.GetValue(obj, null);
        }
        return GetField(obj, "<" + name + ">k__BackingField");
    }

    // Clean replacement for DefaultInput..ctor (the recovered constructor mixed two
    // different input action wrapper types and produced invalid, non-working input setup).
    public static void InitDefaultInput(DefaultInput self)
    {
        InputSystem_Actions input = new InputSystem_Actions();
        SetField(self, "inputActions", input);
        InputSystem_Actions.DefaultActions d = input.Default;

        SetField(self, "_clickAction", d.Press);
        SetField(self, "_positionAction", d.Position);
        SetField(self, "_backAction", d.Back);
        SetField(self, "_escapeAction", d.Escape);
        SetField(self, "_claimButton", d.Claim);
        SetField(self, "_spellBookButton", d.SpellBook);
        SetField(self, "_trashButton", d.Trash);
        SetField(self, "_positionDeltaAction", d.PositionDelta);
        SetField(self, "_rightTriggerAction", d.RightTrigger);
        SetField(self, "_leftTriggerAction", d.LeftTrigger);

        MethodInfo miPress = typeof(DefaultInput).GetMethod("OnPointerPress", Inst);
        if (miPress != null)
        {
            Delegate pressHandler = Delegate.CreateDelegate(typeof(Action<InputAction.CallbackContext>), self, miPress);
            d.Press.performed += (Action<InputAction.CallbackContext>)pressHandler;
        }

        MethodInfo miDevice = typeof(DefaultInput).GetMethod("OnDeviceChange", Inst);
        if (miDevice != null)
        {
            Delegate devHandler = Delegate.CreateDelegate(typeof(Action<InputDevice, InputDeviceChange>), self, miDevice);
            InputSystem.onDeviceChange += (Action<InputDevice, InputDeviceChange>)devHandler;
        }

        InputDevice last = null;
        if (Gamepad.current != null) last = Gamepad.current;
        else if (Keyboard.current != null) last = Keyboard.current;
        else if (Mouse.current != null) last = Mouse.current;
        else if (Touchscreen.current != null) last = Touchscreen.current;
        else if (Pen.current != null) last = Pen.current;
        SetProp(self, "LastDevice", last);

        d.Press.Enable();
        d.Position.Enable();
        d.Back.Enable();
        d.Escape.Enable();
        d.Claim.Enable();
        d.SpellBook.Enable();
        d.Trash.Enable();
        d.PositionDelta.Enable();
        d.RightTrigger.Enable();
        d.LeftTrigger.Enable();

        SetField(self, "_switch2PointerInput", new Switch2PointerInput());
        SetField(self, "_virtualCursorPosition", new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
        SetField(self, "_lastGamepadActivity", Gamepad.current != null ? Time.unscaledTime : float.NegativeInfinity);

        Action<InputAction.CallbackContext> posHandler = delegate(InputAction.CallbackContext ctx)
        {
            InputDevice device = ctx.control != null ? ctx.control.device : null;
            if (device == null)
            {
                return;
            }
            if (device is Mouse)
            {
                SetProp(self, "LastDevice", device);
            }
            else if (!(device is Touchscreen) && !(device is Pen))
            {
                return;
            }
            Pointer active = (Pointer)GetField(self, "_activePointer");
            Vector2 pos = active != null ? active.position.ReadValue() : ctx.ReadValue<Vector2>();
            SetField(self, "_virtualCursorPosition", pos);
            SetField(self, "_lastPointerActivity", Time.unscaledTime);
        };
        d.Position.performed += posHandler;
    }

    public static void InvokeAction(object action, object arg)
    {
        Delegate d = action as Delegate;
        if (d != null)
        {
            d.DynamicInvoke(new object[] { arg });
        }
    }

    public static void InitAutoScrolling(AutoScrolling self)
    {
        InputSystem_Actions input = new InputSystem_Actions();
        SetField(self, "inputActions", input);
        InputAction nav = input.Default.NavigateUI;
        nav.Enable();
        SetField(self, "navigateInput", nav);
    }

    public static void InitCreditsScroller(CreditsScroller self)
    {
        InputSystem_Actions input = new InputSystem_Actions();
        SetField(self, "inputActions", input);
        InputAction nav = input.Default.NavigateUI;
        nav.Enable();
        SetField(self, "navigateInput", nav);

        object scrollRect = GetField(self, "scrollRect");
        if (scrollRect != null)
        {
            PropertyInfo contentProp = scrollRect.GetType().GetProperty("content", Inst);
            object content = contentProp != null ? contentProp.GetValue(scrollRect, null) : null;
            Component contentComp = content as Component;
            Type vlgType = Type.GetType("UnityEngine.UI.VerticalLayoutGroup, UnityEngine.UI");
            if (contentComp != null && vlgType != null)
            {
                Component vlg = contentComp.GetComponent(vlgType);
                if (vlg != null)
                {
                    PropertyInfo paddingProp = vlgType.GetProperty("padding", Inst);
                    object padding = paddingProp != null ? paddingProp.GetValue(vlg, null) : null;
                    FieldInfo bottomField = padding != null ? padding.GetType().GetField("bottom", Inst) : null;
                    if (bottomField != null)
                    {
                        SetField(self, "bottomPadding", bottomField.GetValue(padding));
                    }
                }
            }
        }
    }

    private static object FindLocalizeEvent(GameObject go)
    {
        if (go == null) return null;
        foreach (Component c in go.GetComponents<Component>())
        {
            if (c != null && c.GetType().FullName == "UnityEngine.Localization.Components.LocalizeStringEvent") return c;
        }
        return null;
    }

    private static TextMeshProUGUI FindTmp(Transform parent, string path)
    {
        if (parent == null) return null;
        Transform t = parent.Find(path);
        return t != null ? t.GetComponent<TextMeshProUGUI>() : null;
    }

    // The ticket prefabs lost the serialized fields of the Ticket and TicketInfoPanel scripts.
    // Find the same references by hierarchy name so the original Awake/UpdateData logic can run.
    // The reveal highlight flash uses DOTween module helpers that fail in this build.
    // It is cosmetic only, so skip it and keep the highlight sprite transparent.
    // WebGL performance: Graphics.DrawTexture creates several new GPU buffers per call, and the
    // scratch brush calls it once per interpolated stamp (hundreds per mouse move). The visual
    // scratch mask is instead built on the CPU from maskPixels and uploaded once per frame.
    private class ScratchMaskState
    {
        public Texture2D tex;
        public Color32[] colors;
        public float[] initial;
        public FieldInfo scratchedField;
        public FieldInfo maskField;
        public int lastScratched;
    }

    private static readonly Dictionary<object, ScratchMaskState> scratchMasks = new Dictionary<object, ScratchMaskState>();

    public static void SkipDrawTexture(Rect rect, Texture texture)
    {
    }

    public static void SetupScratchMask(SymbolSlot self)
    {
        try
        {
            if (self == null || scratchMasks.ContainsKey(self)) return;
            Material mat = GetField(self, "maskMaterial") as Material;
            RenderTexture rt = GetField(self, "maskTexture") as RenderTexture;
            float[] mask = GetField(self, "maskPixels") as float[];
            if (mat == null || rt == null || mask == null) return;
            int w = rt.width;
            int h = rt.height;
            if (w <= 0 || h <= 0 || mask.Length != w * h) return;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.name = "ScratchMaskCpu";
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] colors = new Color32[mask.Length];
            tex.SetPixels32(colors);
            tex.Apply(false, false);
            mat.SetTexture("_MaskTex", tex);
            ScratchMaskState st = new ScratchMaskState();
            st.tex = tex;
            st.colors = colors;
            st.initial = (float[])mask.Clone();
            st.scratchedField = self.GetType().GetField("scratchedPixels", Inst);
            st.maskField = self.GetType().GetField("maskPixels", Inst);
            st.lastScratched = st.scratchedField != null ? (int)st.scratchedField.GetValue(self) : 0;
            scratchMasks[self] = st;
        }
        catch (Exception) { }
    }

    public static void TickScratchMask(SymbolSlot self)
    {
        try
        {
            ScratchMaskState st;
            if (self == null || !scratchMasks.TryGetValue(self, out st)) return;
            if (self.IsScratched || st.scratchedField == null || st.maskField == null) return;
            int scratched = (int)st.scratchedField.GetValue(self);
            if (scratched == st.lastScratched) return;
            st.lastScratched = scratched;
            float[] mask = st.maskField.GetValue(self) as float[];
            if (mask == null || mask.Length != st.colors.Length) return;
            float[] initial = st.initial;
            Color32[] colors = st.colors;
            for (int i = 0; i < mask.Length; i++)
            {
                float a = mask[i] - initial[i];
                byte v = a <= 0f ? (byte)0 : (a >= 1f ? (byte)255 : (byte)(a * 255f));
                colors[i] = new Color32(255, 255, 255, v);
            }
            st.tex.SetPixels32(colors);
            st.tex.Apply(false, false);
        }
        catch (Exception) { }
    }

    public static void CleanupScratchMask(SymbolSlot self)
    {
        if (self == null) return;
        scratchFast.Remove(self);
        try
        {
            ScratchMaskState st;
            if (!scratchMasks.TryGetValue(self, out st)) return;
            scratchMasks.Remove(self);
            if (st.tex != null) UnityEngine.Object.Destroy(st.tex);
        }
        catch (Exception) { }
    }

    // WebGL performance: the original ComputeNewlyScratchedPixels calls the Texture.width/height
    // getters through virtual invokers inside the per-pixel loops. A mouse move creates one stamp
    // per scratch-mask pixel of stroke (hundreds per move), which made every move stall for hundreds
    // of milliseconds. This version caches the sizes and arrays and only visits the pixels that are
    // inside the mask. It does the same updates to maskPixels, scratchedPixels and scratchedParticles.
    private class ScratchFastState
    {
        public RenderTexture maskTex;
        public int maskW;
        public int maskH;
        public float[] maskPixels;
        public Texture2D brushTex;
        public int brushW;
        public int brushH;
        public Color[] brushPixels;
        public List<Vector2Int> particles;
        public FieldInfo maskTexField;
        public FieldInfo brushTexField;
        public FieldInfo brushPixelsField;
        public FieldInfo maskPixelsField;
        public FieldInfo scratchedField;
        public FieldInfo particlesField;
    }

    private static readonly Dictionary<object, ScratchFastState> scratchFast = new Dictionary<object, ScratchFastState>();

    public static void ComputeNewlyScratchedPixelsFast(SymbolSlot self, Vector2 uv)
    {
        if (self == null) return;
        try
        {
            ScratchFastState st;
            if (!scratchFast.TryGetValue(self, out st))
            {
                st = new ScratchFastState();
                Type t = self.GetType();
                st.maskTexField = t.GetField("maskTexture", Inst);
                st.brushTexField = t.GetField("brushTexture", Inst);
                st.brushPixelsField = t.GetField("brushTexturePixels", Inst);
                st.maskPixelsField = t.GetField("maskPixels", Inst);
                st.scratchedField = t.GetField("scratchedPixels", Inst);
                st.particlesField = t.GetField("scratchedParticles", Inst);
                if (st.maskTexField == null || st.brushTexField == null || st.brushPixelsField == null || st.maskPixelsField == null || st.scratchedField == null || st.particlesField == null) return;
                st.particles = st.particlesField.GetValue(self) as List<Vector2Int>;
                scratchFast[self] = st;
            }
            RenderTexture maskTex = st.maskTexField.GetValue(self) as RenderTexture;
            if (ReferenceEquals(maskTex, null)) return;
            if (!ReferenceEquals(maskTex, st.maskTex))
            {
                st.maskTex = maskTex;
                st.maskW = maskTex.width;
                st.maskH = maskTex.height;
                st.maskPixels = st.maskPixelsField.GetValue(self) as float[];
            }
            Texture2D brushTex = st.brushTexField.GetValue(self) as Texture2D;
            if (ReferenceEquals(brushTex, null)) return;
            if (!ReferenceEquals(brushTex, st.brushTex))
            {
                st.brushTex = brushTex;
                st.brushW = brushTex.width;
                st.brushH = brushTex.height;
                st.brushPixels = st.brushPixelsField.GetValue(self) as Color[];
            }
            int mw = st.maskW;
            int mh = st.maskH;
            int bw = st.brushW;
            int bh = st.brushH;
            float[] maskPixels = st.maskPixels;
            Color[] brushPixels = st.brushPixels;
            if (mw <= 0 || mh <= 0 || bw <= 0 || bh <= 0) return;
            if (maskPixels == null || brushPixels == null) return;
            if (maskPixels.Length < mw * mh || brushPixels.Length < bw * bh) return;
            int startX = (int)((float)mw * uv.x - (float)bw * 0.5f);
            int startY = (int)((float)mh * uv.y - (float)bh * 0.5f);
            int x0 = startX < 0 ? 0 : startX;
            int x1 = startX + bw > mw ? mw : startX + bw;
            int y0 = startY < 0 ? 0 : startY;
            int y1 = startY + bh > mh ? mh : startY + bh;
            if (x0 >= x1 || y0 >= y1) return;
            int scratched = (int)st.scratchedField.GetValue(self);
            List<Vector2Int> particles = st.particles;
            int by0 = y0 - startY;
            int by1 = y1 - startY;
            for (int bx = x0 - startX; bx < x1 - startX; bx++)
            {
                int col = startX + bx;
                for (int by = by0; by < by1; by++)
                {
                    float a = brushPixels[by * bw + bx].a;
                    int idx = (startY + by) * mw + col;
                    float prev = maskPixels[idx];
                    float next = prev + a;
                    if (prev <= 0.5f && 0.5f < next)
                    {
                        scratched++;
                        if (particles != null) particles.Add(new Vector2Int(col, startY + by));
                    }
                    maskPixels[idx] = next;
                }
            }
            st.scratchedField.SetValue(self, scratched);
        }
        catch (Exception) { }
    }

    public static void PrepareSlotReveal(SymbolSlot self)
    {
        try { SetField(self, "showHighlightFlash", false); } catch (Exception) { }
        try
        {
            SpriteRenderer sr = GetField(self, "highlight") as SpriteRenderer;
            if (sr != null) sr.color = new Color(1f, 1f, 1f, 0f);
        }
        catch (Exception) { }
    }

    // The desk and the room background are SymbolSlots too (their coating is the desk wood and the
    // room layers). A scratch stroke must only reach the open ticket's own slots, or the ending's
    // slot while the ending runs. Otherwise strokes cut holes in the desk and room masks and the
    // Horizon sky layer shows through as a purple/orange ring or shard.
    public static bool CanScratchSlot(SymbolSlot self)
    {
        try
        {
            if (self == null) return true;
            Player player = SingletonMonoBehaviour<Player>.Current;
            Ticket openTicket = (player != null && player.Scratching != null) ? player.Scratching.CurrentTicket : null;
            Ticket slotTicket = self.Ticket;
            if (slotTicket != null)
            {
                return openTicket != null && slotTicket == openTicket;
            }
            EndingManager ending = SingletonMonoBehaviour<EndingManager>.Current;
            return ending != null && ending.IsScratchingSlot;
        }
        catch (Exception)
        {
            return true;
        }
    }

    public static bool CheckGenerateCustomTicket(ProgressionManager self, Ticket ticket, out List<SymbolData> symbols)
    {
        symbols = null;
        if (ticket == null || ticket.Data == null) return false;
        try
        {
            EndingManager em = SingletonMonoBehaviour<EndingManager>.Current;
            if (em != null && em.Beach != null && em.Beach.TryGetTicketSymbols(ticket, out symbols)) return true;
        }
        catch (Exception) { }
        try
        {
            if (SuperFinalChance.TryGetSettledSymbols(ticket, out symbols)) return true;
        }
        catch (Exception) { }
        try
        {
            if (!(ticket.Data.id == "Day Job") || 1 <= SaveData.Current.GetTicketProgressionData("Day Job").level) return false;
            List<SymbolData> list = new List<SymbolData>();
            List<SymbolData> symbols2 = ticket.Data.symbols;
            SymbolData item = symbols2.Find(delegate(SymbolData s) { return s.id == "Clean"; });
            if (item == null) return false;
            list.Add(item);
            symbols = list;
            return true;
        }
        catch (Exception) { symbols = null; return false; }
    }

    public static void RestoreTicketRefs(Ticket self)
    {
        Transform root = self.transform;
        Transform canvas = root.Find("Canvas");
        Transform cashOut = canvas != null ? canvas.Find("Cash Out Button") : null;
        Transform info = canvas != null ? canvas.Find("Info Panel") : null;
        Transform symbols = root.Find("Symbols");
        Transform printed = root.Find("Printed Overlay");
        Transform bg = root.Find("BG");
        Transform gamepad = canvas != null ? canvas.Find("GamepadInstructions") : null;
        Transform finalChance = canvas != null ? canvas.Find("Final Chance Win Chance panel") : null;

        SetField(self, "symbolsParent", symbols != null ? symbols.gameObject : null);
        SetField(self, "label", FindTmp(canvas, "Label"));
        SetField(self, "scratchStrengthTooLowLabel", FindTmp(canvas, "Scratch Strength Too Low Label"));
        SetField(self, "multLabel", FindTmp(canvas, "Mult Label"));
        SetField(self, "cashOutButtonLabel", FindTmp(cashOut, "Label"));
        SetField(self, "cashOutSoulIcon", cashOut != null && cashOut.Find("Soul Icon") != null ? cashOut.Find("Soul Icon").gameObject : null);
        SetField(self, "printedOverlay", printed != null ? printed.gameObject : null);
        SetField(self, "bg", bg != null ? bg.GetComponent<SpriteRenderer>() : null);
        SetField(self, "sortingGroup", self.GetComponent<SortingGroup>());
        SetField(self, "canvas", canvas != null ? canvas.GetComponent<Canvas>() : null);
        SetField(self, "gamepadScratchInstructions", gamepad != null ? gamepad.gameObject : null);
        SetField(self, "finalChanceWinChancePanel", finalChance != null ? finalChance.gameObject : null);
        self.cashOutButton = cashOut != null ? cashOut.GetComponent<Button>() : null;
        self.infoPanel = info != null ? info.GetComponent<TicketInfoPanel>() : null;
        self.boundsCol = self.GetComponent<Collider2D>();
        self.scratchStrengthTooLowLabel = FindTmp(canvas, "Scratch Strength Too Low Label");
        self.IsCircular = self.GetComponent<CircleCollider2D>() != null;
        try { self.superFinalChance = self.GetComponentInChildren<SuperFinalChance>(true); } catch (Exception) { }
    }

    public static void RestoreTicketInfoPanelRefs(TicketInfoPanel self)
    {
        Transform root = self.transform;
        Transform title = root.Find("Title");
        Transform desc = root.Find("Description");
        SetField(self, "titleLabel", title != null ? title.GetComponent<TextMeshProUGUI>() : null);
        SetField(self, "titleLabelLocalize", title != null ? FindLocalizeEvent(title.gameObject) : null);
        SetField(self, "descriptionLabel", desc != null ? desc.GetComponent<TextMeshProUGUI>() : null);
        SetField(self, "descriptionLabelLocalize", desc != null ? FindLocalizeEvent(desc.gameObject) : null);
        SetField(self, "hardnessLabel", FindTmp(root, "Hardness Label"));
        SetField(self, "rewardGroups", new List<TicketRewardInfoGroup>(self.GetComponentsInChildren<TicketRewardInfoGroup>(true)));
        SetField(self, "ticketsToShowCount", new List<string>());
        try { SetField(self, "hardnessString", NewLocalizedString("UI", "Ticket hardness")); } catch (Exception) { }
    }

    public static void FinalizeTicketInfoPanel(TicketInfoPanel self, Ticket ticket)
    {
        try
        {
            if (ticket == null || ticket.Data == null) return;
            TextMeshProUGUI title = GetField(self, "titleLabel") as TextMeshProUGUI;
            TextMeshProUGUI desc = GetField(self, "descriptionLabel") as TextMeshProUGUI;
            string sharedId = ticket.Data.SharedID;
            if (title != null)
            {
                string name = null;
                try { name = LocalizationManager.Current.GetString(sharedId + "_name"); } catch (Exception) { }
                if (string.IsNullOrEmpty(name) || name.StartsWith("No translation")) name = sharedId;
                title.text = name;
            }
            if (desc != null)
            {
                string text = null;
                try { text = LocalizationManager.Current.GetString(sharedId + "_description"); } catch (Exception) { }
                if (string.IsNullOrEmpty(text) || text.StartsWith("No translation")) text = ticket.Data.description;
                if (!string.IsNullOrEmpty(text)) desc.text = text;
            }
        }
        catch (Exception) { }
    }

    public static float CosRad(float rad)
    {
        return (float)Math.Cos(rad);
    }

    public static bool IsRectTransformActive(RectTransform panel)
    {
        return panel != null && panel.gameObject.activeSelf;
    }

    public static bool PrestigeWarningActive(PrestigeManager self)
    {
        WarningPopup warningPopup = GetField(self, "prestigeWarningPopup") as WarningPopup;
        if (warningPopup == null)
        {
            return false;
        }
        try
        {
            return warningPopup.IsActive;
        }
        catch
        {
            return false;
        }
    }

    public static void InitShopPanelLevelLabel(ShopPanelLevelLabel self, string id)
    {
        SetProp(self, "ID", id);
        TextMeshProUGUI tmp = self.GetComponent<TextMeshProUGUI>();
        if (tmp == null) tmp = self.GetComponentInChildren<TextMeshProUGUI>(true);
        if (tmp != null && Ticket.IsFinalChanceTicket(id))
        {
            tmp.gameObject.SetActive(false);
        }
        UpdateShopPanelLevelLabel(self);
    }

    public static void UpdateShopPanelLevelLabel(ShopPanelLevelLabel self)
    {
        string id = self.ID;
        if (id == null || Ticket.IsFinalChanceTicket(id))
        {
            return;
        }
        TextMeshProUGUI tmp = self.GetComponent<TextMeshProUGUI>();
        if (tmp == null) tmp = self.GetComponentInChildren<TextMeshProUGUI>(true);
        if (tmp == null) return;
        StaticData sd = SingletonMonoBehaviour<StaticData>.Current;
        if (sd == null) return;
        if (sd.ticketData.ContainsKey(id))
        {
            TicketProgressionManager tpm = SingletonMonoBehaviour<TicketProgressionManager>.Current;
            if (tpm != null && tpm.IsMaxed(id))
            {
                tmp.text = "Max";
                return;
            }
            TicketProgressionData tpd = SaveData.Current.GetTicketProgressionData(id);
            tmp.text = "Lvl " + (tpd != null ? tpd.level : 0);
            return;
        }
        if (!sd.upgradeData.ContainsKey(id)) return;
        if (self.IsScratchTool)
        {
            Player player = SingletonMonoBehaviour<Player>.Current;
            if (player == null || player.Scratching == null || player.Scratching.Tool == null) return;
            int strength = player.Scratching.Tool.GetStrength(id);
            tmp.text = "Strength " + strength;
            return;
        }
        UpgradeData ud = sd.GetUpgradeData(id);
        if (ud == null) return;
        int maxLevel = ChallengeRules.GetMaxUpgradeLevel(ud);
        UpgradeSaveData usd = SaveData.Current.GetUpgradeSaveData(id);
        if (maxLevel != 0 && usd != null && usd.buyCount >= maxLevel)
        {
            tmp.text = (ud.upgradeCount == 1) ? "Owned" : "Maxed";
            return;
        }
        if (ud.upgradeCount == 1)
        {
            tmp.transform.parent.gameObject.SetActive(false);
            return;
        }
        tmp.transform.parent.gameObject.SetActive(true);
        tmp.text = "Lvl " + (usd != null ? usd.buyCount : 0);
    }

    public static bool ChallengeUnlockTryParse(string entry, out ChallengeUnlockCondition condition, out string error)
    {
        condition = default;
        error = null;
        if (entry == null)
        {
            error = "Unknown unlock condition ''";
            return false;
        }
        var pair = SheetEntries.SplitKeyValue(entry);
        string text = pair.Item1;
        string text2 = pair.Item2;
        if (!string.IsNullOrEmpty(text) && char.IsLetter(text[0]) && Enum.TryParse<ChallengeUnlock>(text, out condition.type))
        {
            switch (condition.type)
            {
                case ChallengeUnlock.Deaths:
                case ChallengeUnlock.Act:
                case ChallengeUnlock.Challenges:
                    if (int.TryParse(text2, out condition.count) && condition.count >= 0)
                    {
                        return true;
                    }
                    error = "Bad unlock condition '" + entry + "'";
                    return false;
                case ChallengeUnlock.Credits:
                case ChallengeUnlock.AllChallenges:
                    if (text2 == "")
                    {
                        return true;
                    }
                    error = "'" + entry + "' takes no value";
                    return false;
                default:
                    if (text2 != "")
                    {
                        condition.id = text2;
                        return true;
                    }
                    error = "'" + entry + "' needs a name";
                    return false;
            }
        }
        error = "Unknown unlock condition '" + entry + "'";
        return false;
    }

    public static void DefaultInputOnPointerPress(DefaultInput self, InputAction.CallbackContext context)
    {
        if (!context.ReadValueAsButton())
        {
            return;
        }
        InputDevice device = context.control != null ? context.control.device : null;
        if (device != null && device is Pointer && (!(device is Touchscreen) || Pen.current == null || !Pen.current.tip.isPressed))
        {
            SetProp(self, "LastDevice", device);
            SetField(self, "_activePointer", device);
            SetField(self, "_virtualCursorPosition", ((Pointer)device).position.ReadValue());
            SetField(self, "_lastPointerActivity", Time.unscaledTime);
        }
    }
}
