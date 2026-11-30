using Serilog.Events;
using Serilog.Formatting;

namespace Kora;

/// <summary>Writes every log event with a UTC timestamp, whichever clock or offset produced it.</summary>
internal sealed class UtcTextFormatter(ITextFormatter inner) : ITextFormatter
{
    public void Format(LogEvent logEvent, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        if (logEvent.Timestamp.Offset != TimeSpan.Zero)
        {
            logEvent = new LogEvent(logEvent.Timestamp.ToUniversalTime(), logEvent.Level, logEvent.Exception,
                logEvent.MessageTemplate, logEvent.Properties.Select(pair => new LogEventProperty(pair.Key, pair.Value)),
                logEvent.TraceId ?? default, logEvent.SpanId ?? default);
        }
        inner.Format(logEvent, output);
    }
}
