using System.Diagnostics;
using System.IO;
using ManiSkyAI.Core.Models;

namespace ManiSkyAI.Automation;

public sealed class BrowserAutomationService
{
    public ActionResult OpenUrl(string url, string preferredBrowser = "chrome")
    {
        try
        {
            var clean = (url ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(clean))
                return ActionResult.Fail("Empty URL.");
            if (!clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                clean = $"https://{clean}";
            }

            var browserExe = FindBrowserExe(preferredBrowser);
            if (browserExe is not null)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = browserExe,
                    Arguments = $"\"{clean}\"",
                    UseShellExecute = true
                });
                return ActionResult.Ok($"Opened {clean} in {Path.GetFileNameWithoutExtension(browserExe)}.");
            }

            Process.Start(new ProcessStartInfo { FileName = clean, UseShellExecute = true });
            return ActionResult.Ok($"Opened {clean} in default browser.");
        }
        catch (Exception ex)
        {
            return ActionResult.Fail($"Browser open failed: {ex.Message}");
        }
    }

    public ActionResult GoogleSearch(string query, string preferredBrowser = "chrome")
    {
        var q = (query ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(q))
            return ActionResult.Fail("Empty search query.");
        var url = $"https://www.google.com/search?q={Uri.EscapeDataString(q)}";
        return OpenUrl(url, preferredBrowser);
    }

    public static string? FindBrowserExe(string preferred)
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        var chromeCandidates = new[]
        {
            Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(local, @"Google\Chrome\Application\chrome.exe")
        };
        var edgeCandidates = new[]
        {
            Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe")
        };

        var order = preferred.Contains("edge", StringComparison.OrdinalIgnoreCase)
            ? edgeCandidates.Concat(chromeCandidates)
            : chromeCandidates.Concat(edgeCandidates);

        return order.FirstOrDefault(File.Exists);
    }
}
