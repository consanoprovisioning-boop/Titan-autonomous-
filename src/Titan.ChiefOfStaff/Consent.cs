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

        if (SmsOrEmailRefused(text))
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

    private static bool SmsOrEmailRefused(string text)
    {
        if (Contains(text, "do not text", "do not email", "dnt", "opt-out", "opt out", "unsubscribe", "hard bounce"))
        {
            return true;
        }

        // STOPALL is its own carrier keyword. A bare "stop" boundary does not see it.
        if (System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"\b(?:stop|stopall)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            return true;
        }

        // "dont text" / "don't email" never contain the spelled-out "do not ..." phrases.
        // Straighten curly apostrophes only for this check so "didn't" still is not "dnt".
        var straight = text.Replace('\u2019', '\'').Replace('\u2018', '\'');
        return System.Text.RegularExpressions.Regex.IsMatch(
            straight,
            @"\bdon'?t\s+(?:text|email)s?\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private static bool Contains(string text, params string[] needles)
        => needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));
}
