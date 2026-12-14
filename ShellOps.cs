using System.Runtime.InteropServices;

namespace ImbotechConsulting.PiExplorer;

/// <summary>Options shared by all panes.</summary>
internal static class AppOptions
{
    public static bool FoldersOpenInNewPane = true;
    public static bool ShowHidden = false;
}

internal static class TerminalLauncher
{
    /// <summary>
    /// Opens Windows Terminal in <paramref name="folder"/> using the user's default profile
    /// (PowerShell, cmd, Git Bash, WSL...), so bash-based profiles work too. Falls back to cmd.exe.
    /// </summary>
    public static void Open(string folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("wt.exe") { WorkingDirectory = folder, UseShellExecute = false };
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add(folder); // ArgumentList handles quoting, incl. drive roots like C:\
            System.Diagnostics.Process.Start(psi)?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Windows Terminal not installed
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe") { WorkingDirectory = folder, UseShellExecute = true })?.Dispose();
        }
    }
}

/// <summary>Native Explorer copy/move/delete (progress dialog, conflict prompts, recycle bin).</summary>
internal static class ShellOps
{
    private const uint FoMove = 1, FoCopy = 2, FoDelete = 3;
    private const ushort FofRenameoncollision = 0x8, FofAllowundo = 0x40, FofNoconfirmmkdir = 0x200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Shfileopstruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref Shfileopstruct op);

    private static bool Run(uint func, IEnumerable<string> src, string? dest, ushort flags, IntPtr hwnd)
    {
        var op = new Shfileopstruct
        {
            hwnd = hwnd,
            wFunc = func,
            pFrom = string.Join("\0", src) + "\0\0",
            pTo = dest == null ? null : dest + "\0\0",
            fFlags = flags,
        };
        return SHFileOperationW(ref op) == 0 && op.fAnyOperationsAborted == 0;
    }

    /// <param name="renameOnCollision">Like Explorer pasting into the same folder: "name - Copy" instead of a conflict prompt.</param>
    public static bool Copy(IEnumerable<string> src, string destDir, IntPtr hwnd, bool renameOnCollision = false) =>
        Run(FoCopy, src, destDir, (ushort)(FofAllowundo | FofNoconfirmmkdir | (renameOnCollision ? FofRenameoncollision : 0)), hwnd);

    public static bool Move(IEnumerable<string> src, string destDir, IntPtr hwnd) =>
        Run(FoMove, src, destDir, FofAllowundo | FofNoconfirmmkdir, hwnd);

    public static bool Delete(IEnumerable<string> src, IntPtr hwnd) =>
        Run(FoDelete, src, null, FofAllowundo, hwnd);
}

/// <summary>Shared small-icon list backed by the shell's icons.</summary>
internal static class IconCache
{
    public static readonly ImageList List = new() { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(16, 16) };
    private static readonly Dictionary<string, int> Map = new();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Shfileinfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attrs, ref Shfileinfo info, uint size, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr h);

    public static int Get(string fullPath, bool isDir, bool isDrive, bool real = false)
    {
        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        var unique = isDrive || (!isDir && ext is ".exe" or ".lnk" or ".ico" or ".msi" or "");
        var key = real ? "real:" + fullPath : isDrive ? "drive:" + fullPath : isDir ? "\0dir" : unique ? fullPath : ext;
        if (Map.TryGetValue(key, out var idx)) return idx;

        var info = new Shfileinfo();
        uint flags = 0x100 | 0x1; // ICON | SMALLICON
        uint attrs = 0;
        if (!real && (!unique || (isDir && !isDrive)))
        {
            flags |= 0x10; // USEFILEATTRIBUTES
            attrs = isDir ? 0x10u : 0x80u;
        }
        SHGetFileInfo(fullPath, attrs, ref info, (uint)Marshal.SizeOf<Shfileinfo>(), flags);
        return Add(key, info.hIcon);
    }

    private static int Add(string key, IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero) { Map[key] = -1; return -1; }
        using (var ic = Icon.FromHandle(hIcon)) List.Images.Add(ic);
        DestroyIcon(hIcon);
        return Map[key] = List.Images.Count - 1;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Shstockiconinfo
    {
        public uint cbSize;
        public IntPtr hIcon;
        public int iSysImageIndex;
        public int iIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szPath;
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetStockIconInfo(uint siid, uint flags, ref Shstockiconinfo info);

    /// <summary>
    /// Generic icon for a drive type, without touching the drive (the shell's real icon lookup can block for
    /// a long time on a disconnected network drive).
    /// </summary>
    public static int DriveStock(DriveType type, bool offline = false)
    {
        uint siid = offline && type == DriveType.Network ? 10u // SIID_DRIVENETDISABLED
            : type switch
            {
                DriveType.Network => 9u,     // SIID_DRIVENET
                DriveType.CDRom => 11u,      // SIID_DRIVECD
                DriveType.Removable => 7u,   // SIID_DRIVEREMOVE
                DriveType.Ram => 12u,        // SIID_DRIVERAM
                _ => 8u,                     // SIID_DRIVEFIXED
            };
        var key = "stock:" + siid;
        if (Map.TryGetValue(key, out var idx)) return idx;
        var info = new Shstockiconinfo { cbSize = (uint)Marshal.SizeOf<Shstockiconinfo>() };
        SHGetStockIconInfo(siid, 0x100 | 0x1, ref info); // ICON | SMALLICON
        return Add(key, info.hIcon);
    }
}

/// <summary>What a background probe found out about one drive.</summary>
internal sealed record DriveState(string Name, DriveType Type, bool Ready, string Label, long Free);

/// <summary>
/// Drive status without blocking the UI: <see cref="DriveInfo.IsReady"/> on a disconnected network drive can take
/// 20+ seconds (SMB timeout), so every query runs on the thread pool. Drives that answered "not ready" are remembered,
/// so opening one can be refused at once instead of hanging again.
/// </summary>
internal static class Drives
{
    private static readonly Dictionary<string, Task<DriveState>> Running = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, DriveState> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Result of the last finished probe of this drive, if any (shown at once while a new probe runs).</summary>
    public static DriveState? LastKnown(string name)
    {
        lock (Running) return Known.GetValueOrDefault(name);
    }

    /// <summary>Drive letters and types only: both come straight from the OS and never wait on the drive.</summary>
    public static List<DriveInfo> List() => DriveInfo.GetDrives().ToList();

    /// <summary>Probes the drive off the UI thread; a probe already running for it is shared, not repeated.</summary>
    public static Task<DriveState> ProbeAsync(DriveInfo d)
    {
        lock (Running)
        {
            if (Running.TryGetValue(d.Name, out var t)) return t;
            t = Task.Run(() => Probe(d));
            Running[d.Name] = t;
            t.ContinueWith(done =>
            {
                lock (Running)
                {
                    Running.Remove(d.Name);
                    Known[d.Name] = done.Result;
                }
            }, TaskContinuationOptions.ExecuteSynchronously);
            return t;
        }
    }

    private static DriveState Probe(DriveInfo d)
    {
        try
        {
            if (!d.IsReady) return new(d.Name, d.DriveType, false, "", 0);
            string label = "";
            long free = 0;
            try { label = d.VolumeLabel; } catch { }
            try { free = d.AvailableFreeSpace; } catch { }
            return new(d.Name, d.DriveType, true, label, free);
        }
        catch { return new(d.Name, d.DriveType, false, "", 0); }
    }

    /// <summary>True when <paramref name="path"/> is on a drive whose last probe said it is not ready.</summary>
    public static bool IsKnownOffline(string path)
    {
        string? root;
        try { root = Path.GetPathRoot(path); } catch { return false; }
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\")) return false;
        lock (Running) return Known.TryGetValue(root.EndsWith('\\') ? root : root + "\\", out var s) && !s.Ready;
    }

    /// <summary>"Local Disk" / "Network drive" / ... for a drive without a volume label.</summary>
    public static string TypeLabel(DriveType t) => t switch
    {
        DriveType.Network => Loc.T("drive.network"),
        DriveType.Fixed => Loc.T("drive.local"),
        _ => Loc.T("drive.generic"),
    };

    /// <summary>Display name like Explorer's: "Windows (C:)"; the volume label once known, else the drive type.</summary>
    public static string DisplayName(DriveInfo d, DriveState? s) =>
        $"{(s is { Ready: true, Label.Length: > 0 } ? s.Label : TypeLabel(d.DriveType))} ({d.Name.TrimEnd('\\')})";
}
