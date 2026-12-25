using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

class PatchGame
{
    static ModuleDefinition module;
    static MethodDefinition curMethod;

    static void ClearBody(MethodDefinition m)
    {
        m.Body.Instructions.Clear();
        m.Body.ExceptionHandlers.Clear();
        m.Body.Variables.Clear();
        m.Body.InitLocals = true;
        m.Body.MaxStackSize = 8;
    }

    static void PatchMainMenuCctor(AssemblyDefinition asm, MethodReference newLocRef)
    {
        TypeDefinition t = asm.MainModule.GetType("MainMenuManager");
        if (t == null) { Console.WriteLine("ERROR: MainMenuManager type not found"); return; }
        MethodDefinition cctor = t.Methods.FirstOrDefault(x => x.Name == ".cctor");
        if (cctor == null) { Console.WriteLine("ERROR: MainMenuManager..cctor not found"); return; }
        var fields = new Dictionary<string, FieldDefinition>();
        foreach (FieldDefinition f in t.Fields) fields[f.Name] = f;
        string[][] items = new string[][] {
            new string[] { "saveErrorTitle", "UI", "Save Error Title" },
            new string[] { "saveErrorText", "UI", "Save Error Description" },
            new string[] { "continueString", "UI", "Continue Button" }
        };
        ClearBody(cctor);
        ILProcessor il = cctor.Body.GetILProcessor();
        foreach (string[] item in items)
        {
            if (!fields.ContainsKey(item[0])) { Console.WriteLine("ERROR: field " + item[0] + " not found"); continue; }
            il.Emit(OpCodes.Ldstr, item[1]);
            il.Emit(OpCodes.Ldstr, item[2]);
            il.Emit(OpCodes.Call, newLocRef);
            il.Emit(OpCodes.Castclass, fields[item[0]].FieldType);
            il.Emit(OpCodes.Stsfld, fields[item[0]]);
        }
        il.Emit(OpCodes.Ret);
        Console.WriteLine("Patched MainMenuManager..cctor (" + cctor.Body.Instructions.Count + " instr)");
    }

    static void PatchAssignSymbols(AssemblyDefinition asm)
    {
        TypeDefinition t = asm.MainModule.GetType("StaticData");
        if (t == null) { Console.WriteLine("ERROR: StaticData not found"); return; }
        MethodDefinition m = t.Methods.FirstOrDefault(x => x.Name == "AssignSymbols");
        if (m == null) { Console.WriteLine("ERROR: AssignSymbols not found"); return; }
        FieldDefinition ticketField = t.Fields.FirstOrDefault(x => x.Name == "ticketData");
        FieldDefinition groupedField = t.Fields.FirstOrDefault(x => x.Name == "groupedSymbols");
        if (ticketField == null || groupedField == null) { Console.WriteLine("ERROR: StaticData fields missing"); return; }
        int replaced = 0;
        var ins = m.Body.Instructions;
        for (int i = 0; i < ins.Count; i++)
        {
            Instruction call = ins[i];
            GenericInstanceMethod gim = call.Operand as GenericInstanceMethod;
            if (call.OpCode != OpCodes.Call || gim == null) continue;
            if (gim.ElementMethod.DeclaringType.FullName != "__Rewind" || gim.ElementMethod.Name != "Opaque") continue;
            if (gim.GenericArguments.Count != 1) continue;
            string argType = gim.GenericArguments[0].FullName;
            FieldDefinition target = null;
            if (argType == "System.Collections.Generic.Dictionary`2<System.String,TicketData>") target = ticketField;
            else if (argType == "System.Collections.Generic.Dictionary`2<System.String,System.Collections.Generic.List`1<SymbolData>>") target = groupedField;
            if (target == null)
            {
                Console.WriteLine("NOTE: unmatched Opaque<" + argType + "> in AssignSymbols");
                continue;
            }
            if (i > 0 && ins[i - 1].OpCode == OpCodes.Ldstr)
            {
                ins[i - 1].OpCode = OpCodes.Ldarg_0;
                ins[i - 1].Operand = null;
            }
            else
            {
                Console.WriteLine("WARN: expected ldstr before Opaque call at index " + i);
            }
            call.OpCode = OpCodes.Ldfld;
            call.Operand = target;
            replaced++;
        }
        Instruction bogusThis = FindIns(m, 0x000b);
        if (bogusThis != null && bogusThis.OpCode == OpCodes.Ldarg_0)
        {
            bogusThis.OpCode = OpCodes.Ldnull;
            bogusThis.Operand = null;
            Console.WriteLine("Patched StaticData.AssignSymbols: nulled bogus list=this store");
        }
        Console.WriteLine("Patched StaticData.AssignSymbols: replaced " + replaced + " Opaque calls");
    }

    static void PatchNoOp(AssemblyDefinition asm, string typeName, params string[] methodNames)
    {
        TypeDefinition t = asm.MainModule.GetType(typeName);
        if (t == null) { Console.WriteLine("ERROR: type " + typeName + " not found"); return; }
        foreach (string mn in methodNames)
        {
            int count = 0;
            foreach (MethodDefinition m in t.Methods)
            {
                if (m.Name != mn) continue;
                ClearBody(m);
                m.Body.GetILProcessor().Emit(OpCodes.Ret);
                count++;
            }
            Console.WriteLine("Patched no-op " + typeName + "::" + mn + " (" + count + ")");
        }
    }

    static void PatchReturnNull(AssemblyDefinition asm, string typeName, string methodName)
    {
        TypeDefinition t = asm.MainModule.GetType(typeName);
        if (t == null) { Console.WriteLine("ERROR: type " + typeName + " not found"); return; }
        foreach (MethodDefinition m in t.Methods)
        {
            if (m.Name != methodName) continue;
            ClearBody(m);
            ILProcessor il = m.Body.GetILProcessor();
            il.Emit(OpCodes.Ldnull);
            il.Emit(OpCodes.Ret);
            Console.WriteLine("Patched return-null " + typeName + "::" + methodName);
        }
    }

    static void FixBadForeachCatchHandlers(AssemblyDefinition asm)
    {
        int fixedCount = 0;
        List<TypeDefinition> allTypes = new List<TypeDefinition>();
        foreach (TypeDefinition t in asm.MainModule.Types) CollectTypes(t, allTypes);
        foreach (TypeDefinition t in allTypes)
        {
            foreach (MethodDefinition m in t.Methods)
            {
                if (!m.HasBody || m.Body.ExceptionHandlers.Count == 0) continue;
                List<ExceptionHandler> handlers = new List<ExceptionHandler>(m.Body.ExceptionHandlers);
                ILProcessor il = m.Body.GetILProcessor();
                foreach (ExceptionHandler eh in handlers)
                {
                    if (eh.HandlerType != ExceptionHandlerType.Catch) continue;
                    if (eh.HandlerStart == null) continue;
                    List<Instruction> block = new List<Instruction>();
                    bool bad = false;
                    Instruction cur = eh.HandlerStart;
                    while (cur != null && cur != eh.HandlerEnd)
                    {
                        block.Add(cur);
                        if (cur.OpCode == OpCodes.Stfld)
                        {
                            FieldReference fr = cur.Operand as FieldReference;
                            if (fr != null && fr.Name == "_list" && fr.DeclaringType.FullName.Contains("Enumerator")) bad = true;
                        }
                        cur = cur.Next;
                    }
                    if (!bad) continue;
                    Instruction rethrowIns = Instruction.Create(OpCodes.Rethrow);
                    if (eh.HandlerEnd != null) il.InsertBefore(eh.HandlerEnd, rethrowIns);
                    else il.Append(rethrowIns);
                    foreach (Instruction bi in block) m.Body.Instructions.Remove(bi);
                    eh.HandlerStart = rethrowIns;
                    fixedCount++;
                    Console.WriteLine("Fixed bad foreach catch handler in " + t.FullName + "::" + m.Name);
                }
            }
        }
        Console.WriteLine("Bad foreach catch handlers fixed: " + fixedCount);
    }

    static MethodReference HelperRef(AssemblyDefinition asm, AssemblyDefinition patchesAsm, string name, params TypeReference[] paramTypes)
    {
        TypeDefinition patchType = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition def = patchType.Methods.FirstOrDefault(x => x.Name == name && x.Parameters.Count == paramTypes.Length);
        if (def == null) { Console.WriteLine("ERROR: helper Patches::" + name + " not found"); return null; }
        MethodReference mr = new MethodReference(def.Name, asm.MainModule.TypeSystem.Void, asm.MainModule.ImportReference(def.DeclaringType));
        mr.HasThis = false;
        foreach (TypeReference pt in paramTypes) mr.Parameters.Add(new ParameterDefinition(pt));
        return mr;
    }

    static TypeReference MapHelperType(ModuleDefinition mod, TypeReference t)
    {
        ByReferenceType br = t as ByReferenceType;
        if (br != null) return new ByReferenceType(MapHelperType(mod, br.ElementType));
        ArrayType arr = t as ArrayType;
        if (arr != null) return new ArrayType(MapHelperType(mod, arr.ElementType));
        GenericInstanceType git = t as GenericInstanceType;
        if (git != null)
        {
            GenericInstanceType ng = new GenericInstanceType(MapHelperType(mod, git.ElementType));
            foreach (TypeReference ga in git.GenericArguments) ng.GenericArguments.Add(MapHelperType(mod, ga));
            return ng;
        }
        AssemblyNameReference anr = t.Scope as AssemblyNameReference;
        if (anr != null && anr.Name == mod.Assembly.Name.Name)
        {
            TypeDefinition td = mod.GetType(t.FullName);
            if (td != null) return td;
        }
        if (t.Module == mod) return t;
        return mod.ImportReference(t);
    }

    static MethodReference ImportHelper(AssemblyDefinition asm, MethodDefinition def)
    {
        ModuleDefinition mod = asm.MainModule;
        TypeReference declaring = mod.ImportReference(def.DeclaringType);
        TypeReference ret = MapHelperType(mod, def.ReturnType);
        MethodReference mr = new MethodReference(def.Name, ret, declaring);
        mr.HasThis = false;
        foreach (ParameterDefinition p in def.Parameters)
        {
            mr.Parameters.Add(new ParameterDefinition(MapHelperType(mod, p.ParameterType)));
        }
        return mr;
    }

    static void PatchReturnBool(AssemblyDefinition asm, string typeName, string methodName, bool value)
    {
        TypeDefinition t = asm.MainModule.GetType(typeName);
        if (t == null) { Console.WriteLine("ERROR: type " + typeName + " not found"); return; }
        foreach (MethodDefinition m in t.Methods)
        {
            if (m.Name != methodName) continue;
            ClearBody(m);
            ILProcessor il = m.Body.GetILProcessor();
            il.Emit(value ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Ret);
            Console.WriteLine("Patched return-bool " + typeName + "::" + methodName + " = " + value);
        }
    }

    static void PatchDefaultInput(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition t = asm.MainModule.GetType("DefaultInput");
        if (t == null) { Console.WriteLine("ERROR: DefaultInput type not found"); return; }
        TypeReference diType = asm.MainModule.GetType("DefaultInput");

        MethodDefinition ctor = t.Methods.FirstOrDefault(m => m.Name == ".ctor" && m.Parameters.Count == 0);
        if (ctor == null) { Console.WriteLine("ERROR: DefaultInput..ctor not found"); }
        else
        {
            MethodReference initRef = HelperRef(asm, patchesAsm, "InitDefaultInput", diType);
            if (initRef != null)
            {
                ClearBody(ctor);
                ILProcessor il = ctor.Body.GetILProcessor();
                MethodReference objCtor = new MethodReference(".ctor", asm.MainModule.TypeSystem.Void, asm.MainModule.TypeSystem.Object);
                objCtor.HasThis = true;
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Call, objCtor);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Call, initRef);
                il.Emit(OpCodes.Ret);
                Console.WriteLine("Patched DefaultInput..ctor -> Patches.InitDefaultInput");
            }
        }

        MethodDefinition press = t.Methods.FirstOrDefault(m => m.Name == "OnPointerPress");
        if (press == null) { Console.WriteLine("ERROR: DefaultInput.OnPointerPress not found"); }
        else
        {
            TypeReference cbType = asm.MainModule.GetTypeReferences().FirstOrDefault(x => x.FullName == "UnityEngine.InputSystem.InputAction/CallbackContext");
            if (cbType == null) { Console.WriteLine("ERROR: CallbackContext typeref not found"); }
            else
            {
                MethodReference pressRef = HelperRef(asm, patchesAsm, "DefaultInputOnPointerPress", diType, asm.MainModule.ImportReference(cbType));
                if (pressRef != null)
                {
                    ClearBody(press);
                    ILProcessor il = press.Body.GetILProcessor();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Ldarg_1);
                    il.Emit(OpCodes.Call, pressRef);
                    il.Emit(OpCodes.Ret);
                    Console.WriteLine("Patched DefaultInput.OnPointerPress -> Patches.DefaultInputOnPointerPress");
                }
            }
        }

        PatchNoOp(asm, "DefaultInput", "OnInputEvent");
        PatchReturnBool(asm, "DefaultInput", "HasInputActivity", false);
        PatchReturnBool(asm, "DefaultInput", "HasStickActivity", false);
    }

    static void PatchWithSelfHelper(AssemblyDefinition asm, AssemblyDefinition patchesAsm, string typeName, string methodName, string helperName)
    {
        TypeDefinition t = asm.MainModule.GetType(typeName);
        MethodDefinition m = t != null ? t.Methods.FirstOrDefault(x => x.Name == methodName) : null;
        if (m == null) { Console.WriteLine("ERROR: " + typeName + "::" + methodName + " not found"); return; }
        MethodReference helper = HelperRef(asm, patchesAsm, helperName, asm.MainModule.GetType(typeName));
        if (helper == null) return;
        m.Body.InitLocals = false;
        m.Body.Variables.Clear();
        ClearBody(m);
        ILProcessor il = m.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, helper);
        il.Emit(OpCodes.Ret);
        Console.WriteLine("Patched " + typeName + "::" + methodName + " -> Patches." + helperName);
    }

    static void FixPlayerTableDropInTrash(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition t = asm.MainModule.GetType("PlayerTable");
        MethodDefinition m = t != null ? t.Methods.FirstOrDefault(x => x.Name == "DropInTrash") : null;
        if (m == null || !m.HasBody) { Console.WriteLine("ERROR: PlayerTable.DropInTrash not found"); return; }
        MethodReference invokeHelper = HelperRef(asm, patchesAsm, "InvokeAction", asm.MainModule.TypeSystem.Object, asm.MainModule.TypeSystem.Object);
        if (invokeHelper == null) return;
        if (m.Body.Variables.Count <= 12) { Console.WriteLine("ERROR: DropInTrash locals unexpected count=" + m.Body.Variables.Count); return; }

        Instruction i00a2 = FindIns(m, 0x00a2);
        Instruction i00b7 = FindIns(m, 0x00b7);
        Instruction i00b8 = FindIns(m, 0x00b8);
        Instruction i013e = FindIns(m, 0x013e);
        Instruction i0146 = FindIns(m, 0x0146);
        Instruction target14b = FindIns(m, 0x014b);
        if (i00a2 == null || i00b7 == null || i00b8 == null || i013e == null || i0146 == null || target14b == null)
        {
            Console.WriteLine("ERROR: DropInTrash expected instruction offsets missing");
            return;
        }
        ILProcessor il = m.Body.GetILProcessor();
        VariableDefinition local8 = m.Body.Variables[8];

        // Retarget any branch that pointed at the nop IL_00b7 (removed below) to IL_00b8.
        foreach (Instruction ins in m.Body.Instructions)
        {
            if (ins.Operand == i00b7)
            {
                ins.Operand = i00b8;
            }
        }

        // Replace OnTableItemTrashed block (IL_00a2..IL_00b7, 22 bytes) with a typed-safe direct invoke.
        Instruction invLoad = Instruction.Create(OpCodes.Ldloc_S, local8);
        Instruction invLoad2 = Instruction.Create(OpCodes.Ldloc_S, local8);
        Instruction brTrue = Instruction.Create(OpCodes.Brtrue_S, invLoad2);
        Instruction brSkip = Instruction.Create(OpCodes.Br, target14b);
        Instruction arg1 = Instruction.Create(OpCodes.Ldarg_1);
        Instruction callInvoke = Instruction.Create(OpCodes.Call, invokeHelper);
        Instruction brDone = Instruction.Create(OpCodes.Br, target14b);
        il.InsertBefore(i00a2, invLoad);
        il.InsertBefore(i00a2, brTrue);
        il.InsertBefore(i00a2, brSkip);
        il.InsertBefore(i00a2, invLoad2);
        il.InsertBefore(i00a2, arg1);
        il.InsertBefore(i00a2, callInvoke);
        il.InsertBefore(i00a2, brDone);
        Instruction cur = i00a2;
        while (cur != null && cur.Offset <= 0x00b7)
        {
            Instruction next = cur.Next;
            il.Remove(cur);
            cur = next;
        }

        // Replace shared wrong-typed invoke sequence (IL_013e..IL_014a, 8 instructions / 13 bytes) with Action<Ticket> dynamic invoke.
        Instruction secondStart = i013e;
        il.InsertBefore(secondStart, Instruction.Create(OpCodes.Ldloc_S, m.Body.Variables[12]));
        il.InsertBefore(secondStart, Instruction.Create(OpCodes.Ldloc_3));
        il.InsertBefore(secondStart, Instruction.Create(OpCodes.Call, invokeHelper));
        cur = secondStart;
        while (cur != null && cur.Offset <= 0x014a)
        {
            Instruction next = cur.Next;
            il.Remove(cur);
            cur = next;
        }

        Console.WriteLine("Patched PlayerTable.DropInTrash event invokes");
    }

    static void FixNightMarketStart(AssemblyDefinition asm)
    {
        TypeDefinition t = asm.MainModule.GetType("NightMarket");
        if (t == null) { Console.WriteLine("ERROR: NightMarket type not found"); return; }
        MethodDefinition start = t.Methods.FirstOrDefault(m => m.Name == "Start");
        if (start == null || !start.HasBody) { Console.WriteLine("ERROR: NightMarket.Start not found"); return; }
        Instruction stfldIns = FindIns(start, 0x0045);
        FieldReference startPos = stfldIns != null ? stfldIns.Operand as FieldReference : null;
        if (startPos == null) { Console.WriteLine("ERROR: NightMarket.Start startPos stfld not found"); return; }
        NopRange(start, 0x0027, 0x002a);
        Instruction i37 = FindIns(start, 0x0037);
        Instruction i39 = FindIns(start, 0x0039);
        if (i37 == null || i39 == null) { Console.WriteLine("ERROR: NightMarket.Start instructions missing"); return; }
        i37.OpCode = OpCodes.Ldloc_3;
        i37.Operand = null;
        i39.OpCode = OpCodes.Stfld;
        i39.Operand = startPos;
        NopRange(start, 0x003b, 0x004a);
        Console.WriteLine("Patched NightMarket.Start startPos assignment");
    }

    static void NopRange(MethodDefinition m, int start, int end)
    {
        int count = 0;
        foreach (Instruction ins in m.Body.Instructions)
        {
            if (ins.Offset >= start && ins.Offset < end)
            {
                ins.OpCode = OpCodes.Nop;
                ins.Operand = null;
                count++;
            }
        }
        Console.WriteLine("  nop range 0x" + start.ToString("X4") + "-0x" + end.ToString("X4") + " in " + m.DeclaringType.FullName + "::" + m.Name + " (" + count + " instr)");
    }

    static Instruction FindIns(MethodDefinition m, int offset)
    {
        foreach (Instruction ins in m.Body.Instructions) if (ins.Offset == offset) return ins;
        return null;
    }

    static void FixTicketCombiner(AssemblyDefinition asm)
    {
        TypeDefinition t = asm.MainModule.GetType("TicketCombiner");
        if (t == null) { Console.WriteLine("ERROR: TicketCombiner type not found"); return; }

        MethodDefinition build = t.Methods.FirstOrDefault(x => x.Name == "BuildChain");
        if (build != null && build.HasBody)
        {
            NopRange(build, 0x008d, 0x0096);
        }
        else Console.WriteLine("ERROR: TicketCombiner::BuildChain not found");

        MethodDefinition find = t.Methods.FirstOrDefault(x => x.Name == "FindPairs");
        if (find != null && find.HasBody)
        {
            NopRange(find, 0x00ca, 0x00fa);
            NopRange(find, 0x0120, 0x0150);
        }
        else Console.WriteLine("ERROR: TicketCombiner::FindPairs not found");

        MethodDefinition pull = t.Methods.FirstOrDefault(x => x.Name == "PullTogether");
        if (pull != null && pull.HasBody)
        {
            Instruction item3Ins = FindIns(pull, 0x0050);
            FieldReference item3Field = item3Ins != null ? item3Ins.Operand as FieldReference : null;
            NopRange(pull, 0x0047, 0x0066);
            if (item3Field == null) { Console.WriteLine("ERROR: PullTogether Item3 field not found"); }
            else
            {
                pull.Body.Variables[14].VariableType = asm.MainModule.TypeSystem.Single;
                Instruction ld = FindIns(pull, 0x00a3);
                Instruction call = FindIns(pull, 0x00a5);
                Instruction ldfld = FindIns(pull, 0x00aa);
                if (ld != null && call != null && ldfld != null)
                {
                    ld.OpCode = OpCodes.Ldloca_S;
                    ld.Operand = pull.Body.Variables[39];
                    call.OpCode = OpCodes.Ldfld;
                    call.Operand = item3Field;
                    ldfld.OpCode = OpCodes.Nop;
                    ldfld.Operand = null;
                    NopRange(pull, 0x00b5, 0x00bb);
                    Console.WriteLine("  rewired PullTogether distance cap; local 14 -> Single");
                }
                else Console.WriteLine("ERROR: PullTogether expected instructions not found");
            }
        }
        else Console.WriteLine("ERROR: TicketCombiner::PullTogether not found");
    }

    static void PatchReturnFloat(AssemblyDefinition asm, string typeName, string methodName, float value)
    {
        TypeDefinition t = asm.MainModule.GetType(typeName);
        if (t == null) { Console.WriteLine("ERROR: type " + typeName + " not found"); return; }
        foreach (MethodDefinition m in t.Methods)
        {
            if (m.Name != methodName) continue;
            ClearBody(m);
            ILProcessor il = m.Body.GetILProcessor();
            il.Emit(OpCodes.Ldc_R4, value);
            il.Emit(OpCodes.Ret);
            Console.WriteLine("Patched return-float " + typeName + "::" + methodName);
        }
    }

    static void PatchReplaceStorageNewObj(AssemblyDefinition asm, string typeFullName, string methodName, string fromType, string toType)
    {
        TypeDefinition t = asm.MainModule.GetType(typeFullName);
        if (t == null) { Console.WriteLine("ERROR: type " + typeFullName + " not found"); return; }
        TypeDefinition toT = asm.MainModule.GetType(toType);
        if (toT == null) { Console.WriteLine("ERROR: replacement type " + toType + " not found"); return; }
        MethodDefinition toCtor = toT.Methods.FirstOrDefault(x => x.IsConstructor && !x.IsStatic && x.Parameters.Count == 0);
        if (toCtor == null) { Console.WriteLine("ERROR: replacement ctor missing"); return; }
        int total = 0;
        foreach (MethodDefinition m in t.Methods)
        {
            if (methodName != null && m.Name != methodName) continue;
            if (!m.HasBody) continue;
            int count = 0;
            var insList = m.Body.Instructions;
            for (int idx = 0; idx < insList.Count; idx++)
            {
                Instruction ins = insList[idx];
                if (ins.OpCode != OpCodes.Newobj) continue;
                MethodReference mr = ins.Operand as MethodReference;
                if (mr == null || mr.DeclaringType.FullName != fromType) continue;
                ins.Operand = asm.MainModule.ImportReference(toCtor);
                count++;
                for (int j = idx + 1; j < insList.Count && j <= idx + 8; j++)
                {
                    Instruction ni = insList[j];
                    VariableDefinition vd = null;
                    if (ni.OpCode == OpCodes.Stloc || ni.OpCode == OpCodes.Stloc_S) vd = ni.Operand as VariableDefinition;
                    else if (ni.OpCode == OpCodes.Stloc_0) vd = m.Body.Variables.Count > 0 ? m.Body.Variables[0] : null;
                    else if (ni.OpCode == OpCodes.Stloc_1) vd = m.Body.Variables.Count > 1 ? m.Body.Variables[1] : null;
                    else if (ni.OpCode == OpCodes.Stloc_2) vd = m.Body.Variables.Count > 2 ? m.Body.Variables[2] : null;
                    else if (ni.OpCode == OpCodes.Stloc_3) vd = m.Body.Variables.Count > 3 ? m.Body.Variables[3] : null;
                    if (vd != null)
                    {
                        if (vd.VariableType.FullName == fromType)
                        {
                            vd.VariableType = asm.MainModule.ImportReference(toT);
                            Console.WriteLine("  retyped local V_" + vd.Index + " in " + typeFullName + "::" + m.Name);
                        }
                        break;
                    }
                    if (ni.OpCode != OpCodes.Nop && ni.OpCode != OpCodes.Dup) break;
                }
            }
            if (count > 0) Console.WriteLine("Replaced " + count + " newobj " + fromType + " -> " + toType + " in " + typeFullName + "::" + m.Name);
            total += count;
        }
        if (total == 0) Console.WriteLine("WARN: no newobj " + fromType + " found in " + typeFullName + "::" + methodName);
        else Console.WriteLine("Storage replacement total in " + typeFullName + ": " + total);
    }

    static TypeReference ParamAt(int argIndex)
    {
        int idx = argIndex - (curMethod.HasThis ? 1 : 0);
        if (idx >= 0 && idx < curMethod.Parameters.Count) return curMethod.Parameters[idx].ParameterType;
        return null;
    }

    static TypeReference VarAt(int idx)
    {
        if (idx >= 0 && idx < curMethod.Body.Variables.Count) return curMethod.Body.Variables[idx].VariableType;
        return null;
    }

    static TypeReference TypeOfValueProducer(Instruction ins)
    {
        if (ins == null) return null;
        object op = ins.Operand;
        if (ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt)
        {
            MethodReference mr = op as MethodReference;
            if (mr != null) return mr.ReturnType;
        }
        if (ins.OpCode == OpCodes.Newobj)
        {
            MethodReference mr = op as MethodReference;
            if (mr != null) return mr.DeclaringType;
        }
        if (ins.OpCode == OpCodes.Ldfld || ins.OpCode == OpCodes.Ldsfld)
        {
            FieldReference fr = op as FieldReference;
            if (fr != null) return fr.FieldType;
        }
        if (ins.OpCode == OpCodes.Ldarg || ins.OpCode == OpCodes.Ldarg_S)
        {
            ParameterDefinition pd = op as ParameterDefinition;
            if (pd != null) return pd.ParameterType;
        }
        if (ins.OpCode == OpCodes.Ldarg_0) return curMethod.Body.ThisParameter != null ? curMethod.Body.ThisParameter.ParameterType : (curMethod.Parameters.Count > 0 ? curMethod.Parameters[0].ParameterType : null);
        if (ins.OpCode == OpCodes.Ldarg_1) return ParamAt(1);
        if (ins.OpCode == OpCodes.Ldarg_2) return ParamAt(2);
        if (ins.OpCode == OpCodes.Ldarg_3) return ParamAt(3);
        if (ins.OpCode == OpCodes.Ldloc || ins.OpCode == OpCodes.Ldloc_S)
        {
            VariableDefinition vd = op as VariableDefinition;
            if (vd != null) return vd.VariableType;
        }
        if (ins.OpCode == OpCodes.Ldloc_0) return VarAt(0);
        if (ins.OpCode == OpCodes.Ldloc_1) return VarAt(1);
        if (ins.OpCode == OpCodes.Ldloc_2) return VarAt(2);
        if (ins.OpCode == OpCodes.Ldloc_3) return VarAt(3);
        return null;
    }

    static void CollectTypes(TypeDefinition t, List<TypeDefinition> list)
    {
        list.Add(t);
        foreach (TypeDefinition nt in t.NestedTypes) CollectTypes(nt, list);
    }

    static void FixAllVector2Bits(AssemblyDefinition asm)
    {
        TypeReference vec2 = asm.MainModule.GetTypeReferences().FirstOrDefault(x => x.FullName == "UnityEngine.Vector2");
        if (vec2 == null) { Console.WriteLine("ERROR: UnityEngine.Vector2 typeref missing"); return; }
        int fixedMethods = 0, fixedPairs = 0, warnings = 0;
        List<TypeDefinition> allTypes = new List<TypeDefinition>();
        foreach (TypeDefinition t in asm.MainModule.Types) CollectTypes(t, allTypes);
        foreach (TypeDefinition t in allTypes)
        {
            foreach (MethodDefinition m in t.Methods)
            {
                if (!m.HasBody) continue;
                curMethod = m;
                var ins = m.Body.Instructions;
                var lowConvs = new List<Instruction>();
                var lowCalls = new List<Instruction>();
                var highLdcs = new List<Instruction>();
                var highShrs = new List<Instruction>();
                var highConvs = new List<Instruction>();
                var highCalls = new List<Instruction>();
                for (int i = 0; i < ins.Count; i++)
                {
                    Instruction call = ins[i];
                    MethodReference callMr = call.Operand as MethodReference;
                    if ((call.OpCode == OpCodes.Call) && callMr != null && callMr.Name == "Int32BitsToSingle" && callMr.DeclaringType.FullName == "System.BitConverter")
                    {
                        if (i >= 2 && ins[i - 1].OpCode == OpCodes.Conv_I4)
                        {
                            TypeReference src = TypeOfValueProducer(ins[i - 2]);
                            if (src != null && src.FullName == "UnityEngine.Vector2")
                            {
                                lowConvs.Add(ins[i - 1]);
                                lowCalls.Add(call);
                            }
                        }
                    }
                    if (call.OpCode == OpCodes.Shr_Un)
                    {
                        if (i >= 1 && i + 2 < ins.Count && ins[i - 1].OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(ins[i - 1].Operand) == 32 &&
                            ins[i + 1].OpCode == OpCodes.Conv_I4 && ins[i + 2].OpCode == OpCodes.Call)
                        {
                            MethodReference lastMr = ins[i + 2].Operand as MethodReference;
                            TypeReference src = i >= 2 ? TypeOfValueProducer(ins[i - 2]) : null;
                            if (src != null && src.FullName == "UnityEngine.Vector2" && lastMr != null && lastMr.Name == "Int32BitsToSingle" && lastMr.DeclaringType.FullName == "System.BitConverter")
                            {
                                highLdcs.Add(ins[i - 1]);
                                highShrs.Add(ins[i]);
                                highConvs.Add(ins[i + 1]);
                                highCalls.Add(ins[i + 2]);
                            }
                        }
                    }
                }
                if (lowConvs.Count == 0 && highLdcs.Count == 0) continue;
                VariableDefinition tmp = new VariableDefinition(asm.MainModule.ImportReference(vec2));
                m.Body.Variables.Add(tmp);
                FieldReference fx = new FieldReference("x", asm.MainModule.TypeSystem.Single, asm.MainModule.ImportReference(vec2));
                FieldReference fy = new FieldReference("y", asm.MainModule.TypeSystem.Single, asm.MainModule.ImportReference(vec2));
                ILProcessor il = m.Body.GetILProcessor();
                for (int k = 0; k < lowConvs.Count; k++)
                {
                    lowConvs[k].OpCode = OpCodes.Stloc; lowConvs[k].Operand = tmp;
                    lowCalls[k].OpCode = OpCodes.Ldloca; lowCalls[k].Operand = tmp;
                    il.InsertAfter(lowCalls[k], il.Create(OpCodes.Ldfld, fx));
                    fixedPairs++;
                }
                for (int k = 0; k < highLdcs.Count; k++)
                {
                    highLdcs[k].OpCode = OpCodes.Stloc; highLdcs[k].Operand = tmp;
                    highShrs[k].OpCode = OpCodes.Ldloca; highShrs[k].Operand = tmp;
                    highConvs[k].OpCode = OpCodes.Ldfld; highConvs[k].Operand = fy;
                    highCalls[k].OpCode = OpCodes.Nop; highCalls[k].Operand = null;
                    fixedPairs++;
                }
                fixedMethods++;
                Console.WriteLine("Fixed Vector2 bits in " + t.FullName + "::" + m.Name + " (low=" + lowConvs.Count + ", high=" + highLdcs.Count + ")");
            }
        }
        Console.WriteLine("Vector2 fix total: methods=" + fixedMethods + " pairs=" + fixedPairs + " warnings=" + warnings);
    }

    static void FixChallengeUnlockTryParse(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition t = asm.MainModule.GetType("ChallengeUnlockCondition");
        MethodDefinition m = t != null ? t.Methods.FirstOrDefault(x => x.Name == "TryParse") : null;
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition def = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "ChallengeUnlockTryParse") : null;
        if (m == null || !m.HasBody || def == null) { Console.WriteLine("ERROR: ChallengeUnlockCondition.TryParse patch target missing"); return; }
        ClearBody(m);
        m.Body.InitLocals = false;
        ILProcessor il = m.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Call, ImportHelper(asm, def));
        il.Emit(OpCodes.Ret);
        Console.WriteLine("Patched ChallengeUnlockCondition.TryParse -> Patches.ChallengeUnlockTryParse");
    }

    // The recovered TryParseValuedEntry<T> calls __Rewind.Reference<string>(text.Length).Equals(null),
    // which always calls Equals on null and throws NullReferenceException for every challenge rule/reward.
    // Replace that check with String.IsNullOrEmpty(text).
    static void FixChallengeTryParseValuedEntry(AssemblyDefinition asm)
    {
        TypeDefinition t = asm.MainModule.GetType("ChallengeData");
        MethodDefinition m = t != null ? t.Methods.FirstOrDefault(x => x.Name == "TryParseValuedEntry") : null;
        if (m == null || !m.HasBody) { Console.WriteLine("ERROR: ChallengeData.TryParseValuedEntry not found"); return; }
        Instruction i37 = FindIns(m, 0x0037);
        Instruction i38 = FindIns(m, 0x0038);
        Instruction i3d = FindIns(m, 0x003d);
        Instruction i3e = FindIns(m, 0x003e);
        Instruction i43 = FindIns(m, 0x0043);
        Instruction i44 = FindIns(m, 0x0044);
        if (i37 == null || i38 == null || i3d == null || i3e == null || i43 == null || i44 == null
            || i38.OpCode != OpCodes.Callvirt || i3e.OpCode != OpCodes.Call || i44.OpCode != OpCodes.Callvirt)
        {
            Console.WriteLine("ERROR: ChallengeData.TryParseValuedEntry unexpected IL layout");
            return;
        }
        MethodReference isNullOrEmpty = new MethodReference("IsNullOrEmpty", asm.MainModule.TypeSystem.Boolean, asm.MainModule.TypeSystem.String);
        isNullOrEmpty.HasThis = false;
        isNullOrEmpty.Parameters.Add(new ParameterDefinition(asm.MainModule.TypeSystem.String));
        i38.OpCode = OpCodes.Call;
        i38.Operand = isNullOrEmpty;
        i3d.OpCode = OpCodes.Nop; i3d.Operand = null;
        i3e.OpCode = OpCodes.Nop; i3e.Operand = null;
        i43.OpCode = OpCodes.Nop; i43.Operand = null;
        i44.OpCode = OpCodes.Nop; i44.Operand = null;
        Console.WriteLine("Patched ChallengeData.TryParseValuedEntry null/empty check");
    }

    static void FixCursorManagerStart(AssemblyDefinition asm)
    {
        TypeDefinition t = asm.MainModule.GetType("CursorManager");
        MethodDefinition m = t != null ? t.Methods.FirstOrDefault(x => x.Name == "Start") : null;
        if (m == null || !m.HasBody) { Console.WriteLine("ERROR: CursorManager.Start not found"); return; }
        int fixedCalls = 0;
        foreach (Instruction ins in m.Body.Instructions)
        {
            MethodReference mr = ins.Operand as MethodReference;
            if ((ins.OpCode == OpCodes.Callvirt || ins.OpCode == OpCodes.Call) && mr != null && mr.Name == "Add" && mr.DeclaringType.FullName.StartsWith("System.Collections.Generic.Dictionary`2") && mr.Parameters.Count == 2)
            {
                MethodReference setItem = new MethodReference("set_Item", asm.MainModule.TypeSystem.Void, mr.DeclaringType);
                setItem.HasThis = true;
                setItem.Parameters.Add(new ParameterDefinition(mr.Parameters[0].ParameterType));
                setItem.Parameters.Add(new ParameterDefinition(mr.Parameters[1].ParameterType));
                ins.Operand = setItem;
                fixedCalls++;
            }
        }
        Console.WriteLine("Patched CursorManager.Start dictionary Add -> set_Item calls=" + fixedCalls);
    }

    static void FixShopPanelLevelLabel(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition t = asm.MainModule.GetType("ShopPanelLevelLabel");
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        if (t == null || pt == null) { Console.WriteLine("ERROR: ShopPanelLevelLabel patch target missing"); return; }
        MethodDefinition initDef = pt.Methods.FirstOrDefault(x => x.Name == "InitShopPanelLevelLabel");
        MethodDefinition updDef = pt.Methods.FirstOrDefault(x => x.Name == "UpdateShopPanelLevelLabel");
        MethodDefinition init = t.Methods.FirstOrDefault(x => x.Name == "Init");
        MethodDefinition upd = t.Methods.FirstOrDefault(x => x.Name == "UpdateLabel");
        if (init == null || upd == null || initDef == null || updDef == null) { Console.WriteLine("ERROR: ShopPanelLevelLabel methods missing"); return; }
        ClearBody(init);
        init.Body.InitLocals = false;
        ILProcessor il = init.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Call, ImportHelper(asm, initDef));
        il.Emit(OpCodes.Ret);
        ClearBody(upd);
        upd.Body.InitLocals = false;
        il = upd.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, ImportHelper(asm, updDef));
        il.Emit(OpCodes.Ret);
        Console.WriteLine("Patched ShopPanelLevelLabel.Init/UpdateLabel -> Patches helpers");
    }

    static void FixPrestigeWarningActive(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition t = asm.MainModule.GetType("PrestigeManager");
        PropertyDefinition prop = t != null ? t.Properties.FirstOrDefault(x => x.Name == "WarningActive") : null;
        MethodDefinition getter = prop != null ? prop.GetMethod : null;
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition def = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "PrestigeWarningActive") : null;
        if (getter == null || !getter.HasBody || def == null) { Console.WriteLine("ERROR: PrestigeManager.WarningActive patch target missing"); return; }
        ClearBody(getter);
        getter.Body.InitLocals = false;
        ILProcessor il = getter.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, ImportHelper(asm, def));
        il.Emit(OpCodes.Ret);
        Console.WriteLine("Patched PrestigeManager.WarningActive -> Patches.PrestigeWarningActive");
    }

    static void FixBadgeCollectionIsActive(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition t = asm.MainModule.GetType("BadgeCollection");
        PropertyDefinition prop = t != null ? t.Properties.FirstOrDefault(x => x.Name == "IsActive") : null;
        MethodDefinition getter = prop != null ? prop.GetMethod : null;
        FieldDefinition panel = t != null ? t.Fields.FirstOrDefault(x => x.Name == "panel") : null;
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition def = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "IsRectTransformActive") : null;
        if (getter == null || !getter.HasBody || panel == null || def == null) { Console.WriteLine("ERROR: BadgeCollection.IsActive patch target missing"); return; }
        ClearBody(getter);
        getter.Body.InitLocals = false;
        ILProcessor il = getter.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, panel);
        il.Emit(OpCodes.Call, ImportHelper(asm, def));
        il.Emit(OpCodes.Ret);
        Console.WriteLine("Patched BadgeCollection.IsActive -> Patches.IsRectTransformActive");
    }

    static void FixTicketRefs(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        TypeDefinition ticketT = asm.MainModule.GetType("Ticket");
        MethodDefinition awake = ticketT != null ? ticketT.Methods.FirstOrDefault(x => x.Name == "Awake") : null;
        MethodDefinition restoreTicket = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "RestoreTicketRefs") : null;
        if (awake == null || !awake.HasBody || restoreTicket == null) { Console.WriteLine("ERROR: Ticket.Awake patch target missing"); return; }
        ILProcessor il = awake.Body.GetILProcessor();
        Instruction first = awake.Body.Instructions[0];
        il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(first, il.Create(OpCodes.Call, ImportHelper(asm, restoreTicket)));
        Console.WriteLine("Patched Ticket.Awake -> Patches.RestoreTicketRefs");

        TypeDefinition infoT = asm.MainModule.GetType("TicketInfoPanel");
        MethodDefinition upd = infoT != null ? infoT.Methods.FirstOrDefault(x => x.Name == "UpdateData") : null;
        MethodDefinition restoreInfo = pt.Methods.FirstOrDefault(x => x.Name == "RestoreTicketInfoPanelRefs");
        MethodDefinition finalizeInfo = pt.Methods.FirstOrDefault(x => x.Name == "FinalizeTicketInfoPanel");
        if (upd == null || !upd.HasBody || restoreInfo == null || finalizeInfo == null) { Console.WriteLine("ERROR: TicketInfoPanel.UpdateData patch target missing"); return; }
        ILProcessor il2 = upd.Body.GetILProcessor();
        Instruction first2 = upd.Body.Instructions[0];
        il2.InsertBefore(first2, il2.Create(OpCodes.Ldarg_0));
        il2.InsertBefore(first2, il2.Create(OpCodes.Call, ImportHelper(asm, restoreInfo)));
        MethodReference finRef = ImportHelper(asm, finalizeInfo);
        foreach (Instruction ret in upd.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList())
        {
            il2.InsertBefore(ret, il2.Create(OpCodes.Ldarg_0));
            il2.InsertBefore(ret, il2.Create(OpCodes.Ldarg_1));
            il2.InsertBefore(ret, il2.Create(OpCodes.Call, finRef));
        }
        Console.WriteLine("Patched TicketInfoPanel.UpdateData -> restore refs + finalize labels");
    }

    static void FixSlotReveal(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition prep = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "PrepareSlotReveal") : null;
        TypeDefinition t = asm.MainModule.GetType("SymbolSlot");
        MethodDefinition reveal = t != null ? t.Methods.FirstOrDefault(x => x.Name == "Reveal") : null;
        if (reveal == null || !reveal.HasBody || prep == null) { Console.WriteLine("ERROR: SymbolSlot.Reveal patch target missing"); return; }
        ILProcessor il = reveal.Body.GetILProcessor();
        Instruction first = reveal.Body.Instructions[0];
        il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(first, il.Create(OpCodes.Call, ImportHelper(asm, prep)));
        Console.WriteLine("Patched SymbolSlot.Reveal -> Patches.PrepareSlotReveal");
    }

    // Only let a SymbolSlot be scratched when it is the active target: a ticket's own slots while
    // that ticket is open, or room/table/ending slots when no ticket is open. Stops ticket strokes
    // from cutting holes in the desk and room coating masks.
    static void FixScratchTargetGate(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition can = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "CanScratchSlot") : null;
        TypeDefinition slotT = asm.MainModule.GetType("SymbolSlot");
        MethodDefinition handle = slotT != null ? slotT.Methods.FirstOrDefault(x => x.Name == "HandleScratching") : null;
        if (can == null || handle == null || !handle.HasBody) { Console.WriteLine("ERROR: SymbolSlot.HandleScratching patch target missing"); return; }
        ILProcessor il = handle.Body.GetILProcessor();
        Instruction first = handle.Body.Instructions[0];
        il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(first, il.Create(OpCodes.Call, ImportHelper(asm, can)));
        il.InsertBefore(first, il.Create(OpCodes.Brtrue, first));
        il.InsertBefore(first, il.Create(OpCodes.Ret));
        Console.WriteLine("Patched SymbolSlot.HandleScratching -> Patches.CanScratchSlot gate");
    }

    static void FixScratchMask(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        TypeDefinition slotT = asm.MainModule.GetType("SymbolSlot");
        if (pt == null || slotT == null) { Console.WriteLine("ERROR: SymbolSlot scratch mask patch target missing"); return; }

        // Replace the per-stamp immediate-mode draw with a no-op (the CPU mask texture replaces it).
        MethodDefinition draw = pt.Methods.FirstOrDefault(x => x.Name == "SkipDrawTexture");
        MethodDefinition scratchAt = slotT.Methods.FirstOrDefault(x => x.Name == "ScratchAtUV");
        if (draw == null || scratchAt == null || !scratchAt.HasBody) { Console.WriteLine("ERROR: SymbolSlot.ScratchAtUV patch target missing"); return; }
        int draws = 0;
        foreach (Instruction ins in scratchAt.Body.Instructions)
        {
            if (ins.OpCode != OpCodes.Call) continue;
            MethodReference mr = ins.Operand as MethodReference;
            if (mr == null || mr.DeclaringType == null || mr.DeclaringType.FullName != "UnityEngine.Graphics" || mr.Name != "DrawTexture") continue;
            ins.Operand = ImportHelper(asm, draw);
            draws++;
        }
        Console.WriteLine("Patched SymbolSlot.ScratchAtUV Graphics.DrawTexture -> no-op (" + draws + ")");

        // Replace the per-pixel stamp logic (virtual Texture.width/height calls inside the loops) with a cached helper.
        MethodDefinition compute = slotT.Methods.FirstOrDefault(x => x.Name == "ComputeNewlyScratchedPixels");
        MethodDefinition fast = pt.Methods.FirstOrDefault(x => x.Name == "ComputeNewlyScratchedPixelsFast");
        if (compute != null && compute.HasBody && fast != null)
        {
            ClearBody(compute);
            compute.Body.InitLocals = false;
            ILProcessor ilc = compute.Body.GetILProcessor();
            ilc.Emit(OpCodes.Ldarg_0);
            ilc.Emit(OpCodes.Ldarg_1);
            ilc.Emit(OpCodes.Call, ImportHelper(asm, fast));
            ilc.Emit(OpCodes.Ret);
            Console.WriteLine("Patched SymbolSlot.ComputeNewlyScratchedPixels -> Patches helper");
        }
        else { Console.WriteLine("ERROR: SymbolSlot.ComputeNewlyScratchedPixels patch target missing"); }

        // Create the CPU mask texture at the end of Start.
        MethodDefinition setup = pt.Methods.FirstOrDefault(x => x.Name == "SetupScratchMask");
        MethodDefinition start = slotT.Methods.FirstOrDefault(x => x.Name == "Start");
        if (setup != null && start != null && start.HasBody)
        {
            ILProcessor il = start.Body.GetILProcessor();
            MethodReference setupRef = ImportHelper(asm, setup);
            foreach (Instruction ret in start.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList())
            {
                il.InsertBefore(ret, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(ret, il.Create(OpCodes.Call, setupRef));
            }
            Console.WriteLine("Patched SymbolSlot.Start -> Patches.SetupScratchMask");
        }
        else { Console.WriteLine("ERROR: SymbolSlot.Start patch target missing"); }

        // Sync the CPU mask texture from maskPixels at the start of every Update.
        MethodDefinition tick = pt.Methods.FirstOrDefault(x => x.Name == "TickScratchMask");
        MethodDefinition update = slotT.Methods.FirstOrDefault(x => x.Name == "Update");
        if (tick != null && update != null && update.HasBody)
        {
            ILProcessor il = update.Body.GetILProcessor();
            Instruction first = update.Body.Instructions[0];
            il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(first, il.Create(OpCodes.Call, ImportHelper(asm, tick)));
            Console.WriteLine("Patched SymbolSlot.Update -> Patches.TickScratchMask");
        }
        else { Console.WriteLine("ERROR: SymbolSlot.Update patch target missing"); }

        // Release the CPU mask texture and state when the slot is destroyed.
        MethodDefinition cleanup = pt.Methods.FirstOrDefault(x => x.Name == "CleanupScratchMask");
        MethodDefinition onDestroy = slotT.Methods.FirstOrDefault(x => x.Name == "OnDestroy");
        if (cleanup != null && onDestroy != null && onDestroy.HasBody)
        {
            ILProcessor il = onDestroy.Body.GetILProcessor();
            MethodReference cleanupRef = ImportHelper(asm, cleanup);
            foreach (Instruction ret in onDestroy.Body.Instructions.Where(x => x.OpCode == OpCodes.Ret).ToList())
            {
                il.InsertBefore(ret, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(ret, il.Create(OpCodes.Call, cleanupRef));
            }
            Console.WriteLine("Patched SymbolSlot.OnDestroy -> Patches.CleanupScratchMask");
        }
        else { Console.WriteLine("ERROR: SymbolSlot.OnDestroy patch target missing"); }
    }

    static void FixCheckGenerateCustomTicket(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition helper = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "CheckGenerateCustomTicket") : null;
        TypeDefinition t = asm.MainModule.GetType("ProgressionManager");
        MethodDefinition m = t != null ? t.Methods.FirstOrDefault(x => x.Name == "CheckGenerateCustomTicket") : null;
        if (m == null || !m.HasBody || helper == null) { Console.WriteLine("ERROR: CheckGenerateCustomTicket patch target missing"); return; }
        ClearBody(m);
        ILProcessor il = m.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Call, ImportHelper(asm, helper));
        il.Emit(OpCodes.Ret);
        Console.WriteLine("Patched ProgressionManager.CheckGenerateCustomTicket -> Patches helper");
    }

    static void FixItemSpawnerCreate(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition t = asm.MainModule.GetType("ItemSpawner");
        MethodDefinition m = t != null ? t.Methods.FirstOrDefault(x => x.Name == "Create") : null;
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition cosDef = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "CosRad") : null;
        if (m == null || !m.HasBody || cosDef == null) { Console.WriteLine("ERROR: ItemSpawner.Create patch target missing"); return; }
        Instruction iLdstrEff = FindIns(m, 0x026f);
        Instruction iCallEff = FindIns(m, 0x0274);
        Instruction iLdstrUndef = FindIns(m, 0x027e);
        Instruction iCallOpaque = FindIns(m, 0x0283);
        Instruction iCallBits = FindIns(m, 0x0288);
        Instruction iDirLdloc = FindIns(m, 0x02a1);
        if (iLdstrEff == null || iCallEff == null || iLdstrUndef == null || iCallOpaque == null || iCallBits == null || iDirLdloc == null
            || iDirLdloc.OpCode != OpCodes.Ldloc_S)
        {
            Console.WriteLine("ERROR: ItemSpawner.Create unexpected IL layout");
            return;
        }
        iLdstrEff.OpCode = OpCodes.Nop; iLdstrEff.Operand = null;
        iCallEff.OpCode = OpCodes.Nop; iCallEff.Operand = null;
        iLdstrUndef.OpCode = OpCodes.Ldloc_S; iLdstrUndef.Operand = iDirLdloc.Operand;
        ILProcessor il = m.Body.GetILProcessor();
        il.InsertBefore(iCallOpaque, il.Create(OpCodes.Ldc_R4, 0.017453292f));
        il.InsertBefore(iCallOpaque, il.Create(OpCodes.Mul));
        iCallOpaque.OpCode = OpCodes.Call; iCallOpaque.Operand = ImportHelper(asm, cosDef);
        iCallBits.OpCode = OpCodes.Nop; iCallBits.Operand = null;
        Console.WriteLine("Patched ItemSpawner.Create launch speed -> cos(angle)");
    }

    // WebGL: PlayScheduled starts music loops far too early, so intro and loop tracks overlap.
    // MusicManager.StartMusic is replaced with a helper (challenge music override, "Started music"
    // log, then the fixed start). MusicManager also has two inline copies of the music start
    // (OnTicketUnlocked and the OnGameSceneLoaded handler) that call MusicPlayer.DoStartMusic
    // directly, so that factory is replaced too; all paths then use Patches.DoStartMusicFixed.
    static void FixMusicPlayer(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        TypeDefinition mm = asm.MainModule.GetType("MusicManager");
        MethodDefinition mgrStart = mm != null ? mm.Methods.FirstOrDefault(x => x.Name == "StartMusic" && x.Parameters.Count == 2) : null;
        MethodDefinition mgrDef = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "StartMusicManager") : null;
        if (mgrStart == null || !mgrStart.HasBody || mgrDef == null) { Console.WriteLine("ERROR: MusicManager.StartMusic patch target missing"); return; }
        ClearBody(mgrStart);
        mgrStart.Body.InitLocals = false;
        ILProcessor il2 = mgrStart.Body.GetILProcessor();
        il2.Emit(OpCodes.Ldarg_0);
        il2.Emit(OpCodes.Ldarg_1);
        il2.Emit(OpCodes.Ldarg_2);
        il2.Emit(OpCodes.Call, ImportHelper(asm, mgrDef));
        il2.Emit(OpCodes.Ret);
        Console.WriteLine("Patched MusicManager.StartMusic -> Patches.StartMusicManager");
        TypeDefinition mp = asm.MainModule.GetType("MusicPlayer");
        MethodDefinition doStart = mp != null ? mp.Methods.FirstOrDefault(x => x.Name == "DoStartMusic" && x.Parameters.Count == 1) : null;
        MethodDefinition trackDef = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "StartTrackFixed") : null;
        if (doStart == null || !doStart.HasBody || trackDef == null) { Console.WriteLine("ERROR: MusicPlayer.DoStartMusic patch target missing"); return; }
        ClearBody(doStart);
        doStart.Body.InitLocals = false;
        ILProcessor il3 = doStart.Body.GetILProcessor();
        il3.Emit(OpCodes.Ldarg_0);
        il3.Emit(OpCodes.Ldarg_1);
        il3.Emit(OpCodes.Call, ImportHelper(asm, trackDef));
        il3.Emit(OpCodes.Ret);
        Console.WriteLine("Patched MusicPlayer.DoStartMusic -> Patches.StartTrackFixed");
    }

    // Tell the web page when a scene transition starts and when the new scene has loaded, so the
    // page can show an animated loading cover while the synchronous WebGL scene load blocks.
    static void FixSceneTransition(AssemblyDefinition asm, AssemblyDefinition patchesAsm)
    {
        TypeDefinition pt = patchesAsm.MainModule.GetType("Patches");
        TypeDefinition t = asm.MainModule.GetType("SceneTransitionManager");
        MethodDefinition load = t != null ? t.Methods.FirstOrDefault(x => x.Name == "LoadScene") : null;
        MethodDefinition prep = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "PrepareSceneLoader") : null;
        if (load == null || !load.HasBody || prep == null) { Console.WriteLine("ERROR: SceneTransitionManager.LoadScene patch target missing"); }
        else
        {
            ILProcessor il = load.Body.GetILProcessor();
            Instruction first = load.Body.Instructions[0];
            il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(first, il.Create(OpCodes.Call, ImportHelper(asm, prep)));
            Console.WriteLine("Patched SceneTransitionManager.LoadScene -> Patches.PrepareSceneLoader");
        }
        MethodDefinition end = pt != null ? pt.Methods.FirstOrDefault(x => x.Name == "EndSceneLoader") : null;
        MethodDefinition loaded = t != null ? t.Methods.FirstOrDefault(x => x.Name == "OnSceneLoaded") : null;
        if (loaded == null || !loaded.HasBody || end == null) { Console.WriteLine("ERROR: SceneTransitionManager.OnSceneLoaded patch target missing"); }
        else
        {
            ILProcessor il = loaded.Body.GetILProcessor();
            Instruction first = loaded.Body.Instructions[0];
            il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(first, il.Create(OpCodes.Call, ImportHelper(asm, end)));
            Console.WriteLine("Patched SceneTransitionManager.OnSceneLoaded -> Patches.EndSceneLoader");
        }
    }

    static void PatchCompletedTask(AssemblyDefinition asm, MethodReference completedTaskRef)
    {
        TypeDefinition t = asm.MainModule.GetType("UnityServicesBootstrapper");
        if (t == null) { Console.WriteLine("ERROR: UnityServicesBootstrapper not found"); return; }
        MethodDefinition m = t.Methods.FirstOrDefault(x => x.Name == "EnsureInitializedAsync");
        if (m == null) { Console.WriteLine("ERROR: EnsureInitializedAsync not found"); return; }
        ClearBody(m);
        ILProcessor il = m.Body.GetILProcessor();
        il.Emit(OpCodes.Call, completedTaskRef);
        il.Emit(OpCodes.Ret);
        Console.WriteLine("Patched UnityServicesBootstrapper.EnsureInitializedAsync -> CompletedTask");
    }

    static int Main(string[] args)
    {
        string gameDll = args[0];
        string patchesDll = args[1];
        DefaultAssemblyResolver res = new DefaultAssemblyResolver();
        res.AddSearchDirectory(Path.GetDirectoryName(gameDll));
        res.AddSearchDirectory(Path.GetDirectoryName(patchesDll));
        res.AddSearchDirectory("C:/Users/JWT05/AppData/Local/Temp/ssbuild/Library/ScriptAssemblies");
        res.AddSearchDirectory("C:/Users/JWT05/UnityEditors/6000.0.83f1/Editor/Data/Managed/UnityEngine");
        res.AddSearchDirectory("C:/Users/JWT05/UnityEditors/6000.0.83f1/Editor/Data/Managed");
        res.AddSearchDirectory("C:/Users/JWT05/AppData/Local/Temp/rewind_out/assemblies");
        ReaderParameters rp = new ReaderParameters();
        rp.AssemblyResolver = res;

        AssemblyDefinition patchesAsm = AssemblyDefinition.ReadAssembly(patchesDll, rp);
        TypeDefinition patchesType = patchesAsm.MainModule.GetType("Patches");
        MethodDefinition newLocDef = patchesType.Methods.First(x => x.Name == "NewLocalizedString");
        MethodDefinition completedDef = patchesType.Methods.First(x => x.Name == "CompletedTask");

        string tempOut = gameDll + ".patched";
        using (AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(gameDll, rp))
        {
            module = asm.MainModule;
            MethodReference newLocRef = module.ImportReference(newLocDef);
            MethodReference completedRef = module.ImportReference(completedDef);
            PatchMainMenuCctor(asm, newLocRef);
            PatchAssignSymbols(asm);
            PatchNoOp(asm, "AnalyticsManager", "Start", "SetAnalyticsEnabled", "TrackPlayPassStatus");
            PatchNoOp(asm, "SteamdeckInputField", "OnCodeFieldSelected");
            PatchNoOp(asm, "GraphicsSettings", "UpdateUI");
            PatchNoOp(asm, "UITabsGamepad", "Awake", "OnDestroy", "Update");
            PatchNoOp(asm, "TicketShopGamepadInput", "Start", "ListenForGamepadInput", "StopListenForGamepadInput", "OnLeftTrigger", "OnRightTrigger", "UpdateCurrentShop", "UpdateEdgeScroll");
            PatchNoOp(asm, "AutoSaver", "CleanupOldSaves");
            PatchNoOp(asm, "FileSystemSaveStorage", "WriteSave");
            PatchReturnNull(asm, "FileSystemSaveStorage", "ReadProgress");
            PatchNoOp(asm, "SaveConflictInfo", "Resolve");
            PatchNoOp(asm, "ChallengeData", "Validate");
            PatchNoOp(asm, "UI.Settings.PanelCarouselGamepad", "Awake", "OnEnable", "OnDisable", "OnDestroy");
            FixTicketCombiner(asm);
            PatchDefaultInput(asm, patchesAsm);
            FixNightMarketStart(asm);
            PatchNoOp(asm, "PlayerGamepadScratching", "Awake", "Update", "OnDestroy");
            PatchWithSelfHelper(asm, patchesAsm, "AutoScrolling", "Start", "InitAutoScrolling");
            PatchWithSelfHelper(asm, patchesAsm, "CreditsScroller", "Awake", "InitCreditsScroller");
            FixPlayerTableDropInTrash(asm, patchesAsm);
            PatchReturnFloat(asm, "ShuffledDescription", "GetMonospaceAdvance", 0f);
            PatchReplaceStorageNewObj(asm, "SaveManager/<Awake>d__34", "MoveNext", "FileSystemSaveStorage", "WebSaveStorage");
            PatchReplaceStorageNewObj(asm, "SaveManager", "CreateStorage", "FileSystemSaveStorage", "WebSaveStorage");
            PatchReplaceStorageNewObj(asm, "SaveManager", "DeleteSaveOnDisk", "FileSystemSaveStorage", "WebSaveStorage");
            FixAllVector2Bits(asm);
            FixChallengeUnlockTryParse(asm, patchesAsm);
            FixChallengeTryParseValuedEntry(asm);
            FixCursorManagerStart(asm);
            FixShopPanelLevelLabel(asm, patchesAsm);
            FixPrestigeWarningActive(asm, patchesAsm);
            FixBadgeCollectionIsActive(asm, patchesAsm);
            FixItemSpawnerCreate(asm, patchesAsm);
            FixTicketRefs(asm, patchesAsm);
            FixSlotReveal(asm, patchesAsm);
            FixScratchMask(asm, patchesAsm);
            FixScratchTargetGate(asm, patchesAsm);
            PatchNoOp(asm, "SymbolSlot", "Highlight");
            PatchNoOp(asm, "ProgressionManager", "UpdateProgressionBar");
            PatchNoOp(asm, "ItemSpawner", "SpawnScratchParticle");
            FixCheckGenerateCustomTicket(asm, patchesAsm);
            FixMusicPlayer(asm, patchesAsm);
            FixSceneTransition(asm, patchesAsm);
            PatchCompletedTask(asm, completedRef);
            asm.Write(tempOut);
        }
        patchesAsm.Dispose();
        File.Copy(tempOut, gameDll, true);
        File.Delete(tempOut);
        Console.WriteLine("Wrote patched " + gameDll);
        return 0;
    }
}
