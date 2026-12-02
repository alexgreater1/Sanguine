using System;
using System.IO;
using System.Linq;
using System.Reflection;

// Searches every type and member name in the game's interop Assembly-CSharp for keywords.
// Reflection only (nothing is invoked).
static class Search
{
    public static void Run(string bep, string[] words)
    {
        var asm = Assembly.LoadFrom(Path.Combine(bep, "interop", "Assembly-CSharp.dll"));
        Type[] types;
        try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        const BindingFlags F = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var t in types.OrderBy(t => t.FullName))
        {
            bool typeHit = words.Any(w => t.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
            var hits = t.GetMembers(F)
                .Where(m => !m.Name.StartsWith("NativeFieldInfoPtr") && !m.Name.StartsWith("NativeMethodInfoPtr"))
                .Where(m => words.Any(w => m.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .Select(m => m is MethodInfo mi
                    ? $"{(mi.IsStatic ? "static " : "")}{mi.ReturnType.Name} {mi.Name}({string.Join(", ", mi.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})"
                    : m is PropertyInfo pi ? $"prop {pi.PropertyType.Name} {pi.Name}" : $"{m.MemberType} {m.Name}")
                .Distinct().ToList();
            if (!typeHit && hits.Count == 0) continue;
            Console.WriteLine($"=== {t.FullName}{(typeHit ? "  [type name match]" : "")}");
            foreach (var h in hits.Take(25)) Console.WriteLine("    " + h);
        }
    }
}
