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

        // "leave me alone" and "never contact me" are the same asked-off
        // request as "do not contact". The spelled-out phrases never match
        // that ordinary SMS wording.
        if (Contains(text, "bought elsewhere", "not in the market", "no further contact", "do not contact", "leave me alone", "never contact me")
            || ContactRefused(text)
            || InterestRefused(text)
            || System.Text.RegularExpressions.Regex.IsMatch(
                text,
                @"\bnot in market\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase
                | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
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

    // "do not text" / "opt out" / STOP already block. These replies are the same
    // revocation in ordinary SMS wording and previously left the lead qualified.
    // CRM permission rows say "opted out" / "opted-out". Those never contain
    // the infinitive "opt out" or the hyphenated noun "opt-out".
    // "opt me out" and "opting out" put a word between opt and out, so the
    // existing "opt out" substring never sees them.
    private static bool SmsOrEmailRefused(string text)
    {
        if (Contains(
                text,
                "do not text",
                "do not email",
                "do not e-mail",
                "opt-out",
                "opt out",
                "optout",
                "opted out",
                "opted-out",
                "opt me out",
                "opting out",
                "unsubscribe",
                "hard bounce",
                "do not sms",
                "do not message",
                "no more text",
                "no more texts",
                "no more texting",
                "no more messages",
                "no more email",
                "no more emails",
                "no more e-mail",
                "no more e-mails"))
        {
            return true;
        }

        if (System.Text.RegularExpressions.Regex.IsMatch(
                text,
                @"\b(?:stop|stopall|dnt)\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            return true;
        }

        if (CarrierReplyOptOut(text))
        {
            return true;
        }

        var straight = StraightApostrophes(text);
        if (ExplicitChannelRefusal(straight))
        {
            return true;
        }

        if (OrdinaryChannelRefusal(straight))
        {
            return true;
        }

        return System.Text.RegularExpressions.Regex.IsMatch(
            straight,
            @"\b(?:please\s+)?remove\s+me\s+from\s+(?:your|this|the)\s+(?:list|texts?|messages?)\b|\btake\s+me\s+off\s+(?:your|this|the)\s+(?:list|texts?|messages?)\b|(?:^|[\n\r]|inbound(?:\s+sms)?\s*[:\-]?|(?:replied|said|texted|sent)\s*[:\-]?)\s*(?:please\s+)?remove\s+me\s*[.!]?\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant
            | System.Text.RegularExpressions.RegexOptions.Multiline);
    }

    // "No more texts" already holds. Ordinary SMS/email refusals such as
    // "please no texts", "I don't want texts", "quit texting me", and
    // "do not send me any texts" never match don't/never plus a bare channel.
    private static bool OrdinaryChannelRefusal(string text)
    {
        const System.Text.RegularExpressions.RegexOptions Options =
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant;

        return System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"\bplease\s+no\s+(?:more\s+)?(?:texts?|e-?mails?|sms|messages?)\b"
            + @"|\b(?:i|we)\s+(?:don'?t|do\s+not)\s+want\s+(?:any\s+|more\s+)?(?:texts?|e-?mails?|sms|messages?)\b"
            + @"|\bquit\s+(?:texting|e-?mailing|messaging)\s+me\b"
            + @"|\b(?:don'?t|do\s+not)\s+send\s+(?:me\s+)?(?:any\s+|more\s+)?(?:texts?|e-?mails?|sms|messages?)\b"
            + @"|\bno\s+(?:texts?|e-?mails?|sms)\s+please\b",
            Options);
    }

    // A refusal can name several channels or include "ever". Use base-form
    // verbs, not plural/conjugated forms ("he never texts me", "Customer never
    // texts me back"). The "never" imperative must start a clause or reported
    // utterance; ordinary narrative such as "they never email me" is not itself
    // a revocation. A later joined "call" does not drop an SMS/email opt-out.
    private static bool ExplicitChannelRefusal(string text)
    {
        const System.Text.RegularExpressions.RegexOptions Options =
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant
            | System.Text.RegularExpressions.RegexOptions.Multiline;

        const string Channel = @"(?:text|e-?mail|sms|message)\b";
        // Later items in a coordinated refusal may also name a voice channel
        // ("Never text, email, or call me") without dropping the SMS/email opt-out.
        const string ChannelOrCall = @"(?:text|e-?mail|sms|message|call)\b";
        const string Join = @"(?:[ \t]*,[ \t]*(?:(?:and/or|and|or)[ \t]+)?|[ \t]*/[ \t]*|[ \t]+(?:and/or|and|or)[ \t]+)";
        const string Channels = Channel + "(?:" + Join + ChannelOrCall + ")*";
        const string SendToMe = @"send[ \t]+me[ \t]+(?:texts?|e-?mails?|sms|messages?)\b";
        const string Intensifier = @"(?:(?:ever|again|please)[ \t]+)*";

        if (System.Text.RegularExpressions.Regex.IsMatch(
                text,
                @"\b(?:don'?t|do[ \t]+not)[ \t]+" + Intensifier + "(?:" + Channels + "|" + SendToMe + ")",
                Options))
        {
            return true;
        }

        const string UtteranceStart = @"(?:^|[\r\n.!?;:""“”']|\b(?:inbound(?:[ \t]+(?:sms|email))?|said|replied|texted|wrote|asked|requested|sent|told[ \t]+(?:me|us))\b[ \t]*[:\-]?[ \t]*)";
        const string RecipientOrEnd = @"(?:[ \t]+(?:me|again)\b|(?=[ \t]*(?:[.!?""“”']|\r?$)))";
        return System.Text.RegularExpressions.Regex.IsMatch(
            text,
            UtteranceStart + @"[ \t]*(?:please[ \t]+)?never[ \t]+" + Intensifier
                + "(?:" + Channels + RecipientOrEnd + "|" + SendToMe + ")",
            Options);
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

    private static bool ContactRefused(string text)
    {
        var straight = StraightApostrophes(text);
        return System.Text.RegularExpressions.Regex.IsMatch(
            straight,
            @"\b(?:don'?t|do\s+not)\s+contact\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    // Live law treats explicit no-interest as do-not-pursue. "not in market"
    // never matches the ordinary SMS reply "not interested". A shopper who is
    // "not interested in the red one" is still looking.
    private static bool InterestRefused(string text)
    {
        var straight = StraightApostrophes(text);
        return System.Text.RegularExpressions.Regex.IsMatch(
            straight,
            @"\b(?:lost interest|no longer interested)\b|\bnot interested\b(?!\s+in\s+(?:the|a|an|that|this)\b)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private static string StraightApostrophes(string text)
        => text.Replace('\u2019', '\'').Replace('\u2018', '\'');

    private static bool Contains(string text, params string[] needles)
        => needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));
}
