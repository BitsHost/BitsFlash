using System.Text;

namespace BitsFlash.Core;

public sealed class SessionLogService
{
    private readonly string _logDirectory;
    private readonly string _sessionLogPath;
    private readonly object _lock = new();

    public SessionLogService()
    {
        _logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BitsFlash",
            "logs");

        Directory.CreateDirectory(_logDirectory);
        _sessionLogPath = Path.Combine(_logDirectory, $"session-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        WriteLine("Session started.");
    }

    public string SessionLogPath => _sessionLogPath;

    public void Info(string message) => WriteLine($"INFO  {message}");

    public void Warn(string message) => WriteLine($"WARN  {message}");

    public void Error(string message) => WriteLine($"ERROR {message}");

    public void Event(string category, string message, IReadOnlyDictionary<string, string>? metadata = null)
    {
        var builder = new StringBuilder($"{category}: {message}");
        if (metadata is not null)
        {
            foreach (var entry in metadata)
            {
                builder.Append($" | {entry.Key}={entry.Value}");
            }
        }

        WriteLine(builder.ToString());
    }

    private void WriteLine(string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
        lock (_lock)
        {
            File.AppendAllText(_sessionLogPath, line);
        }
    }
}
