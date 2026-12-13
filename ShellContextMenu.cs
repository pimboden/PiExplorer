using System.Runtime.InteropServices;

namespace ImbotechConsulting.PiExplorer;

/// <summary>
/// The native Explorer context menu (the "Show more options" one: Open with, Send to, 7-Zip, Notepad++,
/// Properties...), with PiExplorer's own pane items merged in on top.
/// </summary>
internal static class ShellContextMenu
{
    /// <summary>One of our own entries; <c>null</c> in the list is a separator.</summary>
    public sealed record Item(string Text, Action Run, bool Enabled = true, bool IsDefault = false);

    private const uint ShellFirst = 1, ShellLast = 0x7FFF, OwnFirst = 0x8000;

    /// <param name="paths">Selected items (all in the same folder), or empty for the folder background.</param>
    /// <param name="folder">The folder whose background menu is shown when <paramref name="paths"/> is empty.</param>
    /// <param name="hideVerbs">Shell verbs to drop because one of our own items does the same thing.</param>
    /// <param name="interceptVerb">Gets the chosen shell verb first; return true if it was handled here.</param>
    public static void Show(IWin32Window owner, Point screen, IReadOnlyList<string> paths, string? folder,
        IReadOnlyList<Item?> own, ISet<string> hideVerbs, Func<string, bool> interceptVerb)
    {
        var hMenu = CreatePopupMenu();
        var pidls = new List<IntPtr>();
        IContextMenu? cm = null;
        using var host = new MenuHost();
        try
        {
            ApplyMenuTheme();

            // our own items first
            uint id = OwnFirst;
            uint? defaultId = null;
            foreach (var it in own)
            {
                if (it == null) { AppendMenuW(hMenu, MfSeparator, 0, null); continue; }
                AppendMenuW(hMenu, it.Enabled ? MfString : MfString | MfGrayed, id, it.Text.Replace("   ", "\t"));
                if (it.IsDefault) defaultId = id;
                id++;
            }

            // then whatever the shell (and every installed extension) adds
            cm = paths.Count > 0 ? ForItems(owner.Handle, paths, pidls) : folder is { Length: > 0 } ? ForBackground(owner.Handle, folder, pidls) : null;
            if (cm != null)
            {
                var before = GetMenuItemCount(hMenu);
                if (before > 0) AppendMenuW(hMenu, MfSeparator, 0, null);
                var flags = CmfExplore | CmfCanRename | ((Control.ModifierKeys & Keys.Shift) != 0 ? CmfExtendedVerbs : 0);
                if (cm.QueryContextMenu(hMenu, (uint)GetMenuItemCount(hMenu), ShellFirst, ShellLast, flags) >= 0)
                {
                    RemoveVerbs(hMenu, cm, hideVerbs);
                    TidySeparators(hMenu);
                    host.Cm2 = cm as IContextMenu2;
                    host.Cm3 = cm as IContextMenu3;
                }
            }
            if (defaultId is { } d) SetMenuDefaultItem(hMenu, d, 0);

            var cmd = (uint)TrackPopupMenuEx(hMenu, TpmReturnCmd | TpmRightButton, screen.X, screen.Y, host.Handle, IntPtr.Zero);
            if (cmd == 0) return;

            if (cmd >= OwnFirst)
            {
                var chosen = own.Where(i => i != null).ElementAtOrDefault((int)(cmd - OwnFirst));
                chosen?.Run();
            }
            else if (cm != null)
            {
                var verb = GetVerb(cm, cmd - ShellFirst);
                if (verb != null && interceptVerb(verb)) return;
                Invoke(cm, cmd - ShellFirst, owner.Handle, folder ?? Path.GetDirectoryName(paths[0]), screen);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException)
        {
            // a broken shell extension must not take the app down
        }
        finally
        {
            DestroyMenu(hMenu);
            host.Cm2 = null; host.Cm3 = null;
            if (cm != null) Marshal.ReleaseComObject(cm);
            foreach (var p in pidls) Marshal.FreeCoTaskMem(p);
        }
    }

    // ---------------------------------------------------------------- getting the IContextMenu

    private static IContextMenu? ForItems(IntPtr hwnd, IReadOnlyList<string> paths, List<IntPtr> pidls)
    {
        foreach (var p in paths)
        {
            if (SHParseDisplayName(p, IntPtr.Zero, out var pidl, 0, out _) != 0 || pidl == IntPtr.Zero) return null;
            pidls.Add(pidl);
        }
        var iidFolder = typeof(IShellFolder).GUID;
        if (SHBindToParent(pidls[0], ref iidFolder, out var pFolder, out _) != 0) return null;
        var parent = (IShellFolder)Marshal.GetObjectForIUnknown(pFolder);
        Marshal.Release(pFolder);
        try
        {
            var children = pidls.Select(ILFindLastID).ToArray();
            var iidMenu = typeof(IContextMenu).GUID;
            parent.GetUIObjectOf(hwnd, (uint)children.Length, children, ref iidMenu, IntPtr.Zero, out var pMenu);
            return Wrap(pMenu);
        }
        finally { Marshal.ReleaseComObject(parent); }
    }

    private static IContextMenu? ForBackground(IntPtr hwnd, string folder, List<IntPtr> pidls)
    {
        if (SHParseDisplayName(folder, IntPtr.Zero, out var pidl, 0, out _) != 0 || pidl == IntPtr.Zero) return null;
        pidls.Add(pidl);
        if (SHGetDesktopFolder(out var pDesktop) != 0) return null;
        var desktop = (IShellFolder)Marshal.GetObjectForIUnknown(pDesktop);
        Marshal.Release(pDesktop);
        IShellFolder? target = null;
        try
        {
            var iidFolder = typeof(IShellFolder).GUID;
            desktop.BindToObject(pidl, IntPtr.Zero, ref iidFolder, out var pTarget);
            target = (IShellFolder)Marshal.GetObjectForIUnknown(pTarget);
            Marshal.Release(pTarget);
            var iidMenu = typeof(IContextMenu).GUID;
            target.CreateViewObject(hwnd, ref iidMenu, out var pMenu);
            return Wrap(pMenu);
        }
        finally
        {
            if (target != null) Marshal.ReleaseComObject(target);
            Marshal.ReleaseComObject(desktop);
        }
    }

    private static IContextMenu? Wrap(IntPtr p)
    {
        if (p == IntPtr.Zero) return null;
        var cm = (IContextMenu)Marshal.GetObjectForIUnknown(p);
        Marshal.Release(p);
        return cm;
    }

    // ---------------------------------------------------------------- menu helpers

    private static string? GetVerb(IContextMenu cm, uint offset)
    {
        var buf = Marshal.AllocHGlobal(1024);
        try
        {
            Marshal.WriteInt16(buf, 0);
            return cm.GetCommandString((UIntPtr)offset, GcsVerbW, IntPtr.Zero, buf, 512) == 0 ? Marshal.PtrToStringUni(buf) : null;
        }
        catch (Exception) { return null; } // some extensions throw instead of returning E_NOTIMPL
        finally { Marshal.FreeHGlobal(buf); }
    }

    private static void RemoveVerbs(IntPtr hMenu, IContextMenu cm, ISet<string> verbs)
    {
        if (verbs.Count == 0) return;
        for (var pos = GetMenuItemCount(hMenu) - 1; pos >= 0; pos--)
        {
            var id = GetMenuItemID(hMenu, pos);
            if (id < ShellFirst || id > ShellLast) continue;
            if (GetVerb(cm, id - ShellFirst) is { } v && verbs.Contains(v)) DeleteMenu(hMenu, (uint)pos, MfByPosition);
        }
    }

    /// <summary>Drops leading, trailing and doubled separators left behind by removed items.</summary>
    private static void TidySeparators(IntPtr hMenu)
    {
        var prevSep = true; // a separator at the very top is dropped too
        for (var pos = 0; pos < GetMenuItemCount(hMenu);)
        {
            var sep = (GetMenuState(hMenu, (uint)pos, MfByPosition) & MfSeparator) != 0 && GetSubMenu(hMenu, pos) == IntPtr.Zero;
            if (sep && prevSep) { DeleteMenu(hMenu, (uint)pos, MfByPosition); continue; }
            prevSep = sep;
            pos++;
        }
        var last = GetMenuItemCount(hMenu) - 1;
        if (last >= 0 && (GetMenuState(hMenu, (uint)last, MfByPosition) & MfSeparator) != 0 && GetSubMenu(hMenu, last) == IntPtr.Zero)
            DeleteMenu(hMenu, (uint)last, MfByPosition);
    }

    private static void Invoke(IContextMenu cm, uint offset, IntPtr hwnd, string? dir, Point at)
    {
        var mask = CmicMaskUnicode | CmicMaskPtInvoke;
        if ((Control.ModifierKeys & Keys.Control) != 0) mask |= CmicMaskControlDown;
        if ((Control.ModifierKeys & Keys.Shift) != 0) mask |= CmicMaskShiftDown;
        var info = new CmInvokeCommandInfoEx
        {
            cbSize = Marshal.SizeOf<CmInvokeCommandInfoEx>(),
            fMask = mask,
            hwnd = hwnd,
            lpVerb = (IntPtr)offset,
            lpVerbW = (IntPtr)offset,
            lpDirectory = dir,
            lpDirectoryW = dir,
            nShow = 1, // SW_SHOWNORMAL
            ptInvoke = at,
        };
        cm.InvokeCommand(ref info);
    }

    /// <summary>Native menus are only dark when the process asks for it (undocumented uxtheme exports).</summary>
    private static void ApplyMenuTheme()
    {
        try
        {
#pragma warning disable WFO5001
            SetPreferredAppMode(Application.IsDarkModeEnabled ? 2 /* ForceDark */ : 3 /* ForceLight */);
#pragma warning restore WFO5001
            FlushMenuThemes();
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { }
    }

    /// <summary>Owner window of the popup: forwards the messages that fill "Send to"/"Open with" and draw icons.</summary>
    private sealed class MenuHost : NativeWindow, IDisposable
    {
        public IContextMenu2? Cm2;
        public IContextMenu3? Cm3;

        public MenuHost() => CreateHandle(new CreateParams());

        protected override void WndProc(ref Message m)
        {
            const int WmInitMenuPopup = 0x117, WmDrawItem = 0x2B, WmMeasureItem = 0x2C, WmMenuChar = 0x120;
            if (m.Msg is WmInitMenuPopup or WmDrawItem or WmMeasureItem or WmMenuChar)
            {
                try
                {
                    if (Cm3 != null && Cm3.HandleMenuMsg2((uint)m.Msg, m.WParam, m.LParam, out var r) == 0)
                    {
                        m.Result = r;
                        return;
                    }
                    if (Cm2 != null && m.Msg != WmMenuChar && Cm2.HandleMenuMsg((uint)m.Msg, m.WParam, m.LParam) == 0)
                    {
                        m.Result = m.Msg == WmInitMenuPopup ? IntPtr.Zero : 1;
                        return;
                    }
                }
                catch (Exception) { /* misbehaving extension */ }
            }
            base.WndProc(ref m);
        }

        public void Dispose() => DestroyHandle();
    }

    // ---------------------------------------------------------------- interop

    private const uint MfString = 0, MfGrayed = 1, MfSeparator = 0x800, MfByPosition = 0x400;
    private const uint TpmReturnCmd = 0x100, TpmRightButton = 0x2;
    private const uint CmfExplore = 0x4, CmfCanRename = 0x10, CmfExtendedVerbs = 0x100;
    private const uint GcsVerbW = 4;
    private const uint CmicMaskUnicode = 0x4000, CmicMaskShiftDown = 0x10000000, CmicMaskControlDown = 0x40000000, CmicMaskPtInvoke = 0x20000000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CmInvokeCommandInfoEx
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        [MarshalAs(UnmanagedType.LPStr)] public string? lpParameters;
        [MarshalAs(UnmanagedType.LPStr)] public string? lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.LPStr)] public string? lpTitle;
        public IntPtr lpVerbW;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpParametersW;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpDirectoryW;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpTitleW;
        public Point ptInvoke;
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        void ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr pchEaten, out IntPtr ppidl, IntPtr pdwAttributes);
        void EnumObjects(IntPtr hwnd, uint flags, out IntPtr ppenum);
        void BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        void BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        void CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
        void GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint rgfInOut);
        void GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);
    }

    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CmInvokeCommandInfoEx pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CmInvokeCommandInfoEx pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
        [PreserveSig] int InvokeCommand(ref CmInvokeCommandInfoEx pici);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
        [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
        [PreserveSig] int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr plResult);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);
    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr ppidlLast);
    [DllImport("shell32.dll")]
    private static extern int SHGetDesktopFolder(out IntPtr ppshf);
    [DllImport("shell32.dll")]
    private static extern IntPtr ILFindLastID(IntPtr pidl);

    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr hMenu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, uint uIdNewItem, string? lpNewItem);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr hMenu);
    [DllImport("user32.dll")] private static extern uint GetMenuItemID(IntPtr hMenu, int nPos);
    [DllImport("user32.dll")] private static extern uint GetMenuState(IntPtr hMenu, uint uId, uint uFlags);
    [DllImport("user32.dll")] private static extern IntPtr GetSubMenu(IntPtr hMenu, int nPos);
    [DllImport("user32.dll")] private static extern bool DeleteMenu(IntPtr hMenu, uint uPosition, uint uFlags);
    [DllImport("user32.dll")] private static extern bool SetMenuDefaultItem(IntPtr hMenu, uint uItem, uint fByPos);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport("uxtheme.dll", EntryPoint = "#135")] private static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] private static extern void FlushMenuThemes();
}
