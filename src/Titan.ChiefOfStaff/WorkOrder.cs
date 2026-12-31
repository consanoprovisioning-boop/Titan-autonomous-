namespace Titan.ChiefOfStaff;

public enum WorkQueue
{
    NewLeads,
    Planner,
    Overdue,
    Database
}

public sealed record OrganizerRow(
    string CustomerKey,
    string AssignedTo,
    WorkQueue Queue,
    DateTimeOffset? LastContact,
    DateTimeOffset? OpenedAt,
    bool TitanTouched,
    string HistoryText,
    DateTimeOffset? PurchasedAt = null,
    bool RecentInquiry = false,
    int? ModelYear = null,
    bool ProfileHistoryVerified = false);

public static class WorkOrder
{
    public static IReadOnlyList<WorkQueue> MandatoryOrder { get; } =
    [
        WorkQueue.NewLeads,
        WorkQueue.Planner,
        WorkQueue.Overdue,
        WorkQueue.Database
    ];

    // Accept only the assigned-consultant field from a verified profile.
    // A name mentioned in customer text, notes, or a combined cell is not assignment.
    public static bool IsGlennAssigned(string? assignedTo)
        => string.Equals(assignedTo?.Trim(), "Bordine, Glenn", StringComparison.OrdinalIgnoreCase)
           || string.Equals(assignedTo?.Trim(), "Glenn Bordine", StringComparison.OrdinalIgnoreCase);

    public static string? HoldReason(OrganizerRow row, DateTimeOffset nowEt)
    {
        var consent = Consent.BlockReason(row.HistoryText);
        if (consent is not null)
        {
            return consent;
        }

        var ownership = Policy.OwnershipBlock(nowEt, row.PurchasedAt, row.RecentInquiry, row.ModelYear);
        if (ownership is not null)
        {
            return ownership;
        }

        if (!row.ProfileHistoryVerified)
        {
            return "Manual verification required — complete customer profile and activity history not verified.";
        }

        if (IsGlennAssigned(row.AssignedTo))
        {
            return null;
        }

        if (Policy.OtherConsultantHeldByRecentContact(nowEt, row.LastContact))
        {
            return "72h hold — another consultant already has qualifying contact.";
        }

        if (!Policy.OtherConsultantEligible(nowEt, row.LastContact, row.TitanTouched, row.OpenedAt))
        {
            return "96h silence not proven for another consultant / unassigned lead.";
        }

        return null;
    }
}
