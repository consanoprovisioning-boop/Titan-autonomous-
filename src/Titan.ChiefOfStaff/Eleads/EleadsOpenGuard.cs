namespace Titan.ChiefOfStaff.Eleads;

public static class EleadsOpenGuard
{
    public const string LoginUrl = "https://www.eleadcrm.com/evo2/fresh/login.asp";

    public static bool IsCloudLinuxHost => !OperatingSystem.IsWindows();

    public static bool IsEleadsUrl(string? url)
        => !string.IsNullOrWhiteSpace(url)
           && url.Contains("eleadcrm.com", StringComparison.OrdinalIgnoreCase);

    public static string? NavigationTarget(bool isCloudLinux, bool allowNavigate, string? currentUrl)
        => NavigationTarget(isCloudLinux, allowNavigate, new[] { currentUrl });

    public static string? NavigationTarget(bool isCloudLinux, bool allowNavigate, IReadOnlyList<string?> urls)
    {
        if (isCloudLinux || !allowNavigate)
        {
            return null;
        }

        foreach (var url in urls)
        {
            if (IsEleadsUrl(url))
            {
                return null;
            }
        }

        return LoginUrl;
    }

    public static bool IsBlankTab(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        var trimmed = url.Trim();
        if (trimmed.StartsWith("about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!uri.Scheme.Equals("chrome", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return uri.Host.Equals("newtab", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("new-tab-page", StringComparison.OrdinalIgnoreCase);
    }

    public static int? BlankTabToReuse(IReadOnlyList<string?> urls)
    {
        for (var i = 0; i < urls.Count; i++)
        {
            if (IsBlankTab(urls[i]))
            {
                return i;
            }
        }

        return null;
    }

    public static void RefuseCloudOpen(bool isCloudLinux, string? url)
    {
        if (!isCloudLinux)
        {
            return;
        }

        _ = url;
        throw new InvalidOperationException("This cloud Linux host refuses to open Eleads.");
    }
}
