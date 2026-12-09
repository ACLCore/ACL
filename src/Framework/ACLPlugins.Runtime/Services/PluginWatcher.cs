using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;

namespace ACLPlugins.Runtime.Services
{
    public class PluginFileChangedEventArgs : EventArgs
    {
        public string FilePath { get; set; } = "";
    }

    public interface IPluginWatcher
    {
        event EventHandler<PluginFileChangedEventArgs>? OnPluginFileChanged;
        void StartWatching(string directoryPath);
        void StopWatching();
    }

    public class PluginWatcher : IPluginWatcher, IDisposable
    {
        private FileSystemWatcher? _watcher;
        private readonly ConcurrentDictionary<string, DateTime> _lastEventTimes = new();
        private readonly ACLPlugins.Runtime.Services.Shell.IShellHost _shellHost;
        private readonly Microsoft.Extensions.Logging.ILogger<PluginWatcher>? _logger;
        
        public event EventHandler<PluginFileChangedEventArgs>? OnPluginFileChanged;

        public PluginWatcher(ACLPlugins.Runtime.Services.Shell.IShellHost shellHost, Microsoft.Extensions.Logging.ILogger<PluginWatcher>? logger = null)
        {
            _shellHost = shellHost;
            _logger = logger;
        }

        private System.Threading.Timer? _debounceTimer;
        private readonly object _lock = new();
        private string? _pendingFilePath;

        public void StartWatching(string directoryPath)
        {
            if (_watcher != null) return;
            if (!Directory.Exists(directoryPath)) return;

            _watcher = new FileSystemWatcher(directoryPath, "*.dll");
            _watcher.IncludeSubdirectories = true;
            _watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime;

            FileSystemEventHandler handler = (sender, e) =>
            {
                // .history / .temp_ / .trash 里的文件不是在跑的插件：归档、解包不触发重载
                if (IsInternalPath(directoryPath, e.FullPath)) return;

                lock (_lock)
                {
                    _pendingFilePath = e.FullPath;
                    _debounceTimer?.Dispose();
                    _debounceTimer = new System.Threading.Timer(OnDebounceTimerElapsed, e.FullPath, 1000, System.Threading.Timeout.Infinite);
                }
            };

            _watcher.Changed += handler;
            _watcher.Created += handler;
            _watcher.Renamed += (sender, e) => handler.Invoke(sender, e);
            _watcher.EnableRaisingEvents = true;

            _logger?.LogInformation("[PluginWatcher] Started watching directory: {DirectoryPath}", directoryPath);
        }

        private async void OnDebounceTimerElapsed(object? state)
        {
            string? filePath = state as string;
            if (string.IsNullOrEmpty(filePath)) return;

            _logger?.LogInformation("[PluginWatcher] Debounce timer triggered for {FileName}. Processing reload...", Path.GetFileName(filePath));

            int retries = 5;
            while (retries > 0)
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        using (File.OpenRead(filePath)) { } // Test file lock
                    }

                    OnPluginFileChanged?.Invoke(this, new PluginFileChangedEventArgs { FilePath = filePath });

                    // 上传 / 回滚已经手动重载过的话，这里会发现文件没变而直接跳过
                    var switched = await _shellHost.ReloadIfPluginFilesChangedAsync($"文件变更 {Path.GetFileName(filePath)}");

                    _logger?.LogInformation(
                        switched
                            ? "[PluginWatcher] Shell Context rebuilt for {FileName}"
                            : "[PluginWatcher] {FileName} changed but plugin set is identical to the active shell; skipped",
                        Path.GetFileName(filePath));
                    break;
                }
                catch (IOException)
                {
                    retries--;
                    await Task.Delay(500);
                    if (retries == 0) _logger?.LogWarning("[PluginWatcher] Failed to process {FileName} after multiple attempts.", Path.GetFileName(filePath));
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "[PluginWatcher] Error during Shell Context rebuild for {FileName}", Path.GetFileName(filePath));
                    break;
                }
            }
        }

        public static bool IsInternalPath(string pluginsDirectory, string fullPath)
        {
            var relative = Path.GetRelativePath(pluginsDirectory, fullPath);
            var firstSegment = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            return ACLPlugins.Abstractions.PluginPaths.IsInternalDirectory(firstSegment);
        }

        public void StopWatching()
        {
            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
                _watcher = null;
            }
        }

        public void Dispose()
        {
            StopWatching();
        }
    }
}
