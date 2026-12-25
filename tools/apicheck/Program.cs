using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.CompilerServices;

// JIT-compiles (without running) every interop method a plugin DLL calls, plus the static
// constructors of their types, to find wrappers whose generated IL is broken in this game.
// usage: apicheck <BepInEx folder> <plugin.dll>
var bep = args[0];
var pluginPath = Path.GetFullPath(args[1]);
string[] dirs = { Path.Combine(bep, "interop"), Path.Combine(bep, "core"), Path.Combine(bep, "..", "dotnet"), Path.GetDirectoryName(pluginPath) };
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    var n = new AssemblyName(e.Name).Name + ".dll";
    foreach (var d in dirs) { var p = Path.Combine(d, n); if (File.Exists(p)) return Assembly.LoadFrom(p); }
    return null;
};

var plugin = Assembly.LoadFrom(pluginPath);
var module = plugin.ManifestModule;
using var fs = File.OpenRead(pluginPath);
using var pe = new System.Reflection.PortableExecutable.PEReader(fs);
var md = pe.GetMetadataReader();

var members = new List<MethodBase>();
int bad = 0;
foreach (var h in md.MemberReferences)
{
    int token = MetadataTokens.GetToken(h);
    try
    {
        var m = module.ResolveMember(token);
        if (m is MethodBase mb) members.Add(mb);
    }
    // (an ArgumentException is a generic of the plugin's own types, which can't be looked up like this and is fine; anything else is a
    // member or a type this game no longer has: the method calling it throws as a whole, before any try/catch of its own)
    catch (ArgumentException e) when (e.GetType() == typeof(ArgumentException)) { Console.WriteLine($"UNRESOLVED member {md.GetString(md.GetMemberReference(h).Name)}: {e.GetType().Name}"); }
    catch (Exception e) { bad++; Console.WriteLine($"GONE from this game: {md.GetString(md.GetMemberReference(h).Name)}: {e.GetType().Name} {e.Message.Split('\n')[0].Trim()}"); }
}
for (int i = 1; i <= md.GetTableRowCount(TableIndex.MethodSpec); i++)
{
    try { if (module.ResolveMethod(0x2B000000 | i) is MethodBase mb) members.Add(mb); } catch { }
}

var interop = members.Where(m => m.DeclaringType?.Assembly.Location.Contains(Path.Combine("BepInEx", "interop")) == true).Distinct().ToList();
Console.WriteLine($"{interop.Count} interop methods referenced");
var types = new HashSet<Type>();
foreach (var m in interop.OrderBy(m => m.DeclaringType.FullName).ThenBy(m => m.Name))
{
    types.Add(m.DeclaringType);
    var sig = $"{m.DeclaringType.FullName}.{m.Name}({string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name))})";
    try { if (!m.ContainsGenericParameters) RuntimeHelpers.PrepareMethod(m.MethodHandle); }
    catch (Exception e) { bad++; Console.WriteLine($"BROKEN {sig}: {e.GetType().Name}"); }
}
foreach (var t in types)
{
    var cctor = t.TypeInitializer;
    if (cctor == null) continue;
    try { RuntimeHelpers.PrepareMethod(cctor.MethodHandle); }
    catch (Exception e) { bad++; Console.WriteLine($"BROKEN {t.FullName}..cctor: {e.GetType().Name}"); }
}
// Generic methods on game/Unity types fail at runtime in this game (il2cpp can't build them),
// which JIT checks cannot see, so any use of one is reported.
foreach (var m in interop.Where(m => m.IsGenericMethod))
{
    bad++;
    Console.WriteLine($"GENERIC (fails in game) {m.DeclaringType.FullName}.{m.Name}<{string.Join(",", m.GetGenericArguments().Select(a => a.Name))}>");
}
Console.WriteLine(bad == 0 ? "ALL OK" : $"{bad} broken");
