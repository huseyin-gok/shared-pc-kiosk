using System.Diagnostics;

namespace SharedPc.Kiosk.Services;

internal static class KioskLog
{
    private const string Source = "Shared PC Kiosk";

    public static void Information(string message)
    {
        Write(message, EventLogEntryType.Information, 1);
    }

    public static void Warning(string message)
    {
        Write(message, EventLogEntryType.Warning, 3);
    }

    private static void Write(string message, EventLogEntryType type, int eventId)
    {
        var text = Sanitize(message);
        try
        {
            if (!EventLog.SourceExists(Source))
            {
                EventLog.CreateEventSource(Source, "Application");
            }

            EventLog.WriteEntry(Source, text, type, eventId);
        }
        catch (Exception)
        {
            SessionCleaner.AppendLog(text);
        }
    }

    private static string Sanitize(string message)
    {
        var text = message.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length <= 800 ? text : text[..800];
    }
}
