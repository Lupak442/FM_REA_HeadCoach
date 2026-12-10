using System.IO;

namespace FM24Assistant.Services;

public sealed class HtmlFolderWatcherService : IDisposable
{
    private FileSystemWatcher? _watcher;
    private readonly object _lock = new();
    private readonly Dictionary<string, DateTime> _lastNotified = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler<string>? HtmlFileDetected;
    public event EventHandler<string>? WatcherError;

    public bool IsWatching => _watcher?.EnableRaisingEvents == true;
    public string WatchedPath { get; private set; } = string.Empty;

    public void Start(string folderPath)
    {
        Stop();

        if (string.IsNullOrWhiteSpace(folderPath))
            throw new ArgumentException("감시할 폴더 경로가 비어 있습니다.", nameof(folderPath));

        Directory.CreateDirectory(folderPath);
        WatchedPath = folderPath;

        _watcher = new FileSystemWatcher(folderPath)
        {
            Filter = "*.htm*",
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
            IncludeSubdirectories = false,
            EnableRaisingEvents = true
        };

        _watcher.Created += OnFileChanged;
        _watcher.Changed += OnFileChanged;
        _watcher.Renamed += (_, e) => HandlePath(e.FullPath);
        _watcher.Error += (_, e) => WatcherError?.Invoke(this, e.GetException().Message);
    }

    public void Stop()
    {
        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Created -= OnFileChanged;
            _watcher.Changed -= OnFileChanged;
            _watcher.Dispose();
            _watcher = null;
        }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        HandlePath(e.FullPath);
    }

    private void HandlePath(string fullPath)
    {
        var ext = Path.GetExtension(fullPath);
        if (!ext.Equals(".html", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".htm", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        lock (_lock)
        {
            var now = DateTime.UtcNow;
            if (_lastNotified.TryGetValue(fullPath, out var prev) && (now - prev).TotalMilliseconds < 1200)
                return;
            _lastNotified[fullPath] = now;
        }

        // Wait briefly for FM24 to finish flushing the HTML file before reading
        _ = Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                await Task.Delay(250);
                try
                {
                    if (!File.Exists(fullPath)) return;
                    using var stream = File.Open(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    if (stream.Length > 0)
                    {
                        HtmlFileDetected?.Invoke(this, fullPath);
                        return;
                    }
                }
                catch (IOException)
                {
                    // File still locked by FM24, retry
                }
            }
        });
    }

    public void Dispose() => Stop();
}
