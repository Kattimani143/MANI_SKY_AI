using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using ManiSkyAI.Core.Models;
using UglyToad.PdfPig;

namespace ManiSkyAI.Core.Services;

public sealed class FileService
{
    public static string ResolveFriendlyPath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var p = rawPath.Trim().Trim('"');
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var low = p.ToLowerInvariant();
        if (low is "downloads" or "download")
            return Path.Combine(home, "Downloads");
        if (low is "desktop")
            return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        if (low is "documents" or "docs")
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (low is "pictures" or "images")
            return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (low is "music")
            return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if (low is "videos")
            return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);

        if (p.StartsWith("~/") || p.StartsWith("~\\"))
            return Path.Combine(home, p[2..]);

        return Environment.ExpandEnvironmentVariables(p);
    }

    public ActionResult CreateFolder(string path)
    {
        try
        {
            var full = ResolveFriendlyPath(path);
            Directory.CreateDirectory(full);
            return ActionResult.Ok($"Created folder: {full}");
        }
        catch (Exception ex) { return ActionResult.Fail($"CreateFolder failed: {ex.Message}"); }
    }

    public ActionResult CreateTextFile(string path, string content)
    {
        try
        {
            var full = ResolveFriendlyPath(path);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(full, content ?? string.Empty, Encoding.UTF8);
            return ActionResult.Ok($"Created file: {full}");
        }
        catch (Exception ex) { return ActionResult.Fail($"CreateFile failed: {ex.Message}"); }
    }

    public ActionResult RenamePath(string source, string newNameOrPath)
    {
        try
        {
            var src = ResolveFriendlyPath(source);
            var dst = Path.IsPathRooted(newNameOrPath)
                ? ResolveFriendlyPath(newNameOrPath)
                : Path.Combine(Path.GetDirectoryName(src) ?? "", newNameOrPath.Trim());

            if (File.Exists(src))
            {
                File.Move(src, dst, overwrite: false);
                return ActionResult.Ok($"Renamed file to: {dst}");
            }
            if (Directory.Exists(src))
            {
                Directory.Move(src, dst);
                return ActionResult.Ok($"Renamed folder to: {dst}");
            }
            return ActionResult.Fail($"Source not found: {src}");
        }
        catch (Exception ex) { return ActionResult.Fail($"Rename failed: {ex.Message}"); }
    }

    public ActionResult MovePath(string source, string destination)
    {
        try
        {
            var src = ResolveFriendlyPath(source);
            var dst = ResolveFriendlyPath(destination);
            if (Directory.Exists(dst))
                dst = Path.Combine(dst, Path.GetFileName(src));
            var dir = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            if (File.Exists(src))
            {
                File.Move(src, dst, overwrite: false);
                return ActionResult.Ok($"Moved file to: {dst}");
            }
            if (Directory.Exists(src))
            {
                Directory.Move(src, dst);
                return ActionResult.Ok($"Moved folder to: {dst}");
            }
            return ActionResult.Fail($"Source not found: {src}");
        }
        catch (Exception ex) { return ActionResult.Fail($"Move failed: {ex.Message}"); }
    }

    public ActionResult CopyPath(string source, string destination)
    {
        try
        {
            var src = ResolveFriendlyPath(source);
            var dst = ResolveFriendlyPath(destination);
            if (Directory.Exists(dst))
                dst = Path.Combine(dst, Path.GetFileName(src));
            var dir = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            if (File.Exists(src))
            {
                File.Copy(src, dst, overwrite: false);
                return ActionResult.Ok($"Copied file to: {dst}");
            }
            if (Directory.Exists(src))
            {
                CopyDirectoryRecursive(src, dst);
                return ActionResult.Ok($"Copied folder to: {dst}");
            }
            return ActionResult.Fail($"Source not found: {src}");
        }
        catch (Exception ex) { return ActionResult.Fail($"Copy failed: {ex.Message}"); }
    }

    public ActionResult DeletePath(string target)
    {
        try
        {
            var full = ResolveFriendlyPath(target);
            if (File.Exists(full))
            {
                File.Delete(full);
                return ActionResult.Ok($"Deleted file: {full}");
            }
            if (Directory.Exists(full))
            {
                Directory.Delete(full, recursive: true);
                return ActionResult.Ok($"Deleted folder: {full}");
            }
            return ActionResult.Fail($"Path not found: {full}");
        }
        catch (Exception ex) { return ActionResult.Fail($"Delete failed: {ex.Message}"); }
    }

    public ActionResult SearchFiles(string folder, string pattern, int maxResults = 30)
    {
        try
        {
            var dir = ResolveFriendlyPath(string.IsNullOrWhiteSpace(folder) ? "downloads" : folder);
            if (!Directory.Exists(dir))
                return ActionResult.Fail($"Folder not found: {dir}");

            var pat = string.IsNullOrWhiteSpace(pattern) ? "*" : pattern.Trim();
            if (!pat.Contains('*') && !pat.Contains('?'))
                pat = $"*{pat}*";

            var matches = new List<string>();
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = true,
                MaxRecursionDepth = 3
            };
            foreach (var f in Directory.EnumerateFiles(dir, pat, options))
            {
                matches.Add(f);
                if (matches.Count >= maxResults)
                    break;
            }
            if (matches.Count == 0)
                return ActionResult.Ok($"No files matching '{pat}' found in {dir}.");
            return ActionResult.Ok($"Found {matches.Count} file(s) in {dir}:\n" + string.Join("\n", matches));
        }
        catch (Exception ex) { return ActionResult.Fail($"Search failed: {ex.Message}"); }
    }

    public ActionResult ReadDocument(string path, int maxChars = 6000)
    {
        try
        {
            var full = ResolveFriendlyPath(path);
            if (!File.Exists(full))
                return ActionResult.Fail($"File not found: {full}");

            var ext = Path.GetExtension(full).ToLowerInvariant();
            string content;

            if (ext == ".pdf")
            {
                var sb = new StringBuilder();
                using var doc = PdfDocument.Open(full);
                foreach (var page in doc.GetPages())
                {
                    sb.AppendLine(page.Text);
                    if (sb.Length >= maxChars) break;
                }
                content = sb.ToString();
            }
            else if (ext == ".docx")
            {
                using var zip = ZipFile.OpenRead(full);
                var entry = zip.GetEntry("word/document.xml");
                if (entry is null) return ActionResult.Fail("Invalid .docx file structure.");
                using var stream = entry.Open();
                var xdoc = XDocument.Load(stream);
                XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                content = string.Join(" ", xdoc.Descendants(w + "t").Select(e => e.Value));
            }
            else if (ext is ".txt" or ".md" or ".json" or ".csv" or ".log" or ".xml" or ".cs" or ".xaml" or ".html" or ".ini")
            {
                content = File.ReadAllText(full, Encoding.UTF8);
            }
            else
            {
                return ActionResult.Fail($"Unsupported document format '{ext}'. Supported: .txt, .md, .json, .csv, .log, .xml, .docx, .pdf");
            }

            if (content.Length > maxChars)
                content = content[..maxChars] + "\n...[truncated]";
            return ActionResult.Ok(content);
        }
        catch (Exception ex) { return ActionResult.Fail($"ReadDocument failed: {ex.Message}"); }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: false);
        foreach (var sub in Directory.GetDirectories(sourceDir))
            CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
    }
}
