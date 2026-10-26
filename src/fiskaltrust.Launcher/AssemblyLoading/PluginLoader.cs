using System.Reflection;

namespace fiskaltrust.Launcher.AssemblyLoading
{

    public class PluginLoader
    {
        // The SQLitePCLRaw stack keeps its provider in static state (SQLitePCL.raw) and is bootstrapped via a
        // versionless, reflection based Type.GetType("SQLitePCL.Batteries_V2, SQLitePCLRaw.batteries_v2") from within
        // Microsoft.Data.Sqlite. If the launcher itself contains these assemblies (project references to the
        // middleware/helper projects) in a different version than a runtime loaded package, PreferSharedTypes would
        // load some of them from the host and some from the package. Microsoft.Data.Sqlite would then talk to a
        // different SQLitePCL.raw instance than the one that has been initialized.
        // Keeping the whole stack private makes every package use its own consistent copy (and fall back to the
        // host's copy if the package does not ship it).
        private static readonly string[] PrivateAssemblyNames =
        [
            "Microsoft.Data.Sqlite",
            "SQLitePCLRaw.core",
            "SQLitePCLRaw.batteries_v2",
            "SQLitePCLRaw.provider.e_sqlite3",
        ];

        public T LoadComponent<T>(string path, Type[] sharedTypes)
        {
            var loader = McMaster.NETCore.Plugins.PluginLoader.CreateFromAssemblyFile(
                Path.GetFullPath(path),
                sharedTypes: sharedTypes,
                config =>
                {
                    config.PreferSharedTypes = true;
                    foreach (var name in PrivateAssemblyNames)
                    {
                        config.PrivateAssemblies.Add(new AssemblyName(name));
                    }
                });

            var type = loader.LoadDefaultAssembly().GetTypes().Where(t => typeof(T).IsAssignableFrom(t) && !t.IsAbstract).FirstOrDefault() ?? throw new Exception($"Could not load {nameof(T)} from {path}.");
            return (T?)Activator.CreateInstance(type) ?? throw new Exception($"Could not create {nameof(T)} instance.");
        }
    }
}
