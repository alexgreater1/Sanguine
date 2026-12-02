using System;
using System.IO;
using System.Linq;
using System.Reflection;

// Lists the public surface (fields, properties, methods with signatures) of interop wrapper types.
// Loads the wrapper assemblies for reflection only; no game code runs (no members are invoked).
// usage: ifacedump <BepInEx folder> <type name substring> [more substrings...]
var bep = args[0];
string[] dirs = { Path.Combine(bep, "interop"), Path.Combine(bep, "core"), Path.Combine(bep, "..", "dotnet") };
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    var n = new AssemblyName(e.Name).Name + ".dll";
    foreach (var d in dirs) { var p = Path.Combine(d, n); if (File.Exists(p)) return Assembly.LoadFrom(p); }
    return null;
};
if (args.Length > 1 && args[1] == "--search") { Search.Run(bep, args.Skip(2).ToArray()); return; }
if (args.Length > 1 && args[1] == "--types") { TypeSearch.Run(bep, args.Skip(2).ToArray()); return; }
// --asm <interop assembly name> <type substrings...>: dump types of another interop assembly
// (e.g. --asm UnityEngine.IMGUIModule UnityEngine.GUI), to see what the game's build kept.
string asmName = "Assembly-CSharp";
if (args.Length > 2 && args[1] == "--asm") { asmName = args[2]; args = new[] { bep }.Concat(args.Skip(3)).ToArray(); }
var asm = Assembly.LoadFrom(Path.Combine(bep, "interop", asmName + ".dll"));
Type[] types;
try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }

string Sig(Type t) => t == null ? "?" : t.IsGenericType
    ? t.Name.Split('`')[0] + "<" + string.Join(",", t.GetGenericArguments().Select(Sig)) + ">" : t.Name;

foreach (var want in args.Skip(1))
{
    foreach (var t in types.Where(t => t.FullName != null && t.FullName.Contains(want, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.FullName))
    {
        Console.WriteLine($"=== {t.FullName} : {Sig(t.BaseType)}");
        const BindingFlags F = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var f in t.GetFields(F)) Console.WriteLine($"  field {(f.IsStatic ? "static " : "")}{Sig(f.FieldType)} {f.Name}");
        foreach (var p in t.GetProperties(F))
        {
            if (p.Name is "Pointer" or "WasCollected" or "ObjectClass") continue;
            bool st = (p.GetMethod ?? p.SetMethod)?.IsStatic == true;
            Console.WriteLine($"  prop  {(st ? "static " : "")}{Sig(p.PropertyType)} {p.Name} {(p.CanRead ? "get" : "")}{(p.CanWrite ? "/set" : "")}");
        }
        foreach (var m in t.GetMethods(F))
        {
            if (m.IsSpecialName) continue;
            Console.WriteLine($"  meth  {(m.IsStatic ? "static " : "")}{Sig(m.ReturnType)} {m.Name}({string.Join(", ", m.GetParameters().Select(p => Sig(p.ParameterType) + " " + p.Name))})");
        }
    }
}
