using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace MyGamingMap.API.Logging;

public sealed class MessageOnlyConsoleFormatter : ConsoleFormatter
{
    public MessageOnlyConsoleFormatter() : base("message-only")
    {
    }

    public override void Write<TState>(
        in LogEntry<TState> logEntry,
        IExternalScopeProvider? scopeProvider,
        TextWriter textWriter)
    {
        var message = logEntry.Formatter?.Invoke(
            logEntry.State,
            logEntry.Exception);

        if (!string.IsNullOrWhiteSpace(message))
        {
            textWriter.WriteLine(message);
        }

        if (logEntry.Exception is not null)
        {
            textWriter.WriteLine(logEntry.Exception);
        }
    }
}