using System; using System.Reflection;
class R { static void Main(string[] a) { var asm = Assembly.LoadFile(a[0]); foreach (var r in asm.GetReferencedAssemblies()) Console.WriteLine(r.FullName); Console.WriteLine("Entry: " + asm.EntryPoint); foreach (var at in asm.GetCustomAttributesData()) if (at.AttributeType.Name.Contains("TargetFramework")) Console.WriteLine(at); } }
