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
                "no more messages"))
        {
            return true;
        }

        // "Stop by" is an ordinary visit action, not the STOP carrier keyword.
        // Keep all other STOP/DNT detection unchanged.
        if (System.Text.RegularExpressions.Regex.IsMatch(
                text,
                @"\b(?:stop(?!\s+by\b)|stopall|dnt)\b|\bstop\s+by\s+(?:sms|text|e-?mail|message)\b",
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

        return System.Text.RegularExpressions.Regex.IsMatch(
            straight,
            @"\b(?:please\s+)?remove\s+me\s+from\s+(?:your|this|the)\s+(?:list|texts?|messages?)\b|\btake\s+me\s+off\s+(?:your|this|the)\s+(?:list|texts?|messages?)\b|(?:^|[\n\r]|inbound(?:\s+sms)?\s*[:\-]?|(?:replied|said|texted|sent)\s*[:\-]?)\s*(?:please\s+)?remove\s+me\s*[.!]?\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant
            | System.Text.RegularExpressions.RegexOptions.Multiline);
    }

    // Keep a refusal tied to an imperative or a reported request. Ordinary
    // narrative ("they never email me") is not a revocation. Coordinated
    // requests can include voice or in-person actions, but must contain an
    // SMS/email action to set this gate. Unicode whitespace and line wraps
    // are permitted between tokens.
    private static bool ExplicitChannelRefusal(string text)
    {
        const System.Text.RegularExpressions.RegexOptions Options =
            System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant
            | System.Text.RegularExpressions.RegexOptions.Multiline;

        const string Channel = @"(?:text(?:[\s-]+message)?|e-?mail|sms|message)\b";
        const string OtherAction = @"(?:call|visit|drop\s+by|stop\s+by|come\s+by)\b";
        const string Join = @"(?:\s*,\s*(?:(?:and/or|and|or|nor)\s+)?|\s*/\s*|\s+(?:and/or|and|or|nor)\s+)";
        const string Recipient = @"(?:me|us|them|him|her)\b";
        const string OptionalRecipient = @"(?:\s+" + Recipient + ")?";
        const string MessageNoun = @"(?:texts?(?:[\s-]+messages?)?|e-?mails?|sms|messages?)\b";
        const string SendToRecipient = @"send\s+(?:" + Recipient + @"\s+" + MessageNoun
            + "|" + MessageNoun + @"\s+to\s+" + Recipient + ")";
        const string MessageAction = "(?:" + Channel + "|" + SendToRecipient + ")";
        // At least one message channel is mandatory. Other actions (with an
        // optional recipient) may precede it: "never call me or text me".
        const string Channels = "(?:" + OtherAction + OptionalRecipient + Join + ")*" + MessageAction
            + "(?:" + OptionalRecipient + Join + "(?:" + MessageAction + "|" + OtherAction + "))*";
        const string Intensifier = @"(?:(?:ever|again|please)\s+)*";

        // A completed phone-only refusal can introduce an affirmative message
        // preference: "don't call me, text me instead". Remove only that
        // explicit contrast from this SMS/email matcher, not the rest of the
        // history. A genuine "don't call or text" or an independent refusal
        // elsewhere must still hold. The original text remains available to
        // carrier, phone and all-contact gates.
        const string AlternativeSeparator = @"(?:\s*[,;]\s*|\s+(?:and|but)\s+)";
        const string PositiveChoice = @"(?:(?:please\s+(?:only\s+)?|only\s+)"
            + MessageAction + OptionalRecipient + "|" + MessageAction + OptionalRecipient
            + @"\s+(?:instead|only)\b)";
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"\b(?:don'?t|do\s+not|never)\s+" + Intensifier + @"call\b" + OptionalRecipient
                + AlternativeSeparator + PositiveChoice,
            " ; ",
            Options);

        if (System.Text.RegularExpressions.Regex.IsMatch(
                text,
                @"\b(?:don'?t|do\s+not)\s+" + Intensifier + Channels,
                Options))
        {
            return true;
        }

        // A comma, conjunction, bullet, or reported infinitive can introduce
        // a direct request. Do not treat a narrative subject ("they never")
        // or a reported statement ("said that they never") as an imperative.
        const string ReportedRequest = @"\b(?:asked|requested|told|instructed|warned|advised)\s+(?:(?:us|me|them|you|him|her)\s+)?to\b"
            + @"|\b(?:asked|requested|insisted|demanded)\s+that\s+(?:we|I|you)\b";
        const string UtteranceStart = @"(?:^|[\r\n,;:.!?…""“”'–—]|\b(?:and|but|so)\b\s+"
            + @"|\b(?:inbound(?:\s+(?:sms|email))?|said|replied|texted|wrote|asked|requested|sent|told\s+(?:me|us))\b\s*[:\-]?\s*"
            + "|" + ReportedRequest + ")";
        // A following known visit/voice action or message noun can be a
        // coordinated refusal ("never send me texts or emails"). Do not
        // accept an arbitrary conjunction as a completed refusal: "never
        // text and drive" is safety advice, not a dealership opt-out.
        const string RecipientOrEnd = @"(?:\s+(?:" + Recipient + @"|again\b)|(?=\s*(?:[,;.!?…""“”']|\r?$))|(?=" + Join + "(?:" + OtherAction + "|" + MessageNoun + ")))";
        return System.Text.RegularExpressions.Regex.IsMatch(
            text,
            UtteranceStart + @"\s*(?:[-*•]\s*)?(?:please\s+)?never\s+" + Intensifier
                + Channels + RecipientOrEnd,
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
            @"\b(?:don'?t|do\s+not)\s+(?:(?:ever|again|please)\s+)*contact\b",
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
