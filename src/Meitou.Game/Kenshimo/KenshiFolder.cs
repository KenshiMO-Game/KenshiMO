using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Meitou.Content;
using Meitou.Game.Host;
using Meitou.Localisation;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// Asks a player whose Kenshi was not found where it is, in the system's own windows: the game has none to show without Kenshi's files. Windows has
/// them; on Linux they are kdialog's or zenity's. The answer is kept in the data folder, which outlives updates.
/// </summary>
static partial class KenshiFolder
{
    /// <summary>
    /// Every window's title.
    /// </summary>
    const string Title = "KenshiMO";

    /// <summary>
    /// The message box's <c>MB_OKCANCEL</c>, <c>MB_ICONINFORMATION</c> and <c>MB_SETFOREGROUND</c>, and its <c>IDOK</c>.
    /// </summary>
    const uint OkCancel = 0x1, IconInformation = 0x40, SetForeground = 0x10000;

    /// <inheritdoc cref="OkCancel"/>
    const int Ok = 1;

    /// <summary>
    /// The folder window's <c>BIF_RETURNONLYFSDIRS</c> and <c>BIF_NEWDIALOGSTYLE</c>, and the longest path it gives back.
    /// </summary>
    const uint OnlyFolders = 0x1, NewDialogStyle = 0x40;

    /// <inheritdoc cref="OnlyFolders"/>
    const int LongestPath = 260;

    /// <summary>
    /// The Linux program that shows the windows, chosen once: KDE's in KDE when it is there, else whichever is.
    /// </summary>
    static readonly string? Dialogs = OperatingSystem.IsLinux() ? ChooseDialogs() : null;

    /// <summary>
    /// Whether this system can show the windows.
    /// </summary>
    internal static bool CanAsk => OperatingSystem.IsWindows() || Dialogs is not null;

    /// <summary>
    /// Asks until the player names Kenshi's folder, and keeps it; null when they give up.
    /// </summary>
    internal static GameInstall? Ask()
    {
        Loc.Use(GameLanguage.BuiltIn(GameLanguage.OfSystem()));
        string question = Loc.Tr("KenshiMO needs Kenshi, and it is not where Steam keeps it. Choose Kenshi's folder: the one with kenshi_x64.exe.");
        while (Confirm(question) && Pick() is { Length: > 0 } folder)
        {
            if (GameInstall.IsValid(folder)) return Keep(folder);

            question = Loc.Tr("That is not Kenshi's folder. Choose the one with kenshi_x64.exe.");
        }

        return null;
    }

    /// <summary>
    /// Writes <paramref name="folder"/> down for the next starts, and opens it.
    /// </summary>
    static GameInstall Keep(string folder)
    {
        try
        {
            Directory.CreateDirectory(DataFolder.Root);
            GameInstall.SaveLocalConfig(DataFolder.Root, folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"kenshimo  Kenshi's folder could not be kept: {e.Message}");
        }

        return GameInstall.Open(folder);
    }

    #region Windows of the system

    /// <summary>
    /// Shows <paramref name="text"/>; whether the player goes on.
    /// </summary>
    static bool Confirm(string text)
    {
        if (OperatingSystem.IsWindows()) return MessageBoxW(0, text, Title, OkCancel | IconInformation | SetForeground) == Ok;

        return Dialogs == "kdialog"
            ? Run("--title", Title, "--warningcontinuecancel", text) is not null
            : Run("--question", "--no-markup", "--title", Title, "--text", text) is not null;
    }

    /// <summary>
    /// The folder the player picks; null or empty for none.
    /// </summary>
    static string? Pick()
    {
        if (OperatingSystem.IsWindows()) return PickOnWindows();

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Dialogs == "kdialog"
            ? Run("--title", Title, "--getexistingdirectory", home)
            : Run("--file-selection", "--directory", "--title", Title, "--filename", home + "/");
    }

    /// <summary>
    /// The shell's folder window, which needs a thread of its own in a single-threaded apartment.
    /// </summary>
    static string? PickOnWindows()
    {
        if (!OperatingSystem.IsWindows()) return null;

        string? picked = null;
        var thread = new Thread(() => picked = BrowseForFolder());
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return picked;
    }

    /// <summary>
    /// Shows the shell's folder window on this thread.
    /// </summary>
    static unsafe string? BrowseForFolder()
    {
        Marshal.ThrowExceptionForHR(OleInitialize(0));
        char* name = stackalloc char[LongestPath];
        nint list;
        fixed (char* title = Title)
        {
            var info = new BrowseInfo { DisplayName = name, Title = title, Flags = OnlyFolders | NewDialogStyle };
            list = SHBrowseForFolderW(ref info);
        }

        string? path = list != 0 && SHGetPathFromIDListW(list, name) ? new string(name) : null;
        Marshal.FreeCoTaskMem(list);
        OleUninitialize();
        return path;
    }

    /// <summary>
    /// kdialog or zenity, whichever this desktop has; null for neither, or without a desktop.
    /// </summary>
    static string? ChooseDialogs()
    {
        if (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is null or "" && Environment.GetEnvironmentVariable("DISPLAY") is null or "") return null;

        bool kde = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.Contains("KDE", StringComparison.Ordinal) == true;
        string[] programs = kde ? ["kdialog", "zenity"] : ["zenity", "kdialog"];
        string[] folders = Environment.GetEnvironmentVariable("PATH")?.Split(':') ?? [];
        return programs.FirstOrDefault(program => folders.Any(folder => File.Exists(Path.Combine(folder, program))));
    }

    /// <summary>
    /// Runs <see cref="Dialogs"/> and waits for it: what it printed, or null when the player gave up.
    /// </summary>
    static string? Run(params string[] arguments)
    {
        try
        {
            using var shown = Process.Start(new ProcessStartInfo(Dialogs!, arguments) { RedirectStandardOutput = true });
            string answer = shown!.StandardOutput.ReadToEnd().Trim();
            shown.WaitForExit();
            return shown.ExitCode == 0 ? answer : null;
        }
        catch (Win32Exception e)
        {
            Console.Error.WriteLine($"kenshimo  {Dialogs}: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// <c>BROWSEINFOW</c>.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    unsafe struct BrowseInfo
    {
        /// <summary>
        /// The window over which it shows, and where it starts; none.
        /// </summary>
        public nint Owner, Root;

        /// <summary>
        /// Room for the folder's shown name, and the text over the list.
        /// </summary>
        public char* DisplayName, Title;

        /// <summary>
        /// The <c>BIF_</c> flags.
        /// </summary>
        public uint Flags;

        /// <summary>
        /// A callback and its value; none.
        /// </summary>
        public nint Callback, Value;

        /// <summary>
        /// The folder's picture, given back.
        /// </summary>
        public int Image;
    }

    /// <summary>
    /// The system's message box.
    /// </summary>
    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(nint owner, string text, string caption, uint type);

    /// <summary>
    /// The shell's folder window: the folder chosen, as an item list to free.
    /// </summary>
    [LibraryImport("shell32.dll")]
    private static partial nint SHBrowseForFolderW(ref BrowseInfo info);

    /// <summary>
    /// The path of an item list.
    /// </summary>
    [LibraryImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SHGetPathFromIDListW(nint list, char* path);

    /// <summary>
    /// Starts OLE on this thread, which the folder window needs.
    /// </summary>
    [LibraryImport("ole32.dll")]
    private static partial int OleInitialize(nint reserved);

    /// <summary>
    /// Ends it.
    /// </summary>
    [LibraryImport("ole32.dll")]
    private static partial void OleUninitialize();

    #endregion
}
