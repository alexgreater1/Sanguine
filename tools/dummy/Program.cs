using System; using System.Collections.Generic; using System.IO; using System.Reflection; using Cpp2IL.Core; using Cpp2IL.Core.Api; using Cpp2IL.Core.OutputFormats; using Cpp2IL.Core.ProcessingLayers;
class P {
  // dummy <game folder> <out folder>
  static void Main(string[] a) {
    string g = a[0], data = Path.Combine(g, "CARL_Data"), core = Path.Combine(g, "BepInEx", "core");
    AppDomain.CurrentDomain.AssemblyResolve += (s, e) => { var p = Path.Combine(core, new AssemblyName(e.Name).Name + ".dll"); return File.Exists(p) ? Assembly.LoadFrom(p) : null; };
    var ver = Cpp2IlApi.DetermineUnityVersion(Path.Combine(g, "UnityPlayer.dll"), data);
    Console.WriteLine("unity " + ver);
    Cpp2IlApi.Init(Path.Combine(Path.GetTempPath(), "cpp2il-no-plugins"));      // (registers the x86-64 instruction set)
    Cpp2IlApi.ConfigureLib(false);
    Cpp2IlApi.InitializeLibCpp2Il(Path.Combine(g, "GameAssembly.dll"), Path.Combine(data, "il2cpp_data", "Metadata", "global-metadata.dat"), ver, false);
    var layers = new List<Cpp2IlProcessingLayer> { new AttributeInjectorProcessingLayer() };
    foreach (var l in layers) l.PreProcess(Cpp2IlApi.CurrentAppContext, layers);
    foreach (var l in layers) l.Process(Cpp2IlApi.CurrentAppContext, null);
    Directory.CreateDirectory(a[1]);
    new AsmResolverDllOutputFormatDefault().DoOutput(Cpp2IlApi.CurrentAppContext, a[1]);
    Console.WriteLine("written to " + a[1]);
  }
}
