using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HarmonyLib;

namespace TorpediaML;

/// <summary>
/// A TorpediaML release on GitHub. <see cref="Notes"/> is null when GitHub gave none.
/// </summary>
internal sealed record Release(string Tag, string? Notes);

/// <summary>
/// The version of a TorpediaML or mod release: MAJOR.MINOR.PATCH and, for a preview, the N of its -preview.N tag. A
/// preview comes before the release with the same three numbers.
/// </summary>
internal readonly record struct ReleaseVersion(int Major, int Minor, int Patch, int? Preview) : IComparable<ReleaseVersion>
{
    public bool IsPreview => Preview is not null;

    public int CompareTo(ReleaseVersion other) =>
        (Major, Minor, Patch, Preview ?? int.MaxValue).CompareTo((other.Major, other.Minor, other.Patch, other.Preview ?? int.MaxValue));

    public override string ToString() => Preview is int preview ? $"{Major}.{Minor}.{Patch}-preview.{preview}" : $"{Major}.{Minor}.{Patch}";

    public static bool operator <(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) > 0;
}

/// <summary>
/// Looks for a newer TorpediaML on GitHub Releases in the background and offers it in the game's UI. An accepted update
/// is downloaded and staged in TorpediaML\update, with a ready marker written last; the launcher, TorpediaML.exe or on
/// Linux TorpediaML.sh, moves it into place on its next start, when no file is locked by the game.
/// </summary>
internal static partial class Updater
{
    public const string ReleasesUrl = "https://github.com/TorpediaML/TorpediaML/releases";

    private const string _latestApiUrl = "https://api.github.com/repos/TorpediaML/TorpediaML/releases/latest";

    // The request timeout of a check started by a settings change. A launch check uses LaunchTimeout.
    internal static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(5);

    // The TorpediaML folder, which holds this assembly.
    private static readonly string _folder = Path.GetDirectoryName(typeof(Updater).Assembly.Location)
        ?? throw new InvalidOperationException("The TorpediaML folder was not found.");

    // A release found by the background check, waiting for the game's main thread to show it.
    private static Release? _pending;

    // True while the check runs. The mod update popup waits for it, so that a TorpediaML update is offered first.
    private static bool _checking;

    // The check started at launch, which the boot waits for. Null when the check at start is off.
    private static Task? _launchCheck;

    // True once the boot stopped waiting with a launch check still running. A launch check then shows nothing.
    private static bool _launchGivenUp;

    // False once ImGuiManager.Mode could not be read, after which prompts open in any mode.
    private static bool _modeReadable = true;

    // The informational version, as the assembly version drops a preview's -preview.N. The build appends +<commit>.
    public static ReleaseVersion Current { get; } = ParseTag(
        typeof(Updater).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "",
        preview: true) ?? new ReleaseVersion(0, 0, 0, null);

    public static string StageDirectory => Path.Combine(_folder, "update");

    /// <summary>
    /// The request timeout of a launch check: <see cref="CheckTimeout"/> or the boot's wait setting, whichever is longer,
    /// so that a longer wait gives a slow connection the time.
    /// </summary>
    internal static TimeSpan LaunchTimeout => TimeSpan.FromSeconds(Math.Max(CheckTimeout.TotalSeconds, SettingsManager.UpdateWait.Value));

    /// <summary>
    /// True once the boot stopped waiting with a launch check still running.
    /// </summary>
    internal static bool LaunchGivenUp => Volatile.Read(ref _launchGivenUp);

    /// <summary>
    /// Hooks the game's popup drawing, which also shows the mod update popup, hooks the end of the game's boot load to
    /// wait there for the launch checks, and starts the check on a background thread. Returns at once. Changing
    /// <see cref="SettingsManager.PreviewUpdates"/> runs the check again, even when the check at start is off.
    /// </summary>
    public static void Start()
    {
        bool checkOwn = SettingsManager.CheckForUpdates.Value;
        bool popup = true;
        try
        {
            new Harmony("TorpediaML").Patch(
                AccessTools.Method("Torpedia.Ui.Popup:DrawAll"),
                prefix: new HarmonyMethod(typeof(Updater), nameof(BeforeDrawPopups)));
        }
        catch (Exception e)
        {
            LogFile.Warn("the update popup is unavailable, a message box is used instead: " + e.Message);
            popup = false;
        }
        try
        {
            new Harmony("TorpediaML").Patch(
                AccessTools.Method("Torpedia.App.GameBoot:Load"),
                postfix: new HarmonyMethod(typeof(Updater), nameof(AfterBootLoad)));
        }
        catch (Exception e)
        {
            LogFile.Warn("the boot does not wait for the update checks: " + e.Message);
        }
        SettingsManager.PreviewUpdates.Changed += _ => RunCheck(popup, launch: false);
        if (checkOwn)
        {
            _launchCheck = RunCheck(popup, launch: true);
        }
        else
        {
            LogFile.Write("TorpediaML update check is off in Settings > TorpediaML");
        }
    }

    public static string ReleaseUrl(string tag) => $"{ReleasesUrl}/tag/{tag}";

    /// <summary>
    /// Returns the tag as a version when it is exactly MAJOR.MINOR.PATCH or, when <paramref name="preview"/> is true,
    /// MAJOR.MINOR.PATCH-preview.N. Otherwise null.
    /// </summary>
    internal static ReleaseVersion? ParseTag(string tag, bool preview = false)
    {
        Match match = TagPattern().Match(tag);
        if (!match.Success || (match.Groups[4].Success && !preview)
            || !int.TryParse(match.Groups[1].ValueSpan, out int major)
            || !int.TryParse(match.Groups[2].ValueSpan, out int minor)
            || !int.TryParse(match.Groups[3].ValueSpan, out int patch))
        {
            return null;
        }
        if (!match.Groups[4].Success)
        {
            return new ReleaseVersion(major, minor, patch, null);
        }
        return int.TryParse(match.Groups[4].ValueSpan, out int number) ? new ReleaseVersion(major, minor, patch, number) : null;
    }

    /// <summary>
    /// True when the check offers <paramref name="tag"/>: a version above <paramref name="current"/> that is not the
    /// version the player chose to skip, a preview only when <paramref name="preview"/> is on. With previews off and a
    /// preview installed, a lower release is offered too, skipped or not, so the player can go back to it.
    /// </summary>
    internal static bool Offers(string tag, ReleaseVersion current, bool preview, string? skipped) =>
        ParseTag(tag, preview) is ReleaseVersion version
        && ((version > current && tag != skipped) || (!preview && current.IsPreview && version < current));

    /// <summary>
    /// Reads the highest tag that is a version, previews included, from a GitHub releases.atom feed. Returns null when
    /// the feed names none.
    /// </summary>
    internal static string? HighestTag(string atom)
    {
        XNamespace ns = "http://www.w3.org/2005/Atom";
        return XDocument.Parse(atom).Root?.Elements(ns + "entry")
            .Select(entry => Uri.TryCreate((string?)entry.Element(ns + "link")?.Attribute("href"), UriKind.RelativeOrAbsolute, out Uri? link)
                ? TagFromLocation(link)
                : null)
            .Where(tag => tag is not null && ParseTag(tag, preview: true) is not null)
            .MaxBy(tag => ParseTag(tag!, preview: true));
    }

    /// <summary>
    /// The highest tag among the recent releases and previews at <paramref name="releasesUrl"/>, a repository's
    /// releases page. Its feed needs no API call and lists previews, which the latest release page skips.
    /// </summary>
    internal static async Task<string?> FromFeed(string releasesUrl, TimeSpan timeout)
    {
        using HttpClient http = CreateClient(redirects: true, timeout);
        return HighestTag(await http.GetStringAsync(releasesUrl + ".atom"));
    }

    /// <summary>
    /// Reads the tag and notes from a GitHub API reply for a release. Returns null when the reply has no tag.
    /// </summary>
    internal static Release? ReadApiReply(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("tag_name", out JsonElement tag) || tag.ValueKind != JsonValueKind.String)
        {
            return null;
        }
        string? notes = root.TryGetProperty("body", out JsonElement body) && body.ValueKind == JsonValueKind.String
            ? TidyNotes(body.GetString()!)
            : null;
        return new Release(tag.GetString()!, notes);
    }

    /// <summary>
    /// Turns release notes, generated by GitHub or written by hand, into plain text for the popup: no Markdown marks, no
    /// author or pull request after a generated item, and the full changelog line pointing at <see cref="ReleasesUrl"/>.
    /// Returns null when nothing is left. Covers the patterns release notes use, not all of Markdown.
    /// </summary>
    internal static string? TidyNotes(string body)
    {
        const RegexOptions lines = RegexOptions.Multiline;
        string notes = body.ReplaceLineEndings("\n");
        notes = Regex.Replace(notes, "<!--.*?-->", "", RegexOptions.Singleline);
        notes = Regex.Replace(notes, "^#{1,6} +", "", lines);
        notes = Regex.Replace(notes, @"^([ \t]*)[*-] +", "$1• ", lines);
        notes = Regex.Replace(notes, @"^([ \t]*• .*?)(?: by @\S+)? in https://github\.com/\S+/pull/\d+[ \t]*$", "$1", lines);
        notes = Regex.Replace(notes, @"^\**Full Changelog\**:.*$", "Full changelog: " + ReleasesUrl["https://".Length..], lines | RegexOptions.IgnoreCase);
        notes = Regex.Replace(notes, @"!?\[([^\]\n]+)\]\(https?://[^)\s]+\)", "$1");
        // Emphasis marks count only at word edges, which leaves snake_case and 2*3*4 alone. Matching code spans in the same
        // pass keeps the marks inside them.
        notes = Regex.Replace(notes, @"`([^`\n]+)`|(?<![\w*])(\*{1,3}|_{1,3})(?=\S)(.+?)(?<=\S)\2(?![\w*])", "$1$3").Replace("`", "");
        notes = Regex.Replace(notes, @"(?:[ \t]*\n){3,}", "\n\n").Trim();
        return notes.Length == 0 ? null : notes;
    }

    /// <summary>
    /// Reads the tag from where github.com redirects the latest release page, such as .../releases/tag/0.2.0. Returns
    /// null when the redirect names no release.
    /// </summary>
    internal static string? TagFromLocation(Uri? location)
    {
        const string marker = "/releases/tag/";
        string path = location?.OriginalString ?? "";
        int at = path.IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? null : Uri.UnescapeDataString(path[(at + marker.Length)..]);
    }

    /// <summary>
    /// Extracts TorpediaML/TorpediaML.exe and the entries under TorpediaML/TorpediaML/ from a release zip into
    /// <paramref name="stage"/>, without the top-level TorpediaML folder, and nothing else.
    /// </summary>
    /// <exception cref="InvalidDataException">An entry points outside <paramref name="stage"/>, or the zip lacks the launcher or the loader.</exception>
    internal static void ExtractRelease(ZipArchive archive, string stage) => ExtractRelease(
        archive.Entries.Select(entry => (entry.FullName, (Action<string>)(target => entry.ExtractToFile(target, overwrite: true)))),
        stage,
        "TorpediaML.exe");

    /// <summary>
    /// Extracts TorpediaML/TorpediaML.sh and the files under TorpediaML/TorpediaML/ from a Linux release .tar.gz into
    /// <paramref name="stage"/>, without the top-level TorpediaML folder, keeping their permissions, and nothing else.
    /// </summary>
    internal static void ExtractLinuxRelease(Stream gzip, string stage)
    {
        using GZipStream tar = new(gzip, CompressionMode.Decompress);
        using TarReader reader = new(tar);
        ExtractRelease(Files(reader), stage, "TorpediaML.sh");

        static IEnumerable<(string, Action<string>)> Files(TarReader reader)
        {
            while (reader.GetNextEntry() is TarEntry entry)
            {
                if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile)
                {
                    yield return (entry.Name, target => entry.ExtractToFile(target, overwrite: true));
                }
            }
        }
    }

    private static void ExtractRelease(IEnumerable<(string Name, Action<string> Extract)> entries, string stage, string launcherName)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stage)) + Path.DirectorySeparatorChar;
        bool launcher = false;
        bool loader = false;
        foreach ((string entry, Action<string> extract) in entries)
        {
            // Zips written by Windows PowerShell separate folders with a backslash, tar starts names with ./.
            string name = entry.Replace('\\', '/');
            name = name.StartsWith("./", StringComparison.Ordinal) ? name[2..] : name;
            // A release holds everything under one top-level TorpediaML folder, which mirrors the install folder.
            if (!name.StartsWith("TorpediaML/", StringComparison.Ordinal))
            {
                continue;
            }
            name = name["TorpediaML/".Length..];
            if (name.EndsWith('/') || (name != launcherName && !name.StartsWith("TorpediaML/", StringComparison.Ordinal)))
            {
                continue;
            }
            string target = Path.GetFullPath(Path.Combine(root, name));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"{entry} in the download points outside the update folder.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            extract(target);
            launcher |= name == launcherName;
            loader |= name == "TorpediaML/TorpediaML.Loader.dll";
        }
        if (!launcher || !loader)
        {
            throw new InvalidDataException("The download is not a TorpediaML release.");
        }
    }

    /// <summary>
    /// Downloads the release for <paramref name="tag"/> and stages it for the launcher, reporting progress as a
    /// percentage when the size is known. On failure or cancellation nothing stays staged.
    /// </summary>
    public static async Task Stage(string tag, Action<int> progress, CancellationToken cancel)
    {
        string stage = StageDirectory;
        DeleteStage();
        Directory.CreateDirectory(stage);
        try
        {
            string asset = OperatingSystem.IsWindows() ? $"TorpediaML-{tag}.zip" : $"TorpediaML-{tag}-linux.tar.gz";
            string download = Path.Combine(stage, asset);
            using (HttpClient http = CreateClient(redirects: true, TimeSpan.FromSeconds(30)))
            using (HttpResponseMessage response = await http.GetAsync(
                $"{ReleasesUrl}/download/{tag}/{asset}", HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                long length = response.Content.Headers.ContentLength ?? 0;
                await using Stream source = await response.Content.ReadAsStreamAsync(cancel);
                await using FileStream target = File.Create(download);
                byte[] buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancel)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                    done += read;
                    if (length > 0)
                    {
                        progress((int)(done * 100 / length));
                    }
                }
            }
            if (OperatingSystem.IsWindows())
            {
                using ZipArchive archive = ZipFile.OpenRead(download);
                ExtractRelease(archive, stage);
            }
            else
            {
                using FileStream archive = File.OpenRead(download);
                ExtractLinuxRelease(archive, stage);
            }
            File.Delete(download);
            File.WriteAllText(Path.Combine(stage, "ready"), tag);
            LogFile.Write($"TorpediaML {tag} is staged in {stage}");
        }
        catch
        {
            DeleteStage();
            throw;
        }
    }

    /// <summary>
    /// Starts the launcher, which waits for this game to exit, applies the staged update and starts the game again with
    /// the same arguments, then asks the game to exit.
    /// </summary>
    public static void Restart()
    {
        Type game = AccessTools.TypeByName("Torpedia.App.Game") ?? throw new MissingMemberException("Torpedia.App.Game was not found.");
        object instance = AccessTools.Property(game, "Instance")?.GetValue(null)
            ?? throw new InvalidOperationException("The game is not running.");
        MethodInfo requestExit = AccessTools.Method(game, "RequestExit", [typeof(int)])
            ?? throw new MissingMethodException("Torpedia.App.Game.RequestExit was not found.");

        string installDirectory = Path.GetDirectoryName(_folder)!;
        ProcessStartInfo start = new(
            Path.Combine(installDirectory, OperatingSystem.IsWindows() ? "TorpediaML.exe" : "TorpediaML.sh"),
            ["--after-exit", Environment.ProcessId.ToString(), .. Environment.GetCommandLineArgs()[1..]])
        {
            WorkingDirectory = installDirectory,
            UseShellExecute = false,
        };
        // The launcher is a .NET program too: with the startup hook inherited it would load, and lock, the loader DLL it
        // is about to replace.
        start.Environment.Remove("DOTNET_STARTUP_HOOKS");
        start.Environment.Remove("DOTNET_ReadyToRun");
        start.Environment.Remove("DOTNET_ReadyToRunExcludeList");
        Process.Start(start)?.Dispose();
        LogFile.Write("restarting the game to apply the update");
        requestExit.Invoke(instance, [0]);
    }

    public static void Skip(string tag)
    {
        SettingsManager.SkippedVersion.Value = tag;
        LogFile.Write($"TorpediaML {tag} will not be offered again");
    }

    public static void OpenInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e)
        {
            LogFile.Warn($"could not open {url}: {e.Message}");
        }
    }

    /// <summary>
    /// Ends when every check has ended or <paramref name="cap"/> has passed, whichever is first. True when a check was
    /// still running at the cap, so the launch checks are given up. A null check counts as ended.
    /// </summary>
    internal static async Task<bool> WaitForLaunchChecks(TimeSpan cap, params Task?[] checks)
    {
        Task all = Task.WhenAll(checks.OfType<Task>());
        await Task.WhenAny(all, Task.Delay(cap)).ConfigureAwait(false);
        return !all.IsCompleted;
    }

    private static Task RunCheck(bool popup, bool launch)
    {
        Volatile.Write(ref _checking, true);
        return Task.Run(() => Check(popup, launch));
    }

    private static async Task Check(bool popup, bool launch)
    {
        try
        {
            bool preview = SettingsManager.PreviewUpdates.Value;
            TimeSpan timeout = launch ? LaunchTimeout : CheckTimeout;
            Release? latest;
            if (preview)
            {
                latest = await FromFeed(ReleasesUrl, timeout) is string tag ? new Release(tag, null) : null;
            }
            else
            {
                // Both at once; the API answer is preferred, as only it has notes.
                Task<Release?> api = FromApi(timeout);
                Task<Release?> page = FromRedirect(timeout);
                latest = await api ?? await page;
            }
            string skipped = SettingsManager.SkippedVersion.Value;
            if (latest is null || !Offers(latest.Tag, Current, preview, skipped))
            {
                LogFile.Write($"no update offered: latest {(preview ? "release or preview" : "release")} is {latest?.Tag ?? "unknown"}, skipped version is {(skipped.Length == 0 ? "none" : skipped)}");
                return;
            }
            LogFile.Write($"TorpediaML {latest.Tag} is available");
            if (launch && LaunchGivenUp)
            {
                LogFile.Write("the boot stopped waiting for the update check, so it is not offered this launch");
                return;
            }
            if (popup)
            {
                Volatile.Write(ref _pending, latest);
            }
            else
            {
                ShowMessageBox(latest);
            }
        }
        catch (Exception e)
        {
            LogFile.Warn("update check failed: " + e.Message);
        }
        finally
        {
            Volatile.Write(ref _checking, false);
        }
    }

    private static async Task<Release?> FromApi(TimeSpan timeout)
    {
        try
        {
            using HttpClient http = CreateClient(redirects: true, timeout);
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return ReadApiReply(await http.GetStringAsync(_latestApiUrl));
        }
        catch (Exception e)
        {
            LogFile.Warn("GitHub API did not answer, reading the latest release page instead: " + e.Message);
            return null;
        }
    }

    // github.com redirects the latest release page to the release's tag. It has no rate limit but gives no notes.
    private static async Task<Release?> FromRedirect(TimeSpan timeout)
    {
        using HttpClient http = CreateClient(redirects: false, timeout);
        using HttpResponseMessage response = await http.GetAsync(ReleasesUrl + "/latest");
        return TagFromLocation(response.Headers.Location) is string tag ? new Release(tag, null) : null;
    }

    internal static HttpClient CreateClient(bool redirects, TimeSpan timeout, DecompressionMethods compressed = DecompressionMethods.None)
    {
        HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = redirects, AutomaticDecompression = compressed }) { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TorpediaML");
        return http;
    }

    private static void DeleteStage()
    {
        try
        {
            Directory.Delete(StageDirectory, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    // Runs on the game's main thread once the boot load has ended, before the main menu opens. Keeps the splash, or the
    // loading notice, drawing until the launch checks end or the wait setting passes, so their prompts show on the first
    // menu frame or not at all that launch.
    private static void AfterBootLoad()
    {
        try
        {
            Task? own = Interlocked.Exchange(ref _launchCheck, null);
            Task? mods = ModUpdates.TakeLaunchCheck();
            if (own is null && mods is null)
            {
                return;
            }
            // Two stages, so the splash names the check it waits for, against one deadline.
            TimeSpan cap = TimeSpan.FromSeconds(SettingsManager.UpdateWait.Value);
            Stopwatch clock = Stopwatch.StartNew();
            bool givenUp = WaitStage(own, "TorpediaML checking for updates", cap)
                || WaitStage(mods, "TorpediaML checking for mod updates", cap - clock.Elapsed);
            if (givenUp)
            {
                Volatile.Write(ref _launchGivenUp, true);
                // A check that ended in time drops its result too, so the player gets no prompt this launch.
                Volatile.Write(ref _pending, null);
                ModUpdates.DropPending();
            }
            LogFile.Write($"the boot waited {clock.Elapsed.TotalSeconds:0.0} s for the update checks, which {(givenUp ? "were given up" : "ended")}");
        }
        // The game throws it when the window closes during the boot, and catches it itself to end the boot.
        catch (Exception e) when (e.GetType().FullName != "Torpedia.App.BootAbandonedException")
        {
            LogFile.Warn("the boot did not wait for the update checks: " + e);
        }
    }

    // Shows text on the splash and waits for a check still running, at most left. True when it outlasted left.
    private static bool WaitStage(Task? check, string text, TimeSpan left)
    {
        if (check is not { IsCompleted: false })
        {
            return false;
        }
        Task<bool> wait = WaitForLaunchChecks(left > TimeSpan.Zero ? left : TimeSpan.Zero, check);
        BootWait(text, wait);
        return wait.Result;
    }

    // Separate so that a game whose boot types have changed fails here, inside the caller's try, and not when the caller
    // is compiled.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BootWait(string text, Task task)
    {
        Torpedia.App.Boot.Report(text, 1f);
        Torpedia.App.Boot.Wait(task);
    }

    // True at the main menu, or when the mode cannot be read.
    private static bool AtMainMenu()
    {
        if (!_modeReadable)
        {
            return true;
        }
        try
        {
            return ModeIsMainMenu();
        }
        catch (Exception e)
        {
            _modeReadable = false;
            LogFile.Warn("the game's UI mode could not be read, update prompts open in any mode: " + e.Message);
            return true;
        }
    }

    // Separate so that a game whose UI types have changed fails here, inside the caller's try.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ModeIsMainMenu() => Torpedia.ImGuiManager.Mode == Torpedia.ImguiMode.MainMenu;

    // Runs on the game's main thread at the start of each popup frame, so the popup is pushed where the game pushes its own.
    // Prompts open only at the main menu; a result found in play waits there.
    private static void BeforeDrawPopups()
    {
#if DEBUG
        TestHooks.CloseOtherPopups();
#endif
        if (!AtMainMenu())
        {
            return;
        }
        // Read before the pending release, which the check writes before it ends, so the mod update popup never opens
        // ahead of a TorpediaML update found by the same check.
        bool checking = Volatile.Read(ref _checking);
        if (Volatile.Read(ref _pending) is not null && Interlocked.Exchange(ref _pending, null) is Release release)
        {
            try
            {
                OpenPopup(release);
                LogFile.Write("update popup opened");
            }
            catch (Exception e)
            {
                LogFile.Warn("the update popup could not be opened, a message box is used instead: " + e);
                ShowMessageBox(release);
            }
        }
        if (!checking)
        {
            ModUpdates.OpenPending();
        }
    }

    // Separate so that a game whose popup types have changed fails here, inside the caller's try, and not when the caller
    // is compiled.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void OpenPopup(Release release) => UpdatePopup.Open(release);

    // On its own thread so neither the game's frame nor the check waits for the player. 0x40 is the information icon and
    // 0x40000 keeps the box above the game window. Linux has none; the log already names the release.
    private static void ShowMessageBox(Release release)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        new Thread(() => MessageBoxW(
            0,
            (ParseTag(release.Tag, preview: true) < Current
                ? $"You have the preview TorpediaML {Current} and preview versions are off. The latest release is {release.Tag}."
                : $"TorpediaML {release.Tag} is available. You have {Current}.")
                + $"\n\nDownload it from {ReleaseUrl(release.Tag)}",
            "TorpediaML",
            0x40 | 0x40000))
        { IsBackground = true }.Start();
    }

    [GeneratedRegex("^([0-9]+)\\.([0-9]+)\\.([0-9]+)(?:-preview\\.([0-9]+))?\\z")]
    private static partial Regex TagPattern();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint window, string text, string caption, uint type);
}
