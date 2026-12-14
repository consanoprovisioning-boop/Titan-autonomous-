using Microsoft.Playwright;

namespace Titan.ChiefOfStaff.Eleads;

public sealed class EleadsSession : IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private readonly List<IPage> _pages = new();
    private IPage? _page;

    public IPage? Page => _page;
    public string? DetectedRooftop { get; private set; }
    public string? IdentityHint { get; private set; }
    public bool LoggedIn { get; private set; }
    public bool IdentityConfirmed { get; private set; }

    public async Task<string> AttachAsync(HostPaths paths, bool allowNavigate, bool startChromeIfNeeded)
    {
        EleadsOpenGuard.RefuseCloudOpen(EleadsOpenGuard.IsCloudLinuxHost, EleadsOpenGuard.LoginUrl);

        if (!await ChromeAttach.CdpReadyAsync())
        {
            if (!startChromeIfNeeded)
            {
                throw new InvalidOperationException("Chrome port 9222 is not running. Run CHECKIN.cmd first and leave that Chrome window open.");
            }

            await ChromeAttach.EnsureCdpAsync(paths);
        }

        var attached = await ChromeAttach.ConnectAsync();
        _playwright = attached.Playwright;
        _browser = attached.Browser;
        _pages.Clear();
        _pages.AddRange(attached.Pages);

        var snapshots = new List<PageSnapshot>(_pages.Count);
        foreach (var page in _pages)
        {
            snapshots.Add(await ChromeAttach.CaptureAsync(page));
        }

        await ChromeAttach.AppendUnmatchedTargetsAsync(snapshots, attached.Targets);
        var urls = SnapshotUrls(snapshots, attached.Targets);
        var target = EleadsOpenGuard.NavigationTarget(EleadsOpenGuard.IsCloudLinuxHost, allowNavigate, urls);
        if (target is not null)
        {
            if (_pages.Count == 0)
            {
                throw new InvalidOperationException("Chrome CDP has no page to open.");
            }

            var pageUrls = new string?[_pages.Count];
            for (var i = 0; i < _pages.Count; i++)
            {
                pageUrls[i] = _pages[i].Url;
            }

            // A real tab (mail, a loan app, another CRM) must stay put. CHECKIN
            // only replaces a blank tab, and otherwise opens the login in a new tab.
            var blank = EleadsOpenGuard.BlankTabToReuse(pageUrls);
            IPage loginPage;
            int snapshotIndex;
            if (blank is int reuse)
            {
                loginPage = _pages[reuse];
                snapshotIndex = reuse;
            }
            else
            {
                loginPage = await _pages[0].Context.NewPageAsync();
                snapshotIndex = _pages.Count;
                _pages.Add(loginPage);
                snapshots.Insert(snapshotIndex, new PageSnapshot(
                    loginPage.Url,
                    [new FrameSnapshot(loginPage.Url, "")]));
            }

            await loginPage.GotoAsync(target, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 45000
            });
            snapshots[snapshotIndex] = await ChromeAttach.CaptureAsync(loginPage);
        }

        Apply(EleadsInspection.Choose(snapshots));
        return Describe();
    }

    public async Task InspectAsync()
    {
        var snapshots = new List<PageSnapshot>(_pages.Count);
        foreach (var page in _pages)
        {
            snapshots.Add(await ChromeAttach.CaptureAsync(page));
        }

        var targets = await CdpPageCatalog.ListAsync();
        await ChromeAttach.AppendUnmatchedTargetsAsync(snapshots, targets);
        if (snapshots.Count == 0)
        {
            LoggedIn = false;
            DetectedRooftop = null;
            IdentityHint = null;
            IdentityConfirmed = false;
            _page = null;
            return;
        }

        Apply(EleadsInspection.Choose(snapshots));
    }

    public static string? DetectRooftop(string text, string url)
    {
        foreach (var id in Policy.AllowedRooftops)
        {
            if (Policy.ContainsBoundedId(text, id) || Policy.ContainsBoundedId(url, id))
            {
                return id;
            }
        }

        if (text.Contains("Valdosta Nissan", StringComparison.OrdinalIgnoreCase))
        {
            return Policy.NissanId;
        }

        if (text.Contains("Valdosta Mitsubishi", StringComparison.OrdinalIgnoreCase))
        {
            return Policy.MitsubishiId;
        }

        return null;
    }

    public static bool IsEleadsUrl(string? url) => EleadsOpenGuard.IsEleadsUrl(url);

    public string Describe()
    {
        var verdict = new EleadsVerdict(
            LoggedIn,
            DetectedRooftop,
            IdentityHint,
            IdentityConfirmed,
            false,
            DetectedRooftop == Policy.ForbiddenTkoId,
            _page?.Url,
            -1);
        return EleadsInspection.Describe(verdict);
    }

    public ValueTask DisposeAsync()
    {
        // Drop the CDP client. Do not close the Chrome window Glenn left open.
        _page = null;
        _pages.Clear();
        _browser = null;
        _playwright?.Dispose();
        _playwright = null;
        return ValueTask.CompletedTask;
    }

    private void Apply(EleadsVerdict verdict)
    {
        DetectedRooftop = verdict.DetectedRooftop;
        IdentityHint = verdict.IdentityHint;
        IdentityConfirmed = verdict.IdentityConfirmed;
        LoggedIn = verdict.LoggedIn;
        if (verdict.PageIndex >= 0 && verdict.PageIndex < _pages.Count)
        {
            _page = _pages[verdict.PageIndex];
            return;
        }

        _page = null;
        if (verdict.PageUrl is null)
        {
            return;
        }

        foreach (var page in _pages)
        {
            if (EleadsInspection.SameUrl(page.Url, verdict.PageUrl))
            {
                _page = page;
                return;
            }
        }
    }

    private static List<string?> SnapshotUrls(IReadOnlyList<PageSnapshot> snapshots, IReadOnlyList<CdpPageTarget> targets)
    {
        var urls = new List<string?>();
        foreach (var snapshot in snapshots)
        {
            urls.Add(snapshot.Url);
            foreach (var frame in snapshot.Frames)
            {
                urls.Add(frame.Url);
            }
        }

        foreach (var target in targets)
        {
            urls.Add(target.Url);
        }

        return urls;
    }
}
