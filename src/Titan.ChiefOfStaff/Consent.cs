namespace Titan.ChiefOfStaff;

public static class Consent
{
    public static string? BlockReason(string? historyText)
    {
        if (string.IsNullOrWhiteSpace(historyText))
        {
            return "Manual verification required — history did not load.";
        }

        var text = historyText;
        if (Contains(text, "unable to obtain funding"))
        {
            return "Funding bypass — no later inquiry on file in this text.";
        }

        if (Contains(text, "do not text", "dnt", "opt-out", "opt out", "unsubscribe", "hard bounce")
            || System.Text.RegularExpressions.Regex.IsMatch(text, @"\bstop\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            || CarrierReplyOptOut(text))
        {
            return "SMS/email consent block (DNT, Stop, opt-out, or bounce).";
        }

        if (Contains(text, "do not call", "dnc"))
        {
            return "Do-not-call. Phone is closed. Email/SMS still require their own permission.";
        }

        if (Contains(text, "bought elsewhere", "not in the market", "no further contact", "do not contact"))
        {
            return "Customer asked off or ended the search.";
        }

        return null;
    }

    public static bool PromisesForbiddenTerms(string? draft)
    {
        if (string.IsNullOrWhiteSpace(draft))
        {
            return true;
        }

        var text = draft;
        if (text.Contains("all possible qualifying incentives, rebates, and special manufacturer APR programs", StringComparison.OrdinalIgnoreCase))
        {
            text = text.Replace("all possible qualifying incentives, rebates, and special manufacturer APR programs", "", StringComparison.OrdinalIgnoreCase);
        }

        return Contains(text, "you are approved", "you're approved", "$", "/mo", "per month", "apr ", " at apr", "rebate of", "i can get you", "guaranteed payment", "we will pay");
    }

    // CANCEL, QUIT, END, and REVOKE are carrier opt-out replies, same class as STOP.
    // Match a bare keyword or a recorded reply. Do not treat "cancel my appointment"
    // or "end of the month" as an opt-out.
    private static bool CarrierReplyOptOut(string text)
    {
        const System.Text.RegularExpressions.RegexOptions Options =
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant
            | System.Text.RegularExpressions.RegexOptions.Multiline;

        return System.Text.RegularExpressions.Regex.IsMatch(
                   text,
                   @"^\s*(?:cancel|quit|end|revoke)\s*[.!]?\s*$",
                   Options)
               || System.Text.RegularExpressions.Regex.IsMatch(
                   text,
                   @"\b(?:replied|said|texted|sent)\s*[:\-]?\s*(?:cancel|quit|end|revoke)\b",
                   Options)
               || System.Text.RegularExpressions.Regex.IsMatch(
                   text,
                   @"\binbound(?:\s+sms)?\s*[:\-]?\s*(?:cancel|quit|end|revoke)\b",
                   Options);
    }

    private static bool Contains(string text, params string[] needles)
        => needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));
}
