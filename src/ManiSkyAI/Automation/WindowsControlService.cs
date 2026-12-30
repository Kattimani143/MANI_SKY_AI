using System.Diagnostics;
using System.IO;
using ManiSkyAI.Core.Interfaces;
using ManiSkyAI.Core.Models;
using ManiSkyAI.Core.Services;

namespace ManiSkyAI.Automation;

public sealed class WindowsControlService : IWindowsController
{
    private readonly FileService _files = new();
    private readonly BrowserAutomationService _browser = new();

    private static readonly Dictionary<string, string> AppAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["notepad"] = "notepad.exe",
        ["calc"] = "calc.exe",
        ["calculator"] = "calc.exe",
        ["mspaint"] = "mspaint.exe",
        ["paint"] = "mspaint.exe",
        ["explorer"] = "explorer.exe",
        ["files"] = "explorer.exe",
        ["cmd"] = "cmd.exe",
        ["powershell"] = "powershell.exe",
        ["terminal"] = "wt.exe",
        ["taskmgr"] = "taskmgr.exe",
        ["task manager"] = "taskmgr.exe",
        ["settings"] = "ms-settings:",
        ["control"] = "control.exe",
        ["wordpad"] = "write.exe",
        ["snippingtool"] = "snippingtool.exe",
        ["chrome"] = "chrome",
        ["edge"] = "msedge",
        ["msedge"] = "msedge",
        ["vscode"] = "code",
        ["vs code"] = "code",
        ["code"] = "code"
    };

    public Task<ActionResult> ExecuteAsync(AgentAction action, ScreenFrame? frame, AppSettings settings, CancellationToken ct = default)
    {
        return Task.Run(() => ExecuteSync(action, frame, settings, ct), ct);
    }

    private ActionResult ExecuteSync(AgentAction action, ScreenFrame? frame, AppSettings settings, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var kind = action.Action.ToLowerInvariant();
        var sw = frame?.Width ?? 1920;
        var sh = frame?.Height ?? 1080;

        // Permission gates
        if (kind is "mouse_move" or "left_click" or "right_click" or "double_click" or "scroll" or "drag_drop"
            or "type_text" or "hotkey" or "press_key" or "copy" or "paste" or "select_all")
        {
            if (!settings.AllowMouseKeyboardControl)
                return ActionResult.Fail("Mouse/keyboard control is disabled in Settings.");
        }
        if (kind is "create_folder" or "create_file" or "rename_file" or "move_file" or "copy_file" or "delete_file" or "search_files" or "read_document")
        {
            if (!settings.AllowFileControl)
                return ActionResult.Fail("File operations are disabled in Settings.");
        }
        if (kind is "open_app" or "close_app" or "switch_window" or "minimize_window" or "maximize_window" or "open_url" or "google_search")
        {
            if (!settings.AllowAppAndBrowserControl)
                return ActionResult.Fail("App/Browser control is disabled in Settings.");
        }

        var (px, py) = ToPx(action.X, action.Y, sw, sh);
        var (ex, ey) = ToPx(action.EndX, action.EndY, sw, sh);

        return kind switch
        {
            "mouse_move" => Run(() => Win32Native.MoveMouse(px, py), $"Moved cursor to ({px},{py})"),
            "left_click" => Run(() => Win32Native.LeftClick(px, py), $"Left clicked ({px},{py})"),
            "right_click" => Run(() => Win32Native.RightClick(px, py), $"Right clicked ({px},{py})"),
            "double_click" => Run(() => Win32Native.DoubleClick(px, py), $"Double clicked ({px},{py})"),
            "scroll" => Run(() => Win32Native.Scroll(px, py, action.ScrollAmount), $"Scrolled {action.ScrollAmount} at ({px},{py})"),
            "drag_drop" => Run(() => Win32Native.DragDrop(px, py, ex, ey), $"Dragged ({px},{py}) -> ({ex},{ey})"),

            "type_text" => Run(() =>
            {
                Win32Native.TypeUnicodeText(action.Text);
                if (action.PressEnter) Win32Native.PressVirtualKey(0x0D);
            }, $"Typed '{action.Text}'"),
            "hotkey" => Run(() => Win32Native.PressHotkey(action.Keys), $"Pressed hotkey {string.Join("+", action.Keys)}"),
            "press_key" => Run(() => Win32Native.PressHotkey([action.Key]), $"Pressed key {action.Key}"),
            "copy" => Run(() => Win32Native.PressHotkey(["ctrl", "c"]), "Copied selection (Ctrl+C)"),
            "paste" => Run(() => Win32Native.PressHotkey(["ctrl", "v"]), "Pasted clipboard (Ctrl+V)"),
            "select_all" => Run(() => Win32Native.PressHotkey(["ctrl", "a"]), "Selected all (Ctrl+A)"),

            "open_app" => OpenApp(action.Target),
            "close_app" => CloseApp(action.Target),
            "switch_window" => Win32Native.SwitchToWindow(action.Target)
                ? ActionResult.Ok($"Switched to window matching '{action.Target}'.")
                : ActionResult.Fail($"No visible window matched '{action.Target}'."),
            "minimize_window" => Win32Native.MinimizeWindow(action.Target)
                ? ActionResult.Ok($"Minimized window '{action.Target}'.")
                : ActionResult.Fail($"Could not minimize '{action.Target}'."),
            "maximize_window" => Win32Native.MaximizeWindow(action.Target)
                ? ActionResult.Ok($"Maximized window '{action.Target}'.")
                : ActionResult.Fail($"Could not maximize '{action.Target}'."),

            "open_url" => _browser.OpenUrl(action.Target, action.Browser),
            "google_search" => _browser.GoogleSearch(action.Query, action.Browser),

            "create_folder" => _files.CreateFolder(action.Target),
            "create_file" => _files.CreateTextFile(action.Target, action.Text),
            "rename_file" => _files.RenamePath(action.Target, action.Destination),
            "move_file" => _files.MovePath(action.Target, action.Destination),
            "copy_file" => _files.CopyPath(action.Target, action.Destination),
            "delete_file" => _files.DeletePath(action.Target),
            "search_files" => _files.SearchFiles(action.Target, action.Query),
            "read_document" => _files.ReadDocument(action.Target),
            "open_folder" => OpenFolder(action.Target),

            "wait" => Run(() => Thread.Sleep((int)(action.Seconds * 1000)), $"Waited {action.Seconds:0.0}s"),
            "capture_screen" => ActionResult.Ok("Captured desktop screenshot."),
            "speak" => ActionResult.Ok($"Spoke: {action.Speak}"),
            "done" => ActionResult.Ok(action.Summary),
            _ => ActionResult.Fail($"Unsupported action: {action.Action}")
        };
    }

    private ActionResult OpenApp(string target)
    {
        var t = (target ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(t))
            return ActionResult.Fail("No app name specified.");

        if (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return _browser.OpenUrl(t);

        if (t.Equals("chrome", StringComparison.OrdinalIgnoreCase) || t.Equals("msedge", StringComparison.OrdinalIgnoreCase) || t.Equals("edge", StringComparison.OrdinalIgnoreCase))
        {
            var exe = BrowserAutomationService.FindBrowserExe(t);
            if (exe is not null)
            {
                Process.Start(new ProcessStartInfo { FileName = exe, UseShellExecute = true });
                return ActionResult.Ok($"Launched {t}.");
            }
        }

        if (t.Equals("code", StringComparison.OrdinalIgnoreCase) || t.Contains("vs code", StringComparison.OrdinalIgnoreCase) || t.Equals("vscode", StringComparison.OrdinalIgnoreCase))
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var codeExe = Path.Combine(local, @"Programs\Microsoft VS Code\Code.exe");
            if (File.Exists(codeExe))
            {
                Process.Start(new ProcessStartInfo { FileName = codeExe, UseShellExecute = true });
                return ActionResult.Ok("Launched Visual Studio Code.");
            }
        }

        var mapped = AppAliases.TryGetValue(t, out var alias) ? alias : t;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = mapped, UseShellExecute = true });
            return ActionResult.Ok($"Launched '{t}'.");
        }
        catch (Exception ex)
        {
            return ActionResult.Fail($"Could not launch '{t}': {ex.Message}");
        }
    }

    private static ActionResult CloseApp(string target)
    {
        var needle = (target ?? string.Empty).Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(needle))
            return ActionResult.Fail("No app name specified to close.");

        var count = 0;
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.ProcessName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    proc.MainWindowTitle.Contains(needle, StringComparison.OrdinalIgnoreCase))
                {
                    if (!proc.CloseMainWindow())
                        proc.Kill(entireProcessTree: false);
                    count++;
                }
            }
            catch { }
        }
        return count > 0
            ? ActionResult.Ok($"Closed {count} process(es) matching '{target}'.")
            : ActionResult.Fail($"No running app matched '{target}'.");
    }

    private static ActionResult OpenFolder(string target)
    {
        try
        {
            var resolved = FileService.ResolveFriendlyPath(target);
            if (!Directory.Exists(resolved))
                return ActionResult.Fail($"Folder not found: {resolved}");
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{resolved}\"", UseShellExecute = true });
            return ActionResult.Ok($"Opened folder: {resolved}");
        }
        catch (Exception ex)
        {
            return ActionResult.Fail($"OpenFolder failed: {ex.Message}");
        }
    }

    private static (int X, int Y) ToPx(int nx, int ny, int sw, int sh) =>
        ((int)Math.Round(Math.Clamp(nx, 0, 1000) / 1000.0 * Math.Max(1, sw - 1)),
         (int)Math.Round(Math.Clamp(ny, 0, 1000) / 1000.0 * Math.Max(1, sh - 1)));

    private static ActionResult Run(Action work, string successMsg)
    {
        try { work(); return ActionResult.Ok(successMsg); }
        catch (Exception ex) { return ActionResult.Fail(ex.Message); }
    }
}
