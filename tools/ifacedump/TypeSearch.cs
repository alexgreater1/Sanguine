using System;
using System.IO;
using System.Linq;
using System.Reflection;

// Lists members (fields, properties, method parameters/returns) whose TYPE name contains a word.
// Reflection only (nothing is invoked).
static class TypeSearch
{
    static string N(Type t) => t == null ? "?" : t.IsGenericType
        ? t.Name.Split('`')[0] + "<" + string.Join(",", t.GetGenericArguments().Select(N)) + ">"
        : t.IsByRef ? N(t.GetElementType()) + "&" : t.Name;

    public static void Run(string bep, string[] words)
    {
        var asm = Assembly.LoadFrom(Path.Combine(bep, "interop", "Assembly-CSharp.dll"));
        Type[] types;
        try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        const BindingFlags F = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        bool Hit(Type t) { var s = N(t); return words.Any(w => s.Contains(w, StringComparison.Ordinal)); }
        foreach (var t in types.OrderBy(t => t.FullName))
        {
            var lines = new System.Collections.Generic.List<string>();
            foreach (var p in t.GetProperties(F)) if (Hit(p.PropertyType)) lines.Add($"prop {N(p.PropertyType)} {p.Name}");
            foreach (var m in t.GetMethods(F))
            {
                if (m.IsSpecialName) continue;
                if (Hit(m.ReturnType) || m.GetParameters().Any(p => Hit(p.ParameterType)))
                    lines.Add($"meth {(m.IsStatic ? "static " : "")}{N(m.ReturnType)} {m.Name}({string.Join(", ", m.GetParameters().Select(p => N(p.ParameterType) + " " + p.Name))})");
            }
            if (lines.Count == 0) continue;
            Console.WriteLine("=== " + t.FullName);
            foreach (var l in lines.Distinct().Take(30)) Console.WriteLine("    " + l);
        }
    }
}
