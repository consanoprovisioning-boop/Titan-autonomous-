using Microsoft.Playwright;

namespace Titan.ChiefOfStaff.Eleads;

public sealed record TickResult(string Message, bool Blocked);

public sealed class WorkTick
{
    public async Task<TickResult> RunAsync(IPage page, HostStore store, string rooftop, DateTimeOffset nowEt)
    {
        if (Policy.IsForbiddenRooftop(rooftop) || !Policy.IsAllowedRooftop(rooftop))
        {
            store.Log("guard", "rooftop", "blocked", rooftop);
            return new TickResult("Blocked: rooftop not 28206/28546.", true);
        }

        await page.BringToFrontAsync();
        var body = await SafeBodyAsync(page);
        if (Policy.IsForbiddenRooftop(body))
        {
            store.Log("guard", "tko", "blocked", rooftop);
            return new TickResult("Blocked: TKO Autogroup detected.", true);
        }

        var organizer = await EnsureOrganizerAsync(page);
        if (organizer is null)
        {
            store.Log("organizer", "open", "not visible", rooftop);
            return new TickResult("Daily Organizer is not visible. In Eleads set status Open and contact type All, then tick again. No send was made.", false);
        }

        var smsOpen = Policy.SmsOpen(nowEt);
        var seen = 0;
        var held = 0;
        foreach (var queue in WorkOrder.MandatoryOrder)
        {
            store.WriteHeartbeat(store.ReadHeartbeat() with { State = "Tick" + queue });
            var rows = ParseVisibleRows(organizer, queue);
            foreach (var row in rows)
            {
                seen++;
                var hold = WorkOrder.HoldReason(row, nowEt)
                    ?? "Complete customer profile and activity history required before qualification.";
                held++;
                store.Log(queue.ToString(), "hold", hold, rooftop, row.CustomerKey);
            }
        }

        return new TickResult($"Tick {rooftop}: {seen} visible rows, {held} require profile review or are held. Organizer text is not proof of eligibility. No send was made. SMS {(smsOpen ? "open" : "closed")}.", false);
    }

    // A flattened organizer row is a discovery hint, not profile evidence.
    // Even a verbatim completion-note phrase can be customer-entered text.
    // Only the full CRM profile and its attributed activity history may establish
    // assignment, contact timestamps, or prior Titan activity.
    public static IReadOnlyList<OrganizerRow> ParseVisibleRows(string organizerText, WorkQueue queue)
    {
        var rows = new List<OrganizerRow>();
        foreach (var raw in organizerText.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!LineLooksLikeRow(raw, queue))
            {
                continue;
            }

            rows.Add(new OrganizerRow(
                CustomerKey: raw,
                AssignedTo: string.Empty,
                Queue: queue,
                LastContact: null,
                OpenedAt: null,
                TitanTouched: false,
                HistoryText: raw,
                ProfileHistoryVerified: false));
        }

        return rows;
    }

    private static bool LineLooksLikeRow(string line, WorkQueue queue)
    {
        if (line.Length < 8 || Policy.IsForbiddenRooftop(line))
        {
            return false;
        }

        return queue switch
        {
            WorkQueue.NewLeads => Contains(line, "new lead", "internet", "fresh"),
            WorkQueue.Planner => Contains(line, "planner", "scheduled", "appointment"),
            WorkQueue.Overdue => Contains(line, "overdue", "past due"),
            WorkQueue.Database => Contains(line, "equity", "abandon", "database", "in-market", "upgrade"),
            _ => false
        };
    }

    private static async Task<string?> EnsureOrganizerAsync(IPage page)
    {
        var body = await SafeBodyAsync(page);
        if (LooksLikeOrganizer(body))
        {
            return body;
        }

        var locator = page.GetByText("Daily Organizer", new PageGetByTextOptions { Exact = false });
        if (await locator.CountAsync() > 0)
        {
            await locator.First.ClickAsync();
            await page.WaitForTimeoutAsync(800);
            body = await SafeBodyAsync(page);
        }

        return LooksLikeOrganizer(body) ? body : null;
    }

    private static bool LooksLikeOrganizer(string body)
        => Contains(body, "daily organizer")
           || Contains(body, "organizer") && Contains(body, "open");

    private static async Task<string> SafeBodyAsync(IPage page)
    {
        try
        {
            return await page.InnerTextAsync("body");
        }
        catch (PlaywrightException)
        {
            return page.Url;
        }
    }

    private static bool Contains(string text, params string[] needles)
        => needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));
}
