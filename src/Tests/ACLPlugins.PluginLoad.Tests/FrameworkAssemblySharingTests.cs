using System.Reflection;
using System.Runtime.Loader;
using System.Xml.Linq;
using ACLPlugins.Runtime.Services;

namespace ACLPlugins.PluginLoad.Tests;

/// <summary>
/// 插件编译时引用的框架程序集，加载后必须和宿主是同一份，否则契约、实体基类、内容类型会变成两套类型。
/// 插件目录里即便带着一份副本，也要交给宿主。
/// </summary>
public class FrameworkAssemblySharingTests : IDisposable
{
    private readonly string _pluginDir = Path.Combine(Path.GetTempPath(), $"FrameworkSharing_{Guid.NewGuid():N}");
    private CollectibleAssemblyLoadContext? _context;

    public static TheoryData<string> FrameworkAssembliesReferencedByPlugins()
    {
        var root = FindRepoRoot();
        var modules = Path.Combine(root, "Modules");
        var names = Directory.EnumerateFiles(modules, "*.csproj", SearchOption.AllDirectories)
            .SelectMany(project => XDocument.Load(project).Descendants("ProjectReference")
                .Select(r => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!,
                    r.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar)))))
            .Where(path => !path.StartsWith(modules + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Select(Path.GetFileNameWithoutExtension)
            .Distinct()
            .Order(StringComparer.Ordinal);

        var data = new TheoryData<string>();
        foreach (var name in names) data.Add(name!);
        return data;
    }

    [Theory]
    [MemberData(nameof(FrameworkAssembliesReferencedByPlugins))]
    public void Plugin_Resolves_Framework_Assembly_To_The_Host_Copy(string assemblyName)
    {
        var hostCopy = AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(assemblyName));

        Directory.CreateDirectory(_pluginDir);
        File.Copy(hostCopy.Location, Path.Combine(_pluginDir, Path.GetFileName(hostCopy.Location)));
        var tfm = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Name;
        var probe = Path.Combine(FindRepoRoot(), "Tests", "ACLPlugins.PluginLoad.Tests", "ProbePlugin",
            "bin", "Debug", tfm, "ACLPlugins.PluginLoad.Probe.dll");
        var pluginPath = Path.Combine(_pluginDir, Path.GetFileName(probe));
        File.Copy(probe, pluginPath);

        _context = new CollectibleAssemblyLoadContext(pluginPath);

        Assert.Same(hostCopy, _context.LoadFromAssemblyName(new AssemblyName(assemblyName)));
    }

    public void Dispose()
    {
        _context?.Unload();
        try { Directory.Delete(_pluginDir, recursive: true); } catch { }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ACLPlugins.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("找不到仓库根目录。");
    }
}
