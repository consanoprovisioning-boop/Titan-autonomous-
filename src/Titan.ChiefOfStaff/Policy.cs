namespace Titan.ChiefOfStaff;

public static class Policy
{
    public const string Identity = "Bordine, Glenn";
    public const string NissanId = "28206";
    public const string MitsubishiId = "28546";
    public const string ForbiddenTkoId = "6220";

    public const int OwnershipScreenDays = 180;
    public static readonly int? OwnershipScreenMonths = null;

    public static readonly string[] AllowedRooftops = [NissanId, MitsubishiId];

    public static bool IsAllowedRooftop(string? rooftopId)
    {
        if (string.IsNullOrWhiteSpace(rooftopId))
        {
            return false;
        }

        var id = rooftopId.Trim();
        if (id == ForbiddenTkoId)
        {
            return false;
        }

        return AllowedRooftops.Contains(id);
    }

    public static bool IsForbiddenRooftop(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return text.Contains("TKO Autogroup", StringComparison.OrdinalIgnoreCase)
            || ContainsBoundedId(text, ForbiddenTkoId);
    }

    public static bool ContainsBoundedId(string? text, string id)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(id))
        {
            return false;
        }

        var start = 0;
        while (start <= text.Length - id.Length)
        {
            var found = text.IndexOf(id, start, StringComparison.Ordinal);
            if (found < 0)
            {
                return false;
            }

            var beforeIsDigit = found > 0 && text[found - 1] is >= '0' and <= '9';
            var after = found + id.Length;
            var afterIsDigit = after < text.Length && text[after] is >= '0' and <= '9';
            if (!beforeIsDigit && !afterIsDigit)
            {
                return true;
            }

            start = found + 1;
        }

        return false;
    }

    public static bool SmsOpen(DateTimeOffset nowEt)
    {
        var tod = nowEt.TimeOfDay;
        return tod >= TimeSpan.FromHours(9) && tod < TimeSpan.FromHours(19);
    }

    public static bool SmsOpenEastern(DateTimeOffset instant)
    {
        var local = TimeZoneInfo.ConvertTime(instant, EasternClock.Zone());
        return SmsOpen(local);
    }

    public static bool PassesOwnershipScreen(
        DateTimeOffset now,
        DateTimeOffset? purchasedAt,
        bool recentInquiry,
        int? modelYear)
    {
        _ = modelYear;
        if (recentInquiry)
        {
            return true;
        }

        if (purchasedAt is null)
        {
            return false;
        }

        return now - purchasedAt.Value <= TimeSpan.FromDays(OwnershipScreenDays);
    }

    public static string? OwnershipBlock(
        DateTimeOffset now,
        DateTimeOffset? purchasedAt,
        bool recentInquiry,
        int? modelYear)
    {
        if (recentInquiry)
        {
            return null;
        }

        if (purchasedAt is null)
        {
            return modelYear is null
                ? null
                : "Model year never proves ownership duration.";
        }

        if (!PassesOwnershipScreen(now, purchasedAt, recentInquiry: false, modelYear))
        {
            return "Outside the 180-day ownership screen.";
        }

        return null;
    }

    public static bool HasCustomerDayAndTime(string? correspondence)
    {
        if (string.IsNullOrWhiteSpace(correspondence))
        {
            return false;
        }

        return HasDayInCorrespondence(correspondence)
               && HasClockTime(correspondence);
    }

    private static bool HasClockTime(string text)
    {
        foreach (System.Text.RegularExpressions.Match match in ClockTimeInCorrespondence.Matches(text))
        {
            if (!IsLookAtVehicleCount(text, match))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// "look at 1" and "looking at 2 Titans" count vehicles. They are not a clock hour.
    /// A real time still counts: "look at 2 pm" and "look at 10:30".
    /// </summary>
    private static bool IsLookAtVehicleCount(string text, System.Text.RegularExpressions.Match match)
    {
        if (!match.Value.StartsWith("at", StringComparison.OrdinalIgnoreCase)
            || match.Value.Contains(':')
            || FollowedByMeridiem(text, match.Index + match.Length))
        {
            return false;
        }

        var word = PreviousWord(text, match.Index);
        return word.Equals("look", StringComparison.OrdinalIgnoreCase)
            || word.Equals("looks", StringComparison.OrdinalIgnoreCase)
            || word.Equals("looked", StringComparison.OrdinalIgnoreCase)
            || word.Equals("looking", StringComparison.OrdinalIgnoreCase);
    }

    private static bool FollowedByMeridiem(string text, int index)
    {
        while (index < text.Length && char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        if (index >= text.Length)
        {
            return false;
        }

        return Meridiem.IsMatch(text[index..]);
    }

    private static string PreviousWord(string text, int index)
    {
        var i = index - 1;
        while (i >= 0 && char.IsWhiteSpace(text[i]))
        {
            i--;
        }

        var end = i;
        while (i >= 0 && char.IsLetter(text[i]))
        {
            i--;
        }

        return end < 0 ? "" : text.Substring(i + 1, end - i);
    }

    private static bool HasDayInCorrespondence(string correspondence)
    {
        if (DayInCorrespondence.IsMatch(correspondence))
        {
            return true;
        }

        foreach (System.Text.RegularExpressions.Match match in SlashDateInCorrespondence.Matches(correspondence))
        {
            if (IsCalendarSlashDate(match.Value))
            {
                return true;
            }
        }

        return false;
    }

    // 24/7 and 13/40 are not visit dates. A slash pair counts only as month/day.
    private static bool IsCalendarSlashDate(string value)
    {
        var parts = value.Split('/');
        if (parts.Length < 2
            || !int.TryParse(parts[0], out var month)
            || !int.TryParse(parts[1], out var day))
        {
            return false;
        }

        return month is >= 1 and <= 12 && day is >= 1 and <= 31;
    }

    public static string? AppointmentSetBlock(string? correspondence)
    {
        if (!HasCustomerDayAndTime(correspondence))
        {
            return "Appointment Set requires a customer day and time in correspondence.";
        }

        return null;
    }

    private static readonly System.Text.RegularExpressions.Regex DayInCorrespondence = new(
        @"\b(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|mon|tue|tues|wed|thu|thur|thurs|fri|sat|sun)\b|\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\s+\d{1,2}\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex SlashDateInCorrespondence = new(
        @"\b\d{1,2}/\d{1,2}(?:/\d{2,4})?\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // A bare "at 10" is a clock. "at 10,000" / "at 10 miles" continue a mileage figure,
    // and "at 2.9" is a rate. A comma then a word ("at 10, I'll be there") stays a time.
    private static readonly System.Text.RegularExpressions.Regex ClockTimeInCorrespondence = new(
        @"\b(?:[01]?\d|2[0-3]):[0-5]\d\b|\b(?:1[0-2]|0?[1-9])(?::[0-5]\d)?\s*(?:a\.?m\.?|p\.?m\.?)\b|\bat\s+(?:1[0-2]|0?[1-9])(?::[0-5]\d)?\b(?!,\d)(?!\.(?![0-5]\d\b)\d)(?!\s*miles?\b)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex Meridiem = new(
        @"^(?:a\.?m\.?|p\.?m\.?)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static bool AppointmentWindowOpen(DateTimeOffset candidateEt, bool customerRequestedTuesday)
    {
        var day = candidateEt.DayOfWeek;
        var tod = candidateEt.TimeOfDay;
        var start = TimeSpan.FromHours(9);
        var weekdayEnd = new TimeSpan(18, 30, 0);
        var saturdayEnd = new TimeSpan(17, 30, 0);

        return day switch
        {
            DayOfWeek.Sunday => false,
            DayOfWeek.Tuesday => customerRequestedTuesday && tod >= start && tod <= weekdayEnd,
            DayOfWeek.Saturday => tod >= start && tod <= saturdayEnd,
            _ => tod >= start && tod <= weekdayEnd
        };
    }

    public static bool OtherConsultantEligible(
        DateTimeOffset now,
        DateTimeOffset? lastContactByAnyone,
        bool titanTouched,
        DateTimeOffset? leadOpenedAt = null)
    {
        if (titanTouched)
        {
            return true;
        }

        if (OtherConsultantHeldByRecentContact(now, lastContactByAnyone))
        {
            return false;
        }

        if (lastContactByAnyone is null)
        {
            return leadOpenedAt is not null && now - leadOpenedAt.Value >= TimeSpan.FromHours(96);
        }

        return now - lastContactByAnyone.Value >= TimeSpan.FromHours(96);
    }

    public static bool OtherConsultantHeldByRecentContact(DateTimeOffset now, DateTimeOffset? lastQualifyingContact)
    {
        if (lastQualifyingContact is null)
        {
            return false;
        }

        return now - lastQualifyingContact.Value < TimeSpan.FromHours(72);
    }
}
