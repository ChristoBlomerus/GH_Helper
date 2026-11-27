using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
static class Deps
{
    public static void Run(string[] dlls)
    {
        foreach (var dll in dlls)
        {
            using var pe = new PEReader(File.OpenRead(dll));
            var md = pe.GetMetadataReader();
            var refs = md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name)).OrderBy(n => n);
            Console.WriteLine($"{Path.GetFileName(dll)} -> {string.Join(", ", refs)}");
        }
    }
}
