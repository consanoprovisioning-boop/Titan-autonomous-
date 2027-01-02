using Titan.ChiefOfStaff;
using Titan.ChiefOfStaff.Eleads;
using Xunit;

namespace Titan.ChiefOfStaff.Tests;

public class PolicyTests
{
    [Theory]
    [InlineData("28206", true)]
    [InlineData("28546", true)]
    [InlineData("6220", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Rooftop_lock(string? id, bool allowed) => Assert.Equal(allowed, Policy.IsAllowedRooftop(id));

    [Fact]
    public void Tko_text_is_forbidden()
    {
        Assert.True(Policy.IsForbiddenRooftop("The TKO Autogroup (6220)"));
        Assert.True(Policy.IsForbiddenRooftop("6220"));
        Assert.True(Policy.IsForbiddenRooftop("store=6220"));
        Assert.False(Policy.IsForbiddenRooftop("Valdosta Nissan 28206"));
        Assert.False(Policy.IsForbiddenRooftop("Opportunity 162203"));
        Assert.False(Policy.IsForbiddenRooftop("62201"));
    }

    [Fact]
    public void Sms_window_is_9_to_19_et()
    {
        var fridayOpen = new DateTimeOffset(2026, 9, 25, 10, 0, 0, TimeSpan.FromHours(-4));
        var fridayClosed = new DateTimeOffset(2026, 9, 25, 19, 0, 0, TimeSpan.FromHours(-4));
        var sundayInside = new DateTimeOffset(2026, 9, 27, 10, 0, 0, TimeSpan.FromHours(-4));
        var sundayClosed = new DateTimeOffset(2026, 9, 27, 20, 0, 0, TimeSpan.FromHours(-4));
        Assert.True(Policy.SmsOpen(fridayOpen));
        Assert.False(Policy.SmsOpen(fridayClosed));
        Assert.True(Policy.SmsOpen(sundayInside));
        Assert.False(Policy.SmsOpen(sundayClosed));
    }

    [Fact]
    public void Tuesday_appointments_require_customer_request()
    {
        var tue = new DateTimeOffset(2026, 9, 22, 11, 0, 0, TimeSpan.FromHours(-4));
        Assert.False(Policy.AppointmentWindowOpen(tue, customerRequestedTuesday: false));
        Assert.True(Policy.AppointmentWindowOpen(tue, customerRequestedTuesday: true));
    }

    [Fact]
    public void Other_consultant_needs_96h_silence_unless_titan_touched()
    {
        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        Assert.False(Policy.OtherConsultantEligible(now, now.AddHours(-10), titanTouched: false));
        Assert.False(Policy.OtherConsultantEligible(now, null, titanTouched: false));
        Assert.False(Policy.OtherConsultantEligible(now, null, titanTouched: false, leadOpenedAt: now.AddHours(-10)));
        Assert.True(Policy.OtherConsultantEligible(now, null, titanTouched: false, leadOpenedAt: now.AddHours(-97)));
        Assert.True(Policy.OtherConsultantEligible(now, now.AddHours(-97), titanTouched: false));
        Assert.True(Policy.OtherConsultantEligible(now, now.AddHours(-1), titanTouched: true));
    }

    [Fact]
    public void Seventy_two_hour_hold()
    {
        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        Assert.True(Policy.OtherConsultantHeldByRecentContact(now, now.AddHours(-10)));
        Assert.False(Policy.OtherConsultantHeldByRecentContact(now, now.AddHours(-73)));
    }

    [Fact]
    public void Kill_switch_and_install_state()
    {
        var root = Path.Combine(Path.GetTempPath(), "titan-test-" + Guid.NewGuid().ToString("n"));
        var paths = new HostPaths(root);
        var kill = new KillSwitch(paths);
        Assert.False(kill.IsArmed());
        var state = HostStateMachine.AfterInstall(kill);
        Assert.True(kill.IsArmed());
        Assert.Equal(HostState.AwaitingVerify, state);
        Assert.Equal(HostState.BlockedForbiddenRooftop, HostStateMachine.AfterVerify("6220"));
        Assert.Equal(HostState.VerifiedIdle, HostStateMachine.AfterVerify("28206"));
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void Detects_allowed_rooftops_from_page_text()
    {
        Assert.Equal("28206", EleadsSession.DetectRooftop("Valdosta Nissan store 28206", "https://www.eleadcrm.com/"));
        Assert.Equal("28546", EleadsSession.DetectRooftop("Valdosta Mitsubishi", "https://www.eleadcrm.com/"));
        Assert.Equal("28206", EleadsSession.DetectRooftop("desk", "https://www.eleadcrm.com/evo2/fresh/elead.aspx?store=28206"));
        Assert.Null(EleadsSession.DetectRooftop("Opportunity 1282067", "https://www.eleadcrm.com/opportunity/12820699"));
        Assert.Null(EleadsSession.DetectRooftop("pick a store", "https://www.eleadcrm.com/evo2/fresh/login.asp"));
    }

    [Fact]
    public void Host_store_round_trip()
    {
        var root = Path.Combine(Path.GetTempPath(), "titan-db-" + Guid.NewGuid().ToString("n"));
        var paths = new HostPaths(root);
        using (var store = new HostStore(paths))
        {
            store.WriteHeartbeat(new Heartbeat("VerifiedIdle", "28206", "t", null, null, true));
            store.Log("new-leads", "inspect", "ok", "28206");
            var beat = store.ReadHeartbeat();
            Assert.Equal("VerifiedIdle", beat.State);
            Assert.Equal("28206", beat.Rooftop);
        }

        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void Consent_and_copy_gates()
    {
        Assert.NotNull(Consent.BlockReason(null));
        Assert.Contains("consent", Consent.BlockReason("Customer replied STOP") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("CANCEL") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Customer replied CANCEL") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Inbound SMS: QUIT") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Customer texted END") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("REVOKE") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Please remove me") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Inbound SMS: Please remove me") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Remove me from your list") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Take me off your list") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Do not SMS me") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Don't SMS me anymore") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("No more texts") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("optout") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Email opted out") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Customer opted-out of SMS") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Please opt me out") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Inbound SMS: opt me out of texts") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("consent", Consent.BlockReason("Customer is opting out of SMS") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Please don't contact me") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Don\u2019t contact me again") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Funding", Consent.BlockReason("unable to obtain funding") ?? "");
        Assert.Contains("asked off", Consent.BlockReason("Customer said I'm not in market") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Inbound SMS: not in market right now") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("not in the market") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Inbound SMS: leave me alone") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Please leave me alone.") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Inbound SMS: never contact me again") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Please never contact me.") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Customer said never contact me") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Inbound SMS: not interested") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Customer said I'm not interested") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("no longer interested") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("asked off", Consent.BlockReason("Customer lost interest") ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Null(Consent.BlockReason("Called yesterday. Interested in a Sentra."));
        Assert.Null(Consent.BlockReason("Customer is interested in a Titan."));
        Assert.Null(Consent.BlockReason("not interested in the red one, looking at blue"));
        Assert.Null(Consent.BlockReason("Please cancel my appointment"));
        Assert.Null(Consent.BlockReason("I'll come at the end of the month"));
        Assert.Null(Consent.BlockReason("Please remove me from Saturday's appointment"));
        Assert.Null(Consent.BlockReason("Works in marketing and asked about a Sentra."));
        Assert.Null(Consent.BlockReason("Customer opted for the Saturday visit."));
        Assert.Null(Consent.BlockReason("Please opt me into the Saturday visit."));
        Assert.Null(Consent.BlockReason("Please leave the trade alone until I decide."));
        Assert.Null(Consent.BlockReason("I never contacted the co-buyer. Interested in a Sentra."));
        Assert.Null(Consent.BlockReason("Please contact me, I never got the last email."));

        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        var cancelReply = new OrganizerRow(
            "Pat",
            "Bordine, Glenn",
            WorkQueue.NewLeads,
            null,
            null,
            false,
            "Inbound SMS: CANCEL");
        Assert.Contains("consent", WorkOrder.HoldReason(cancelReply, now) ?? "", StringComparison.OrdinalIgnoreCase);
        var optedOut = new OrganizerRow(
            "Pat",
            "Bordine, Glenn",
            WorkQueue.NewLeads,
            null,
            null,
            false,
            "Inbound SMS: Please remove me");
        Assert.Contains(
            "consent",
            WorkOrder.HoldReason(optedOut, now) ?? "",
            StringComparison.OrdinalIgnoreCase);
        var notInMarket = new OrganizerRow(
            "Pat",
            "Bordine, Glenn",
            WorkQueue.NewLeads,
            null,
            null,
            false,
            "Inbound SMS: I'm not in market");
        Assert.Contains(
            "asked off",
            WorkOrder.HoldReason(notInMarket, now) ?? "",
            StringComparison.OrdinalIgnoreCase);
        var crmOptedOut = new OrganizerRow(
            "Pat",
            "Bordine, Glenn",
            WorkQueue.NewLeads,
            null,
            null,
            false,
            "Email opted out");
        Assert.Contains(
            "consent",
            WorkOrder.HoldReason(crmOptedOut, now) ?? "",
            StringComparison.OrdinalIgnoreCase);
        var optMeOut = new OrganizerRow(
            "Pat",
            "Bordine, Glenn",
            WorkQueue.NewLeads,
            null,
            null,
            false,
            "Inbound SMS: Please opt me out");
        Assert.Contains(
            "consent",
            WorkOrder.HoldReason(optMeOut, now) ?? "",
            StringComparison.OrdinalIgnoreCase);
        var askedOff = new OrganizerRow(
            "Pat",
            "Bordine, Glenn",
            WorkQueue.NewLeads,
            null,
            null,
            false,
            "Inbound SMS: leave me alone");
        Assert.Contains(
            "asked off",
            WorkOrder.HoldReason(askedOff, now) ?? "",
            StringComparison.OrdinalIgnoreCase);
        var neverContact = new OrganizerRow(
            "Pat",
            "Bordine, Glenn",
            WorkQueue.NewLeads,
            null,
            null,
            false,
            "Inbound SMS: never contact me again");
        Assert.Contains(
            "asked off",
            WorkOrder.HoldReason(neverContact, now) ?? "",
            StringComparison.OrdinalIgnoreCase);
        var notInterested = new OrganizerRow(
            "Pat",
            "Bordine, Glenn",
            WorkQueue.NewLeads,
            null,
            null,
            false,
            "Inbound SMS: not interested");
        Assert.Contains(
            "asked off",
            WorkOrder.HoldReason(notInterested, now) ?? "",
            StringComparison.OrdinalIgnoreCase);
        Assert.True(Consent.PromisesForbiddenTerms("I can get you $299/mo at 1.9 APR"));
        Assert.False(Consent.PromisesForbiddenTerms("Come see us for all possible qualifying incentives, rebates, and special manufacturer APR programs. Wednesday at 10?"));
    }

    [Fact]
    public void Work_order_holds_other_consultants()
    {
        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        var other = new OrganizerRow("Pat", "Smith, Pat", WorkQueue.NewLeads, now.AddHours(-2), now.AddHours(-3), false, "note yesterday", ProfileHistoryVerified: true);
        Assert.Contains("72h", WorkOrder.HoldReason(other, now) ?? "");
        var glenn = new OrganizerRow("Pat", "Bordine, Glenn", WorkQueue.NewLeads, now.AddHours(-2), now, false, "note yesterday", ProfileHistoryVerified: true);
        Assert.Null(WorkOrder.HoldReason(glenn, now));
        Assert.True(WorkOrder.IsGlennAssigned("Bordine, Glenn"));
        Assert.True(WorkOrder.IsGlennAssigned("Glenn Bordine"));
        Assert.True(WorkOrder.IsGlennAssigned("  BORDINE, GLENN  "));
        Assert.False(WorkOrder.IsGlennAssigned(null));
        Assert.False(WorkOrder.IsGlennAssigned("Glenn Adams"));
        Assert.False(WorkOrder.IsGlennAssigned("Smith, Pat"));
        Assert.False(WorkOrder.IsGlennAssigned("Smith, Pat; note: Glenn Bordine"));
        Assert.False(WorkOrder.IsGlennAssigned("Glenn Bordine Jr"));
        Assert.False(WorkOrder.IsGlennAssigned("Bordine, Glenn and Smith, Pat"));
    }

    [Theory]
    [InlineData("Internet new lead Glenn Adams assigned Smith, Pat looking at Sentra")]
    [InlineData("Internet new lead Glenn Bordine assigned Smith, Pat")]
    [InlineData("Internet new lead Pat Lee assigned Smith, Pat; note: Bordine, Glenn")]
    [InlineData("Internet new lead Pat Lee assigned Smith, Pat interested in Titan SV")]
    [InlineData("Internet new lead Riley Fox assigned Smith, Pat via system")]
    [InlineData("Internet new lead Riley Fox assigned Smith, Pat SMS text completed via system")]
    [InlineData("Internet new lead Jane Doe assigned Bordine, Glenn interested in Sentra")]
    public void Organizer_text_is_not_assignment_or_completed_activity_evidence(string line)
    {
        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        var row = Assert.Single(WorkTick.ParseVisibleRows(line, WorkQueue.NewLeads));
        Assert.False(WorkOrder.IsGlennAssigned(row.AssignedTo));
        Assert.False(row.TitanTouched);
        Assert.False(row.ProfileHistoryVerified);
        Assert.Contains("Manual verification required", WorkOrder.HoldReason(row, now) ?? "");
    }

    [Fact]
    public void Only_verified_profile_can_supply_assignment_or_titan_activity()
    {
        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        var row = new OrganizerRow("fixture", "Bordine, Glenn", WorkQueue.NewLeads,
            null, null, true, "Note: SMS text completed via system.");
        Assert.Contains("Manual verification required", WorkOrder.HoldReason(row, now) ?? "");
        Assert.Null(WorkOrder.HoldReason(row with { ProfileHistoryVerified = true }, now));

        var other = row with { AssignedTo = "Smith, Pat", TitanTouched = false, ProfileHistoryVerified = true };
        Assert.Contains("96h", WorkOrder.HoldReason(other, now) ?? "");
        Assert.Contains("72h", WorkOrder.HoldReason(other with { LastContact = now.AddHours(-2), TitanTouched = true }, now) ?? "");
        Assert.Null(WorkOrder.HoldReason(other with { LastContact = now.AddHours(-97) }, now));
        Assert.Null(WorkOrder.HoldReason(other with { TitanTouched = true }, now));
        Assert.Contains("consent", WorkOrder.HoldReason(row with { ProfileHistoryVerified = true, HistoryText = "Never email me." }, now) ?? "");
    }

    [Theory]
    [InlineData("Don't call me, text me instead. Never email me.")]
    [InlineData("STOP. Don't call me, text me instead.")]
    [InlineData("Don't call me, please text me, but never email me.")]
    [InlineData("Never call or text me; email me instead.")]
    [InlineData("Thanks, never text me.")]
    [InlineData("I appreciate it but never email me again.")]
    [InlineData("Customer asked us to never email me.")]
    [InlineData("Customer asked us to never text them.")]
    [InlineData("Customer requested that we never email them.")]
    [InlineData("Customer told me to never message her.")]
    [InlineData("- Never text me.")]
    [InlineData("• Never email me.")]
    [InlineData("Thanks—never email me.")]
    [InlineData("Never\u00a0text me.")]
    [InlineData("Please don't\u00a0ever\u00a0email me.")]
    [InlineData("Never\nemail me.")]
    [InlineData("Do\t not\u00a0text me.")]
    [InlineData("Never text; thanks.")]
    [InlineData("Never text or visit me.")]
    [InlineData("Never email and stop by my house.")]
    [InlineData("Never call, visit, or text me.")]
    [InlineData("Never call me or text me.")]
    [InlineData("Don't call me or text me.")]
    [InlineData("Never call me, visit me, or email me.")]
    [InlineData("Never call me or send me text messages.")]
    [InlineData("Never call nor email me.")]
    [InlineData("Never text message me.")]
    [InlineData("Never text-message me.")]
    [InlineData("Never send me text messages.")]
    [InlineData("Never send text messages to me.")]
    [InlineData("Please don't ever send text messages to me.")]
    [InlineData("Never text me")]
    [InlineData("Never text or email me")]
    [InlineData("never email or text me")]
    [InlineData("Never text, email, or call me")]
    [InlineData("Never call or text me")]
    [InlineData("Don't call or text me")]
    [InlineData("Never call, text, or email me")]
    [InlineData("Don't call, text, or email me")]
    [InlineData("please don't call or text")]
    [InlineData("Inbound SMS: never call or text me")]
    [InlineData("Customer said don't call or text me")]
    [InlineData("never text, thanks")]
    [InlineData("never text and email me")]
    [InlineData("never ever text me")]
    [InlineData("Never email and text me")]
    [InlineData("Never text, email, or SMS me")]
    [InlineData("Never text/email me")]
    [InlineData("Customer said: never text or email me again.")]
    [InlineData("Inbound SMS: Please never email me.")]
    [InlineData("Inbound SMS - never email me")]
    [InlineData("Customer said 'never email me'")]
    [InlineData("Never ever text me.")]
    [InlineData("Don't ever email me")]
    [InlineData("Do not ever text me")]
    [InlineData("don't EVER text me again")]
    [InlineData("please do not text or email me")]
    [InlineData("Don’t email or text me")]
    [InlineData("Please don't ever email me")]
    [InlineData("Please don’t ever text me")]
    [InlineData("Do not ever send me emails")]
    [InlineData("Do not ever SMS me")]
    [InlineData("Never send me texts or emails")]
    [InlineData("Customer said never email me")]
    [InlineData("Never SMS me")]
    [InlineData("Never message me")]
    [InlineData("Don't text me anymore")]
    [InlineData("Don’t email me")]
    [InlineData("Do not email")]
    [InlineData("STOP")]
    [InlineData("Customer replied STOP")]
    [InlineData("Customer replied STOP by text")]
    [InlineData("STOP by SMS")]
    [InlineData("Please stop texting me")]
    [InlineData("STOPALL")]
    [InlineData("DNT")]
    public void Explicit_channel_refusal_blocks_verified_profile(string history)
    {
        Assert.Contains("consent", Consent.BlockReason(history) ?? "", StringComparison.OrdinalIgnoreCase);
        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        var row = new OrganizerRow("fixture", "Bordine, Glenn", WorkQueue.NewLeads,
            null, null, true, history, ProfileHistoryVerified: true);
        Assert.Contains("consent", WorkOrder.HoldReason(row, now) ?? "");
    }

    [Fact]
    public void Formal_phone_refusal_with_text_preference_keeps_phone_hold()
    {
        var history = "Do not call me, text me instead.";
        Assert.Contains("Do-not-call", Consent.BlockReason(history) ?? "");
    }

    [Theory]
    [InlineData("don't contact me")]
    [InlineData("Please don’t ever contact me")]
    public void Explicit_contact_refusal_holds_verified_profile(string history)
    {
        Assert.Contains("asked off", Consent.BlockReason(history) ?? "", StringComparison.OrdinalIgnoreCase);
        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        var row = new OrganizerRow("fixture", "Bordine, Glenn", WorkQueue.NewLeads,
            null, null, true, history, ProfileHistoryVerified: true);
        Assert.Contains("asked off", WorkOrder.HoldReason(row, now) ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Don't call me, text me instead.")]
    [InlineData("Don't call, email me instead.")]
    [InlineData("Don't call me and text me instead.")]
    [InlineData("Never call me, please text me.")]
    [InlineData("Don't call me, only email me.")]
    [InlineData("Don't call me, text me only.")]
    [InlineData("Don't call me, please text me about the Sentra.")]
    [InlineData("Never text and drive.")]
    [InlineData("Never text and drive. Customer wants a Sentra.")]
    [InlineData("Never email and drive.")]
    [InlineData("I never text message customers.")]
    [InlineData("They never text message me.")]
    [InlineData("Customer said that they never text me.")]
    [InlineData("We spoke, but he never emails me back.")]
    [InlineData("Never call or visit me.")]
    [InlineData("Never call me but email me.")]
    [InlineData("Don't call me; email me instead.")]
    [InlineData("Don't call or stop by.")]
    [InlineData("I will stop by tomorrow.")]
    [InlineData("He never texts me")]
    [InlineData("She never emails me")]
    [InlineData("Customer never texts me back")]
    [InlineData("She never emails me back")]
    [InlineData("They never text me")]
    [InlineData("Customer said he never texts me")]
    [InlineData("Customer said they never email me")]
    [InlineData("I never texted the co-buyer")]
    [InlineData("I never got the last email")]
    [InlineData("Customer didnt answer")]
    [InlineData("Customer couldnt attend")]
    [InlineData("don't call me")]
    [InlineData("never call me")]
    public void Ordinary_non_refusal_does_not_block_consent(string history)
    {
        Assert.Null(Consent.BlockReason(history));
        var now = new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.FromHours(-4));
        var row = new OrganizerRow("fixture", "Bordine, Glenn", WorkQueue.NewLeads,
            null, null, false, history, ProfileHistoryVerified: true);
        Assert.Null(WorkOrder.HoldReason(row, now));
    }

}
