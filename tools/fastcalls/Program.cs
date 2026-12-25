using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// (182) Run after the build: fastcalls <Sanguine.dll> <folder with the interop assemblies> <folder with BepInEx's core>
// 1. every call to a method some method of CarlFlow.Fast names with [For("Type::member")] calls that one instead
// 2. every reader of a plain field of the game's objects (HitZone.Body, RagdollBody.Id ..) becomes one of our own that knows where the field lies
// Nothing inside Fast itself is touched: its slow ways stay the usual calls.
static class Program
{
    static int Main(string[] args)
    {
        string dll = args[0];
        var res = new DefaultAssemblyResolver();
        foreach (var d in args.Skip(1)) res.AddSearchDirectory(d);
        res.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(dll)));
        var bytes = new MemoryStream(File.ReadAllBytes(dll));
        using var asm = AssemblyDefinition.ReadAssembly(bytes, new ReaderParameters { AssemblyResolver = res });
        var mod = asm.MainModule;
        var fast = mod.GetType("CarlFlow.Fast");
        if (fast == null) { Console.WriteLine("fastcalls: no CarlFlow.Fast in it"); return 1; }
        if (mod.GetType("CarlFlow.FastFields") != null) { Console.WriteLine("fastcalls: already done"); return 0; }
        MethodDefinition Own(string n) => fast.Methods.First(m => m.Name == n);

        // ---- the table
        var table = new Dictionary<string, List<MethodDefinition>>();
        foreach (var m in fast.Methods)
            foreach (var a in m.CustomAttributes.Where(a => a.AttributeType.Name == "ForAttribute"))
            {
                string k = (string)a.ConstructorArguments[0].Value;
                if (!table.TryGetValue(k, out var l)) table[k] = l = new();
                l.Add(m);
                m.IsPrivate = false; m.IsAssembly = true;
            }
        foreach (var n in new[] { "Ptr", "Wrap", "NewOf", "Offset" }) { var m = Own(n); m.IsPrivate = false; m.IsAssembly = true; }

        // ---- the field readers
        var fields = new TypeDefinition("CarlFlow", "FastFields", TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, mod.TypeSystem.Object);
        var made = new Dictionary<string, MethodDefinition>();
        MethodDefinition Reader(MethodReference r)
        {
            string key = r.FullName;
            if (made.TryGetValue(key, out var have)) return have;
            made[key] = null;
            if (r.HasParameters || !r.HasThis || !r.Name.StartsWith("get_") || r.DeclaringType is GenericInstanceType) return null;
            MethodDefinition d;
            try { d = r.Resolve(); } catch { return null; }
            if (d == null || !d.HasBody || d.DeclaringType.IsValueType) return null;
            var c = d.Body.Instructions.Where(i => i.OpCode != OpCodes.Nop).ToList();
            // ldarg.0, call ..ToPtrNotNull, ldsfld the field, call il2cpp_field_get_offset, add, stloc.0, ldloc.0, ..
            if (c.Count < 9 || c[0].OpCode != OpCodes.Ldarg_0 || !(c[1].Operand is MethodReference p && p.Name == "Il2CppObjectBaseToPtrNotNull") || !(c[2].OpCode == OpCodes.Ldsfld && c[2].Operand is FieldReference f)
                || !(c[3].Operand is MethodReference o && o.Name == "il2cpp_field_get_offset") || c[4].OpCode != OpCodes.Add || c[5].OpCode != OpCodes.Stloc_0 || c[6].OpCode != OpCodes.Ldloc_0) return null;
            TypeReference wrapped = null, plain = null;
            if (c.Count == 9 && c[7].OpCode == OpCodes.Ldobj && c[8].OpCode == OpCodes.Ret) plain = mod.ImportReference((TypeReference)c[7].Operand);
            else if (c[7].OpCode == OpCodes.Ldind_I && c[8].OpCode == OpCodes.Dup && c.Count == 15 && c[13].Operand is GenericInstanceMethod g && g.Name == "Get" && g.DeclaringType.Name == "Il2CppObjectPool") wrapped = mod.ImportReference(g.GenericArguments[0]);
            else return null;
            var self = mod.ImportReference(r.DeclaringType);
            int k = fields.Fields.Count;
            var off = new FieldDefinition("o" + k, FieldAttributes.Assembly | FieldAttributes.Static, mod.TypeSystem.Int32);
            fields.Fields.Add(off);
            var ask = new MethodDefinition("i" + k, MethodAttributes.Private | MethodAttributes.Static, mod.TypeSystem.Int32) { ImplAttributes = MethodImplAttributes.NoInlining };
            var il = ask.Body.GetILProcessor();
            il.Emit(OpCodes.Ldtoken, self); il.Emit(OpCodes.Ldstr, f.Name); il.Emit(OpCodes.Call, Own("OffsetOf")); il.Emit(OpCodes.Dup); il.Emit(OpCodes.Stsfld, off); il.Emit(OpCodes.Ret);
            fields.Methods.Add(ask);
            var get = new MethodDefinition(r.DeclaringType.Name + "_" + r.Name.Substring(4) + "_" + k, MethodAttributes.Assembly | MethodAttributes.Static, wrapped ?? plain) { ImplAttributes = MethodImplAttributes.AggressiveInlining };
            get.Parameters.Add(new ParameterDefinition("o", ParameterAttributes.None, self));
            il = get.Body.GetILProcessor();
            var go = il.Create(OpCodes.Conv_I);
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Call, Own("Ptr")); il.Emit(OpCodes.Ldsfld, off); il.Emit(OpCodes.Dup); il.Emit(OpCodes.Brtrue, go); il.Emit(OpCodes.Pop); il.Emit(OpCodes.Call, ask);
            il.Append(go); il.Emit(OpCodes.Add);
            if (plain != null) il.Emit(OpCodes.Ldobj, plain);
            else { il.Emit(OpCodes.Ldind_I); var w = new GenericInstanceMethod(Own("Wrap")); w.GenericArguments.Add(wrapped); il.Emit(OpCodes.Call, w); }
            il.Emit(OpCodes.Ret);
            get.Body.MaxStackSize = 4;
            fields.Methods.Add(get);
            return made[key] = get;
        }

        // ---- the calls
        static string Plain(TypeReference t) => t.FullName;
        static bool Fits(MethodDefinition to, MethodReference r, bool isNew, TypeReference decl)
        {
            var want = new List<TypeReference>();
            if (isNew) { if (to.ReturnType.FullName != decl.FullName) return false; }
            else if (r.HasThis) { if (to.Parameters.Count == 0) return false; want.Add(null); }
            want.AddRange(r.Parameters.Select(p => p.ParameterType));
            if (to.Parameters.Count != want.Count) return false;
            for (int i = 0; i < want.Count; i++)
            {
                var have = to.Parameters[i].ParameterType;
                if (want[i] == null)
                {
                    // (`this`: a struct's comes by address)
                    bool byRef = have is ByReferenceType;
                    var bare = (byRef ? ((ByReferenceType)have).ElementType : have).GetElementType().FullName;
                    if (bare != decl.GetElementType().FullName) return false;
                    continue;
                }
                if (want[i].IsGenericParameter || have.IsGenericParameter) { if (want[i].IsGenericParameter != have.IsGenericParameter) return false; continue; }
                if (Plain(want[i]) != Plain(have)) return false;
            }
            if (!isNew && !r.ReturnType.IsGenericParameter && !to.ReturnType.IsGenericParameter && Plain(r.ReturnType) != Plain(to.ReturnType)) return false;
            return true;
        }
        // a class wrapping one of the game's objects (not one of its structs, which live boxed)
        var kinds = new Dictionary<string, bool>();
        bool Wrapper(TypeReference t)
        {
            if (kinds.TryGetValue(t.FullName, out bool k)) return k;
            try { for (var d = t.Resolve(); d != null; d = d.BaseType?.Resolve()) { if (d.FullName == "Il2CppSystem.ValueType") break; if (d.FullName == "Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase") { k = true; break; } } } catch { k = false; }
            return kinds[t.FullName] = k;
        }
        int wrappers = 0;
        int swapped = 0, readers = 0; var count = new Dictionary<string, int>();
        IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> q) { foreach (var t in q) { if (t == fast || t.FullName == "CarlFlow.Rays") continue; yield return t; foreach (var u in All(t.NestedTypes)) yield return u; } }
        foreach (var t in All(mod.Types).ToList())
            foreach (var m in t.Methods.Where(m => m.HasBody))
                foreach (var i in m.Body.Instructions)
                {
                    if (i.Operand is not MethodReference r || (i.OpCode != OpCodes.Call && i.OpCode != OpCodes.Callvirt && i.OpCode != OpCodes.Newobj)) continue;
                    if (r.DeclaringType.Scope == mod || (i.Previous != null && i.Previous.OpCode == OpCodes.Constrained)) continue;
                    bool isNew = i.OpCode == OpCodes.Newobj;
                    if (isNew && r.Parameters.Count == 1 && r.Parameters[0].ParameterType.FullName == "System.IntPtr" && r.DeclaringType is not GenericInstanceType && Wrapper(r.DeclaringType))
                    {
                        var g = new GenericInstanceMethod(Own("NewOf")); g.GenericArguments.Add(r.DeclaringType);
                        i.OpCode = OpCodes.Call; i.Operand = g; wrappers++;
                        continue;
                    }
                    if (table.TryGetValue(r.DeclaringType.GetElementType().FullName + "::" + r.Name, out var ways))
                    {
                        var to = ways.FirstOrDefault(w => Fits(w, r, isNew, r.DeclaringType));
                        if (to == null) continue;
                        MethodReference use = to;
                        if (to.HasGenericParameters) { var g = new GenericInstanceMethod(to); foreach (var a in ((GenericInstanceType)r.DeclaringType).GenericArguments) g.GenericArguments.Add(a); use = g; }
                        i.OpCode = OpCodes.Call; i.Operand = use;
                        swapped++; count[to.Name] = count.GetValueOrDefault(to.Name) + 1;
                    }
                    else if (!isNew && Reader(r) is { } get) { i.OpCode = OpCodes.Call; i.Operand = get; readers++; }
                }
        mod.Types.Add(fields);
        var tmp = dll + ".fast";
        asm.Write(tmp);
        bytes.Dispose();
        File.Copy(tmp, dll, true); File.Delete(tmp);
        Console.WriteLine($"fastcalls: {swapped} calls made direct ({table.Count} kinds), {readers} reads of {fields.Methods.Count / 2} fields of the game's objects, {wrappers} wrappers made by hand");
        var idle = table.Keys.Where(k => !table[k].Any(m => count.ContainsKey(m.Name))).ToList();
        if (args.Contains("-v") || idle.Count > 0) Console.WriteLine("  not used: " + string.Join(", ", idle));
        return 0;
    }
}