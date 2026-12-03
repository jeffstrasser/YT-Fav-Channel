namespace CnbcTv;

internal static class StatusText
{
    internal static string? SummarizeError(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return message;
        var end = message.IndexOfAny([':', ';', '\r', '\n']);
        var sentence = message.IndexOf(". ", StringComparison.Ordinal);
        if (sentence >= 0 && (end < 0 || sentence < end)) end = sentence;
        var summary = (end < 0 ? message : message[..end]).Trim().TrimEnd('.');
        return summary.Length > 100 ? summary[..97].TrimEnd() + "..." : summary + ".";
    }
}
