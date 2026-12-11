using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ACLPlugins.Abstractions;
using ACLPlugins.Runtime.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.FileProviders.Physical;
using Microsoft.Extensions.Primitives;

namespace ACLPlugins.Runtime.Services
{
    /// <summary>
    /// 读取已启用插件下的 <c>/_content/{AssemblyName}/{SubPath}</c> 静态文件；插件启用、停用或新增目录后直接生效，不用重启。
    /// </summary>
    public sealed class PluginContentFileProvider : IFileProvider
    {
        private sealed record CatalogSnapshot(long StateVersion, long GenerationVersion, int DirectoryCount, Dictionary<string, string> WwwRoots);

        private readonly string _pluginsDir;
        private CatalogSnapshot? _snapshot;

        public PluginContentFileProvider(string pluginsDir)
        {
            _pluginsDir = pluginsDir ?? string.Empty;
        }

        public IFileInfo GetFileInfo(string subpath)
        {
            if (string.IsNullOrWhiteSpace(subpath) || string.IsNullOrWhiteSpace(_pluginsDir))
                return new NotFoundFileInfo(subpath);

            var trimmed = subpath.TrimStart('/', '\\');
            var slash = trimmed.IndexOfAny(['/', '\\']);
            if (slash <= 0 || slash >= trimmed.Length - 1)
                return new NotFoundFileInfo(subpath);

            var assemblyName = trimmed[..slash];
            var relativeAsset = trimmed[(slash + 1)..];
            if (ContainsUnsafeSegment(relativeAsset))
                return new NotFoundFileInfo(subpath);

            var wwwRoot = ResolveWwwRoot(assemblyName);
            if (wwwRoot == null)
                return new NotFoundFileInfo(subpath);

            var normalizedRelative = relativeAsset
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);
            var fullCandidate = Path.GetFullPath(Path.Combine(wwwRoot, normalizedRelative));
            var rootPrefix = wwwRoot.EndsWith(Path.DirectorySeparatorChar)
                ? wwwRoot
                : wwwRoot + Path.DirectorySeparatorChar;

            if (!fullCandidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                return new NotFoundFileInfo(subpath);

            var fileInfo = new FileInfo(fullCandidate);
            return fileInfo.Exists ? new PhysicalFileInfo(fileInfo) : new NotFoundFileInfo(subpath);
        }

        public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

        public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

        private string? ResolveWwwRoot(string assemblyName)
        {
            var currentVersion = PluginStateFile.ChangeVersion;
            var currentGeneration = ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.GenerationVersion;
            var snap = Volatile.Read(ref _snapshot);
            if (snap == null || snap.StateVersion != currentVersion || snap.GenerationVersion != currentGeneration)
            {
                snap = BuildSnapshot(currentVersion, currentGeneration);
                Volatile.Write(ref _snapshot, snap);
            }

            if (snap.WwwRoots.TryGetValue(assemblyName, out var wwwRoot))
                return wwwRoot;

            // 未命中缓存时检查是否有运行期新解压的插件目录（未触碰 .state.json 的新增插件）
            if (Directory.Exists(_pluginsDir))
            {
                var currentDirCount = Directory.GetDirectories(_pluginsDir).Length;
                if (currentDirCount != snap.DirectoryCount)
                {
                    snap = BuildSnapshot(PluginStateFile.ChangeVersion, ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.GenerationVersion);
                    Volatile.Write(ref _snapshot, snap);
                    if (snap.WwwRoots.TryGetValue(assemblyName, out wwwRoot))
                        return wwwRoot;
                }
            }

            return null;
        }

        private CatalogSnapshot BuildSnapshot(long stateVersion, long generationVersion)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(_pluginsDir) || !Directory.Exists(_pluginsDir))
                return new CatalogSnapshot(stateVersion, generationVersion, 0, map);

            var disabled = PluginStateFile.LoadDisabled(_pluginsDir);
            var dirs = Directory.GetDirectories(_pluginsDir);
            foreach (var dir in dirs)
            {
                var folderName = Path.GetFileName(dir);
                if (PluginPaths.IsInternalDirectory(folderName) || disabled.Contains(folderName))
                    continue;

                var pluginWwwRoot = Path.Combine(dir, "wwwroot");
                if (!Directory.Exists(pluginWwwRoot))
                    continue;

                var resolvedAssembly = PluginStaticFilesExtensions.ResolveContentAssemblyName(dir);
                if (!string.IsNullOrEmpty(resolvedAssembly))
                {
                    map[resolvedAssembly] = Path.GetFullPath(pluginWwwRoot);
                }
            }

            return new CatalogSnapshot(stateVersion, generationVersion, dirs.Length, map);
        }

        private static bool ContainsUnsafeSegment(string relativePath)
        {
            if (Path.IsPathRooted(relativePath) || relativePath.Contains(':'))
                return true;

            foreach (var seg in relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (seg == "." || seg == "..")
                    return true;
            }

            return false;
        }
    }
}
