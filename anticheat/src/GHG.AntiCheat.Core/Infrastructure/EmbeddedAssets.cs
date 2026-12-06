using System.Reflection;

namespace GHG.AntiCheat.Core.Infrastructure;

public static class EmbeddedAssets
{
    public static Stream? Open(string name)
    {
        foreach (var assembly in CandidateAssemblies())
        {
            try
            {
                var stream = assembly.GetManifestResourceStream(name);
                if (stream is not null) return stream;
            }
            catch
            {
                // Keep looking in other loaded assemblies.
            }
        }

        return null;
    }

    public static string? ReadText(string name)
    {
        try
        {
            using var stream = Open(name);
            if (stream is null) return null;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch
        {
            return null;
        }
    }

    private static IEnumerable<Assembly> CandidateAssemblies()
    {
        var entry = Assembly.GetEntryAssembly();
        if (entry is not null) yield return entry;

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly == entry) continue;
            if (assembly.IsDynamic) continue;
            yield return assembly;
        }
    }
}
