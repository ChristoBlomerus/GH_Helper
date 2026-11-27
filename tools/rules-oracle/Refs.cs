using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

static class Refs
{
    // Lists every type and member a game assembly references in a given other assembly (here: UnityEngine.CoreModule).
    public static void Run(string[] dlls, string targetAssembly)
    {
        var all = new SortedDictionary<string, SortedSet<string>>();
        foreach (var dll in dlls)
        {
            using var stream = File.OpenRead(dll);
            using var pe = new PEReader(stream);
            var md = pe.GetMetadataReader();
            var typeRefs = new Dictionary<TypeReferenceHandle, string>();
            foreach (var h in md.TypeReferences)
            {
                var tr = md.GetTypeReference(h);
                if (tr.ResolutionScope.Kind != HandleKind.AssemblyReference) continue;
                var asm = md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name);
                if (asm != targetAssembly) continue;
                var name = md.GetString(tr.Namespace) + "." + md.GetString(tr.Name);
                typeRefs[h] = name;
                all.TryAdd(name, new SortedSet<string>());
            }
            foreach (var h in md.MemberReferences)
            {
                var mr = md.GetMemberReference(h);
                if (mr.Parent.Kind != HandleKind.TypeReference) continue;
                if (!typeRefs.TryGetValue((TypeReferenceHandle)mr.Parent, out var type)) continue;
                all[type].Add(md.GetString(mr.Name) + (mr.GetKind() == MemberReferenceKind.Method ? "()" : ""));
            }
        }
        foreach (var (type, members) in all)
            Console.WriteLine($"{type}: {string.Join(", ", members)}");
        Console.WriteLine($"-- {all.Count} types, {all.Values.Sum(m => m.Count)} members");
    }
}
