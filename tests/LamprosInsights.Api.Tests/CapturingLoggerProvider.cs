using Microsoft.Extensions.Logging;

namespace LamprosInsights.Api.Tests;

public sealed record CapturedLogEntry(
    string Category,
    LogLevel Level,
    string Message,
    Exception? Exception,
    IReadOnlyDictionary<string, string?> State)
{
    /// <summary>Everything an entry could leak: message, structured values, exception text.</summary>
    public string Everything =>
        $"{Message}\n{string.Join("\n", State.Select(kv => $"{kv.Key}={kv.Value}"))}\n{Exception}";
}

/// <summary>Hand-written in-memory logger provider; sees every category the app's log filters allow.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly object _gate = new();
    private readonly List<CapturedLogEntry> _entries = [];

    public IReadOnlyList<CapturedLogEntry> Entries
    {
        get { lock (_gate) { return _entries.ToArray(); } }
    }

    public void Clear()
    {
        lock (_gate) { _entries.Clear(); }
    }

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

    public void Dispose()
    {
    }

    private void Add(CapturedLogEntry entry)
    {
        lock (_gate) { _entries.Add(entry); }
    }

    private sealed class CapturingLogger(CapturingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var values = new Dictionary<string, string?>();
            if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
            {
                foreach (var pair in pairs)
                {
                    values[pair.Key] = pair.Value?.ToString();
                }
            }

            owner.Add(new CapturedLogEntry(category, logLevel, formatter(state, exception), exception, values));
        }
    }
}
