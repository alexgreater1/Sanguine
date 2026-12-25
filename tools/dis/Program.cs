using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection.Metadata; using System.Reflection.PortableExecutable; using System.Text.RegularExpressions; using Iced.Intel;
class P {
  // dis <game> <FieldType[,Type]> <Type.Method> ...
  static string Attr(MetadataReader md, CustomAttributeHandleCollection cs, string key) {
    foreach (var ch in cs) { var b = md.GetBlobBytes(md.GetCustomAttribute(ch).Value); string s = System.Text.Encoding.ASCII.GetString(b); int i = s.IndexOf(key); if (i < 0) continue; int j = s.IndexOf("0x", i); if (j < 0) continue; int e = j + 2; while (e < s.Length && Uri.IsHexDigit(s[e])) e++; return s.Substring(j + 2, e - j - 2); } return null; }
  static void Main(string[] a) {
    var names = new SortedDictionary<uint,string>(); var fields = new Dictionary<uint,List<string>>(); var ft = a[1].Split(','); var rvaOf = new HashSet<uint>();
    foreach (var dll in Directory.GetFiles(Directory.Exists(Path.Combine(a[0], "BepInEx", "dummy")) ? Path.Combine(a[0], "BepInEx", "dummy") : Environment.GetEnvironmentVariable("DIS_DUMMY") ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "dist", "dummy"), "*.dll")) {
      try { using var fs = File.OpenRead(dll); using var pe = new PEReader(fs); var md = pe.GetMetadataReader();
      foreach (var th in md.TypeDefinitions) { var t = md.GetTypeDefinition(th); string tn = md.GetString(t.Name);
        if (ft.Contains(tn)) foreach (var fh in t.GetFields()) { var f = md.GetFieldDefinition(fh); var o = Attr(md, f.GetCustomAttributes(), "Offset"); if (o == null) continue; uint off = Convert.ToUInt32(o, 16); if (!fields.TryGetValue(off, out var l)) fields[off] = l = new(); bool st = (f.Attributes & System.Reflection.FieldAttributes.Static) != 0; l.Add((st ? "static " : "") + tn[..Math.Min(3, tn.Length)] + "." + md.GetString(f.Name)); }
        foreach (var mh in t.GetMethods()) { var m = md.GetMethodDefinition(mh); var r = Attr(md, m.GetCustomAttributes(), "RVA"); if (r == null || r.Length < 2) continue; uint rva = Convert.ToUInt32(r, 16); if (rva == 0) continue; if (a.Length > 3 && a[2] == "--rva" && tn + "." + md.GetString(m.Name) == a[3]) { Console.WriteLine($"{a[3]} at 0x{rva:X}"); rvaOf.Add(rva); } names[rva] = names.TryGetValue(rva, out var old) && old.Length < 200 ? old + "|" + tn + "." + md.GetString(m.Name) : tn + "." + md.GetString(m.Name) + "/" + m.GetParameters().Count; } }
      } catch (Exception e) { Console.WriteLine(Path.GetFileName(dll) + ": " + e.Message); } }
    var keys = names.Keys.ToArray(); var bytes = File.ReadAllBytes(Path.Combine(a[0], "GameAssembly.dll")); var ph = new PEReader(new MemoryStream(bytes)).PEHeaders;
    int Raw(uint rva) { foreach (var s in ph.SectionHeaders) if (rva >= s.VirtualAddress && rva < s.VirtualAddress + s.SizeOfRawData) return (int)(rva - s.VirtualAddress + s.PointerToRawData); return -1; }
    if (a.Length > 3 && a[2] == "--who") {      // dis <game> - --who <Type.Method>: every method that calls it (E8 / E9)
      var targets = names.Where(k => k.Value.Split('|').Any(n => n == a[3] || n.StartsWith(a[3] + "/"))).Select(k => k.Key).ToHashSet();
      for (int k = 0; k < keys.Length; k++) { uint st = keys[k], en = k + 1 < keys.Length ? keys[k + 1] : st + 4000; int o = Raw(st); if (o < 0 || en - st > 200000) continue;
        var dec = Decoder.Create(64, new ByteArrayCodeReader(bytes, o, (int)(en - st))); dec.IP = st; int hits = 0;
        while (dec.IP < en) { var i = dec.Decode(); if (i.IsInvalid) break; if ((i.Mnemonic == Mnemonic.Call || i.Mnemonic == Mnemonic.Jmp) && i.IsCallNear | i.IsJmpNear && targets.Contains((uint)i.NearBranchTarget)) hits++; }
        if (hits > 0) Console.WriteLine($"{names[st]} at 0x{st:X}: {hits}x"); }
      return; }
    for (int q = 2; q < a.Length; q++) foreach (var w in names.Where(k => rvaOf.Contains(k.Key) && q == 3 || k.Value.Split('|').Any(n => n == a[q] || n.StartsWith(a[q] + "/"))).ToArray()) {
      int k = Array.BinarySearch(keys, w.Key); uint end = k + 1 < keys.Length ? keys[k + 1] : w.Key + 4000; int o = Raw(w.Key);
      Console.WriteLine($"=== {w.Value} at 0x{w.Key:X}, {end - w.Key} bytes");
      var dec = Decoder.Create(64, new ByteArrayCodeReader(bytes, o, (int)(end - w.Key))); dec.IP = w.Key; var fmt = new MasmFormatter(); fmt.Options.HexPrefix = "0x"; fmt.Options.HexSuffix = ""; var so = new StringOutput();
      while (dec.IP < end) { var i = dec.Decode(); if (i.IsInvalid) break; fmt.Format(i, so); string s = so.ToStringAndReset(), note = "";
        if (i.IsIPRelativeMemoryOperand) { uint at = (uint)i.IPRelativeMemoryAddress; int r = Raw(at); if (r > 0 && i.Mnemonic.ToString().EndsWith("ss") ) note = $" ; {BitConverter.ToSingle(bytes, r):g6}"; else if (r > 0 && i.Mnemonic.ToString().EndsWith("ps")) note = $" ; ({BitConverter.ToSingle(bytes, r):g4} {BitConverter.ToInt32(bytes, r):X})"; s = Regex.Replace(s, @"\[.*\]", $"[@{at:X}]"); }
        else if (i.MemoryBase != Register.None && i.MemoryBase != Register.RSP && i.MemoryDisplacement64 != 0 && fields.TryGetValue((uint)i.MemoryDisplacement64, out var fl)) note = " ; " + string.Join(" / ", fl);
        if (i.Mnemonic == Mnemonic.Call || (i.Mnemonic == Mnemonic.Jmp && i.IsJmpNear)) if (names.TryGetValue((uint)i.NearBranchTarget, out var c)) note = " ; " + c;
        if (i.Mnemonic == Mnemonic.Int3) continue;
        Console.WriteLine($"{i.IP:X} {s}{note}"); } } } }