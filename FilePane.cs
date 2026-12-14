using System.Collections;
using System.Diagnostics;

namespace ImbotechConsulting.PiExplorer;

internal sealed record Entry(string FullPath, string Name, bool IsDir, long Size, DateTime Modified, bool IsDrive = false);

/// <summary>One folder view: path bar + file list. Many of these sit side by side.</summary>
internal sealed class FilePane : UserControl
{
    public event Action<FilePane, string>? OpenInNewPane;
    public event Action<FilePane>? CloseRequested;
    public event Action<FilePane>? Activated;
    public event Action<FilePane>? CopyToOther;
    public event Action<FilePane>? MoveToOther;
    public event Action? FilesChanged;
    public event Action<FilePane, FilePane>? PaneDropped;   // (dragged pane, pane it was dropped on)
    public event Action<FilePane>? NameRequested;           // user wants to (re)name this pane
    public event Action<FilePane, bool>? CloseOthersRequested; // (pane to keep, only those to its right)
    /// <summary>Set by the host: this pane's (index, total pane count), used to enable the close items.</summary>
    public Func<FilePane, (int Index, int Count)>? PanePosition;

    private const string PaneFormat = "PiExplorer.Pane";
    private static FilePane? _dragging;
    private bool _dropHover;

    private readonly Label _grip = new()
    {
        Text = "", Font = Glyphs.MakeFont(10f), Width = 24, Height = 24, Margin = new Padding(1, 3, 0, 3),
        TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.SizeAll,
    };

    private readonly ToolTip _gripTip = new();
    private readonly TextBox _path = new() { Dock = DockStyle.Fill };
    private readonly Button _back = MakeButton("\uE72B", "Back (Alt+Left)");
    private readonly Button _up = MakeButton("\uE74A", "Up one folder (Backspace)");
    private readonly Button _refresh = MakeButton("\uE72C", "Refresh");
    private readonly Button _newPane = MakeButton("\uE710", "Duplicate this pane");
    private readonly Button _close = MakeButton("\uE711", "Close pane (Ctrl+W)");
    private readonly ListView _list = new();
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 20, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TableLayoutPanel _bar = new() { Dock = DockStyle.Top, Height = 30, ColumnCount = 7, RowCount = 1 };
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 300 };
    private readonly Stack<string> _history = new();
    private readonly ItemSorter _sorter = new();
    private FileSystemWatcher? _watcher;
    private bool _editing, _historyReady;

    public string CurrentPath { get; private set; } = "";   // "" = This PC (drive list)
    private bool _active, _target;

    // optional user-given name, shown as a title strip above the path bar (hidden when empty)
    private readonly Label _title = new()
    {
        Dock = DockStyle.Top, Height = 22, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        Padding = new Padding(6, 0, 0, 0), Visible = false, UseMnemonic = false,
    };
    private readonly ContextMenuStrip _nameMenu = new();
    private readonly ToolStripMenuItem _nameItem = new(), _unnameItem = new(), _closeRightItem = new(), _closeOthersItem = new();
    private string _paneName = "";

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string PaneName
    {
        get => _paneName;
        set
        {
            _paneName = value?.Trim() ?? "";
            _title.Text = _paneName;
            _title.Visible = _paneName.Length > 0;
            _gripTip.SetToolTip(_title, _paneName);
        }
    }

    /// <summary>Relative width of this pane among its siblings (only the ratio between panes matters).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float Weight { get; set; } = 1f;

    /// <summary>Narrowest width (px) at which the toolbar buttons still fit next to a usable path box.</summary>
    public int MinimumPaneWidth
    {
        get
        {
            var buttons = _bar.Controls.Cast<Control>().Where(c => c != _path).Sum(c => c.Width + c.Margin.Horizontal);
            return Math.Max(MinimumSize.Width, buttons + _bar.Padding.Horizontal + Padding.Horizontal + LogicalToDeviceUnits(80));
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsActive { get => _active; set { _active = value; UpdateColors(); } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsTarget { get => _target; set { _target = value; UpdateColors(); } }

    public IReadOnlyList<string> SelectedPaths => _list.SelectedItems.Cast<ListViewItem>()
        .Select(i => (Entry)i.Tag!).Where(e => !e.IsDrive).Select(e => e.FullPath).ToList();

    private static Button MakeButton(string text, string tip)
    {
        var b = new Button
        {
            Text = text, Width = 28, Height = 24, Margin = new Padding(1, 2, 1, 2),
            Font = Glyphs.MakeFont(10f), FlatStyle = FlatStyle.System, TabStop = false,
        };
        var tt = new ToolTip();
        tt.SetToolTip(b, tip);
        b.Tag = tt;
        return b;
    }

    public FilePane()
    {
        MinimumSize = new Size(160, 100);

        for (var i = 0; i < 7; i++)
            _bar.ColumnStyles.Add(i == 4 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        _bar.Controls.Add(_grip, 0, 0);
        _bar.Controls.Add(_back, 1, 0);
        _bar.Controls.Add(_up, 2, 0);
        _bar.Controls.Add(_refresh, 3, 0);
        _path.Margin = new Padding(2, 4, 2, 2);
        _bar.Controls.Add(_path, 4, 0);
        _bar.Controls.Add(_newPane, 5, 0);
        _bar.Controls.Add(_close, 6, 0);
        // tooltips are set in ApplyLanguage()

        // drag the grip onto another pane to reorder
        var gripDown = Point.Empty;
        _grip.MouseDown += (_, e) => { gripDown = e.Location; Activated?.Invoke(this); };
        _grip.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (Math.Abs(e.X - gripDown.X) + Math.Abs(e.Y - gripDown.Y) < 5) return;
            _dragging = this;
            try { _grip.DoDragDrop(new DataObject(PaneFormat, "pane"), DragDropEffects.Move); }
            finally { _dragging = null; }
        };
        // naming: double-click the grip or the title, or right-click either for the menu
        _title.Font = new Font(Font, FontStyle.Bold);
        _nameItem.Click += (_, _) => NameRequested?.Invoke(this);
        _unnameItem.Click += (_, _) => PaneName = "";
        _closeRightItem.Click += (_, _) => CloseOthersRequested?.Invoke(this, true);
        _closeOthersItem.Click += (_, _) => CloseOthersRequested?.Invoke(this, false);
        _nameMenu.Items.AddRange(new ToolStripItem[] { _nameItem, _unnameItem, new ToolStripSeparator(), _closeRightItem, _closeOthersItem });
        _nameMenu.Opening += (_, _) =>
        {
            _unnameItem.Visible = _paneName.Length > 0;
            var (index, count) = PanePosition?.Invoke(this) ?? (0, 1);
            _closeRightItem.Enabled = index < count - 1;
            _closeOthersItem.Enabled = count > 1;
        };
        _grip.ContextMenuStrip = _title.ContextMenuStrip = _nameMenu;
        _grip.DoubleClick += (_, _) => NameRequested?.Invoke(this);
        _title.DoubleClick += (_, _) => NameRequested?.Invoke(this);
        _title.MouseDown += (_, _) => Activated?.Invoke(this);

        foreach (var c in new Control[] { _bar, _status, _path, _grip, _title })
        {
            c.AllowDrop = true;
            c.DragEnter += OnPaneDrag;
            c.DragOver += OnPaneDrag;
            c.DragLeave += (_, _) => SetDropHover(false);
            c.DragDrop += OnPaneDrop;
        }
        _list.DragLeave += (_, _) => SetDropHover(false);

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = true;
        _list.LabelEdit = true;
        _list.HideSelection = false;
        _list.AllowDrop = true;
        _list.SmallImageList = IconCache.List;
        _list.ListViewItemSorter = _sorter;
        _list.Columns.Add(Loc.T("col.name"), 220);
        _list.Columns.Add(Loc.T("col.size"), 75, HorizontalAlignment.Right);
        _list.Columns.Add(Loc.T("col.modified"), 125);

        Controls.Add(_list);
        Controls.Add(_status);
        Controls.Add(_bar);
        Controls.Add(_title); // added after the bar = docked above it
        UpdateColors();

        // navigation
        _back.Click += (_, _) => GoBack();
        _up.Click += (_, _) => GoUp();
        _refresh.Click += (_, _) => Refresh();
        _newPane.Click += (_, _) => OpenInNewPane?.Invoke(this, CurrentPath);
        _close.Click += (_, _) => CloseRequested?.Invoke(this);
        _path.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (!Navigate(_path.Text)) _path.Text = CurrentPath;
                _list.Focus();
            }
            else if (e.KeyCode == Keys.Escape) { _path.Text = CurrentPath; _list.Focus(); }
        };

        // activation
        _list.GotFocus += (_, _) => Activated?.Invoke(this);
        _list.MouseDown += (_, _) => Activated?.Invoke(this);
        _path.GotFocus += (_, _) => Activated?.Invoke(this);
        _path.Enter += (_, _) => _path.SelectAll();

        // list behaviour
        _list.ColumnClick += (_, e) => { _sorter.Toggle(e.Column); _list.Sort(); };
        _list.SelectedIndexChanged += (_, _) => UpdateStatus();
        _list.ItemActivate += (_, _) => OpenSelected(!AppOptions.FoldersOpenInNewPane);
        _list.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Middle && _list.GetItemAt(e.X, e.Y) is { Tag: Entry { IsDir: true } d })
                OpenInNewPane?.Invoke(this, d.FullPath);
            else if (e.Button == MouseButtons.Right) ShowContextMenu(e.Location);
        };
        _list.KeyDown += OnListKeyDown;
        _list.BeforeLabelEdit += (_, e) =>
        {
            if (_list.Items[e.Item].Tag is Entry { IsDrive: true }) e.CancelEdit = true; else _editing = true;
        };
        _list.AfterLabelEdit += OnAfterLabelEdit;

        // drag & drop (drop onto a pane = copy there; hold Shift to move)
        _list.ItemDrag += (_, _) =>
        {
            var paths = SelectedPaths;
            if (paths.Count > 0)
                _list.DoDragDrop(new DataObject(DataFormats.FileDrop, paths.ToArray()), DragDropEffects.Copy | DragDropEffects.Move);
        };
        _list.DragEnter += OnDrag;
        _list.DragOver += OnDrag;
        _list.DragDrop += OnDrop;

        // auto refresh when the folder changes on disk
        _debounce.Tick += (_, _) => { _debounce.Stop(); if (!_editing) Refresh(); };

        Loc.Changed += OnLanguageChanged;
        ApplyLanguage();
    }

    private void OnLanguageChanged()
    {
        ApplyLanguage();
        Refresh(); // re-reads the folder: "This PC", item counts, "free" etc.
    }

    private void ApplyLanguage()
    {
        void Tip(Button b, string key) => ((ToolTip)b.Tag!).SetToolTip(b, Loc.T(key));
        Tip(_back, "pane.back"); Tip(_up, "pane.up"); Tip(_refresh, "pane.refresh");
        Tip(_newPane, "pane.dup"); Tip(_close, "tb.closepane");
        _gripTip.SetToolTip(_grip, Loc.T("pane.grip"));
        _nameItem.Text = Loc.T("pane.name");
        _unnameItem.Text = Loc.T("pane.unname");
        _closeRightItem.Text = Loc.T("pane.closeright");
        _closeOthersItem.Text = Loc.T("pane.closeothers");
        _list.Columns[0].Text = Loc.T("col.name");
        _list.Columns[1].Text = Loc.T("col.size");
        _list.Columns[2].Text = Loc.T("col.modified");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Loc.Changed -= OnLanguageChanged; _watcher?.Dispose(); _debounce.Dispose(); _nameMenu.Dispose(); }
        base.Dispose(disposing);
    }

    public void FocusList() => _list.Focus();

    private void OnPaneDrag(object? s, DragEventArgs e)
    {
        var ok = e.Data?.GetDataPresent(PaneFormat) == true && _dragging != null && _dragging != this;
        e.Effect = ok ? DragDropEffects.Move : DragDropEffects.None;
        SetDropHover(ok);
    }

    private void OnPaneDrop(object? s, DragEventArgs e)
    {
        SetDropHover(false);
        if (e.Data?.GetDataPresent(PaneFormat) != true || _dragging == null || _dragging == this) return;
        var dragged = _dragging;
        BeginInvoke(() => PaneDropped?.Invoke(dragged, this));
    }

    private void SetDropHover(bool on) { if (_dropHover != on) { _dropHover = on; UpdateColors(); } }

    private void UpdateColors()
    {
#pragma warning disable WFO5001
        var dark = Application.IsDarkModeEnabled;
#pragma warning restore WFO5001
        _bar.BackColor = _dropHover ? (dark ? Color.FromArgb(52, 96, 40) : Color.FromArgb(196, 232, 170))
            : _active ? (dark ? Color.FromArgb(34, 74, 124) : Color.FromArgb(173, 214, 255))
            : _target ? (dark ? Color.FromArgb(120, 84, 24) : Color.FromArgb(255, 226, 170))
            : SystemColors.Control;
        _status.BackColor = _title.BackColor = _bar.BackColor;
    }

    // ---------------------------------------------------------------- navigation

    public bool Navigate(string path)
    {
        path = path.Trim().Trim('"');
        if (path.Length > 0)
        {
            try
            {
                if (path.Length == 2 && path[1] == ':') path += "\\";
                path = Path.GetFullPath(path);
            }
            catch { return false; }
            if (Drives.IsKnownOffline(path)) // Directory.Exists would block for the network timeout again
            {
                try { _ = Drives.ProbeAsync(new DriveInfo(path)); } catch { } // re-check in the background: may be reconnected by the next try
                MessageBox.Show(this, Loc.T("err.driveoffline", Path.GetPathRoot(path) ?? path), "PiExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!Directory.Exists(path))
            {
                MessageBox.Show(this, Loc.T("err.nofolder", path), "PiExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }
        var old = CurrentPath;
        if (!LoadDir(path, null)) return false;
        if (old != path && _historyReady) _history.Push(old);
        _historyReady = true;
        return true;
    }

    private void GoBack() { if (_history.Count > 0) LoadDir(_history.Pop(), null); }

    private void GoUp()
    {
        if (CurrentPath.Length == 0) return;
        var parent = Directory.GetParent(CurrentPath);
        Navigate(parent?.FullName ?? "");
    }

    public new void Refresh() => LoadDir(CurrentPath, null);

    private bool LoadDir(string path, string? selectName)
    {
        var entries = new List<Entry>();
        var drives = new Dictionary<string, DriveInfo>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (path.Length == 0)
            {
                // never ask a drive anything here: a disconnected network drive blocks for 20+ s.
                // Label, free space and icon come from the last probe (if any) and are refreshed in the background.
                foreach (var d in Drives.List())
                {
                    drives[d.Name] = d;
                    entries.Add(DriveEntry(d, Drives.LastKnown(d.Name)));
                }
            }
            else
            {
                var di = new DirectoryInfo(path);
                foreach (var f in di.EnumerateFileSystemInfos())
                {
                    if (!AppOptions.ShowHidden && (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    var dir = (f.Attributes & FileAttributes.Directory) != 0;
                    entries.Add(new Entry(f.FullName, f.Name, dir, dir ? 0 : ((FileInfo)f).Length, f.LastWriteTime));
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            if (path != CurrentPath) { MessageBox.Show(this, ex.Message, "PiExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
            // current folder vanished: climb to nearest existing parent
            return LoadDir(Directory.GetParent(path)?.FullName ?? "", null);
        }

        // drives are matched by path: their display name changes once the volume label is known
        var keep = selectName != null ? new HashSet<string> { selectName }
            : _list.SelectedItems.Cast<ListViewItem>().Select(i => i.Tag is Entry { IsDrive: true } d ? d.FullPath : i.Text)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var top = _list.TopItem?.Index ?? 0;

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var e in entries)
        {
            var item = new ListViewItem(e.Name) { Tag = e };
            item.SubItems.Add("");
            item.SubItems.Add("");
            if (e.IsDrive) ApplyDrive(item, drives[e.FullPath], Drives.LastKnown(e.FullPath));
            else
            {
                item.ImageIndex = IconCache.Get(e.FullPath, e.IsDir, false);
                item.SubItems[1].Text = e.IsDir ? "" : FormatSize(e.Size);
                item.SubItems[2].Text = e.Modified.ToString("yyyy-MM-dd HH:mm");
            }
            item.Selected = keep.Contains(e.IsDrive ? e.FullPath : e.Name);
            _list.Items.Add(item);
        }
        _list.Sort();
        if (path == CurrentPath && top < _list.Items.Count) _list.TopItem = _list.Items[top];
        _list.EndUpdate();

        CurrentPath = path;
        _path.Text = path.Length == 0 ? Loc.T("thispc") : path;
        SetupWatcher(path);
        UpdateStatus();
        var gen = ++_loadGen;
        foreach (var d in drives.Values) _ = UpdateDriveAsync(d, gen);
        return true;
    }

    private int _loadGen; // bumped on every load, so a late drive probe never touches a list that was reloaded since

    private static Entry DriveEntry(DriveInfo d, DriveState? s) =>
        new(d.Name, $"{d.Name.TrimEnd('\\')}  ({(s is { Ready: true, Label.Length: > 0 } ? s.Label : Drives.TypeLabel(d.DriveType))})",
            true, s?.Free ?? 0, DateTime.MinValue, true);

    /// <summary>Shows what is known about a drive: free space and real icon when ready, "not available" when not, else nothing yet.</summary>
    private static void ApplyDrive(ListViewItem item, DriveInfo d, DriveState? s)
    {
        var e = DriveEntry(d, s);
        item.Tag = e;
        item.Text = e.Name;
        item.ImageIndex = s is { Ready: true } ? IconCache.Get(d.Name, true, true) : IconCache.DriveStock(d.DriveType, s != null);
        item.SubItems[1].Text = s == null ? "" : s.Ready ? FormatSize(s.Free) + " " + Loc.T("size.free") : Loc.T("drive.offline");
        item.ForeColor = s is { Ready: false } ? SystemColors.GrayText : SystemColors.WindowText;
    }

    private async Task UpdateDriveAsync(DriveInfo d, int gen)
    {
        DriveState s;
        try { s = await Drives.ProbeAsync(d); } catch { return; }
        // back on the UI thread; skip if the pane was closed or reloaded meanwhile
        if (IsDisposed || gen != _loadGen) return;
        var item = _list.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Tag is Entry { IsDrive: true } e
            && string.Equals(e.FullPath, d.Name, StringComparison.OrdinalIgnoreCase));
        if (item != null) ApplyDrive(item, d, s);
    }

    private void SetupWatcher(string path)
    {
        _watcher?.Dispose();
        _watcher = null;
        if (path.Length == 0) return;
        try
        {
            _watcher = new FileSystemWatcher(path)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite,
            };
            void Poke(object? s, EventArgs e)
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });
            }
            _watcher.Created += Poke; _watcher.Deleted += Poke; _watcher.Changed += Poke; _watcher.Renamed += Poke;
            _watcher.EnableRaisingEvents = true;
        }
        catch { /* not watchable: manual refresh still works */ }
    }

    private void UpdateStatus()
    {
        var sel = _list.SelectedItems.Count;
        _status.Text = "  " + Loc.T("status.items", _list.Items.Count) + (sel > 0 ? "   |   " + Loc.T("status.sel", sel) : "");
        StatusChanged?.Invoke(this);
    }

    public event Action<FilePane>? StatusChanged;

    /// <summary>Full path of the single selected item, else the folder shown ("" = This PC).</summary>
    public string FullPathInfo => SelectedPaths is { Count: 1 } one ? one[0] : CurrentPath;

    private static string FormatSize(long b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = b; var i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{b} B" : $"{v:0.#} {u[i]}";
    }

    // ---------------------------------------------------------------- actions

    private void OpenSelected(bool inSamePane)
    {
        if (_list.SelectedItems.Count == 0) return;
        foreach (var it in _list.SelectedItems.Cast<ListViewItem>().ToList())
        {
            var e = (Entry)it.Tag!;
            if (e.IsDir)
            {
                if (inSamePane) { Navigate(e.FullPath); return; }
                OpenInNewPane?.Invoke(this, e.FullPath);
            }
            else
            {
                try { Process.Start(new ProcessStartInfo(e.FullPath) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "PiExplorer", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
    }

    public void DeleteSelected()
    {
        var paths = SelectedPaths;
        if (paths.Count == 0) return;
        ShellOps.Delete(paths, FindForm()?.Handle ?? IntPtr.Zero);
        FilesChanged?.Invoke();
    }

    public void CreateFolder()
    {
        if (CurrentPath.Length == 0) return;
        var name = Loc.T("newfolder");
        for (var n = 2; Directory.Exists(Path.Combine(CurrentPath, name)) || File.Exists(Path.Combine(CurrentPath, name)); n++)
            name = $"{Loc.T("newfolder")} ({n})";
        try { Directory.CreateDirectory(Path.Combine(CurrentPath, name)); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "PiExplorer"); return; }
        LoadDir(CurrentPath, name);
        _list.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Text == name)?.BeginEdit();
    }

    private void OnListKeyDown(object? s, KeyEventArgs e)
    {
        if (_editing) return;
        switch (e.KeyCode)
        {
            case Keys.Enter: OpenSelected(!AppOptions.FoldersOpenInNewPane); e.Handled = true; break;
            case Keys.Back: GoUp(); e.Handled = true; break;
            case Keys.Left when e.Alt: GoBack(); e.Handled = true; break;
            case Keys.Delete: DeleteSelected(); e.Handled = true; break;
            case Keys.F2: _list.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.BeginEdit(); e.Handled = true; break;
            case Keys.A when e.Control: foreach (ListViewItem i in _list.Items) i.Selected = true; e.Handled = true; break;
            case Keys.L when e.Control: _path.Focus(); e.Handled = true; break;
            case Keys.C when e.Control: CopyToClipboard(false); e.Handled = e.SuppressKeyPress = true; break;
            case Keys.X when e.Control: CopyToClipboard(true); e.Handled = e.SuppressKeyPress = true; break;
            case Keys.V when e.Control: PasteFromClipboard(); e.Handled = e.SuppressKeyPress = true; break;
            case Keys.Apps:
            case Keys.F10 when e.Shift:
                var focused = _list.FocusedItem is { Selected: true } f ? f : _list.SelectedItems.Cast<ListViewItem>().FirstOrDefault();
                ShowContextMenu(focused != null ? new Point(focused.Bounds.Left + 8, focused.Bounds.Top + focused.Bounds.Height / 2) : new Point(8, 8));
                e.Handled = e.SuppressKeyPress = true;
                break;
        }
    }

    // ---------------------------------------------------------------- clipboard (Explorer-compatible)

    private const string DropEffectFormat = "Preferred DropEffect";
    private const int DropEffectCopy = 1, DropEffectMove = 2;

    /// <summary>Puts the selection on the clipboard as a file list, so Explorer can paste it too.</summary>
    public void CopyToClipboard(bool cut)
    {
        var paths = SelectedPaths;
        if (paths.Count == 0) return;
        var files = new System.Collections.Specialized.StringCollection();
        files.AddRange(paths.ToArray());
        var data = new DataObject();
        data.SetFileDropList(files);
        data.SetData(DropEffectFormat, new MemoryStream(BitConverter.GetBytes(cut ? DropEffectMove : DropEffectCopy)));
        try { Clipboard.SetDataObject(data, true); }
        catch (System.Runtime.InteropServices.ExternalException) { /* clipboard busy */ }
    }

    private static bool ClipboardHasFiles()
    {
        try { return Clipboard.ContainsFileDropList(); }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
    }

    /// <summary>Pastes files from the clipboard (ours or Explorer's) into the current folder.</summary>
    public void PasteFromClipboard()
    {
        if (CurrentPath.Length == 0) return;
        string[] src;
        bool move;
        try
        {
            var data = Clipboard.GetDataObject();
            if (data?.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
            src = files;
            move = data.GetData(DropEffectFormat) is MemoryStream ms && ms.Length >= 4
                && (new BinaryReader(ms).ReadInt32() & DropEffectMove) != 0;
        }
        catch (System.Runtime.InteropServices.ExternalException) { return; }

        var dest = CurrentPath;
        // never into itself / a subfolder of itself; moving into the folder it is already in is a no-op
        var valid = src.Where(p => !SamePath(p, dest) && !IsInside(dest, p)
                                   && !(move && SamePath(Path.GetDirectoryName(p), dest))).ToList();
        if (valid.Count == 0) return;
        var hwnd = FindForm()?.Handle ?? Handle;
        if (move)
        {
            if (ShellOps.Move(valid, dest, hwnd))
                try { Clipboard.Clear(); } catch (System.Runtime.InteropServices.ExternalException) { }
        }
        else
        {
            // pasting next to the original gives "name - Copy" like Explorer, elsewhere conflicts prompt
            var sameFolder = valid.Any(p => SamePath(Path.GetDirectoryName(p), dest));
            ShellOps.Copy(valid, dest, hwnd, sameFolder);
        }
        FilesChanged?.Invoke();
    }

    private void OnAfterLabelEdit(object? s, LabelEditEventArgs e)
    {
        _editing = false;
        var entry = (Entry)_list.Items[e.Item].Tag!;
        var name = e.Label?.Trim();
        e.CancelEdit = true; // we reload the list ourselves
        if (string.IsNullOrEmpty(name) || name == entry.Name) return;
        try
        {
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new IOException(Loc.T("err.badname"));
            var dest = Path.Combine(CurrentPath, name);
            if (entry.IsDir) Directory.Move(entry.FullPath, dest); else File.Move(entry.FullPath, dest);
            BeginInvoke(() => LoadDir(CurrentPath, name));
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Loc.T("rename.title"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void ShowContextMenu(Point at)
    {
        var hit = _list.GetItemAt(at.X, at.Y);
        if (hit != null && !hit.Selected) { _list.SelectedItems.Clear(); hit.Selected = true; }
        var entries = _list.SelectedItems.Cast<ListViewItem>().Select(i => (Entry)i.Tag!).ToList();

        // our pane items on top; everything Explorer would show (Open with, Send to, extensions...) below
        var own = new List<ShellContextMenu.Item?>();
        var hide = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (entries.Count > 0)
        {
            own.Add(new(Loc.T("ctx.open"), () => OpenSelected(false), IsDefault: true));
            own.Add(new(Loc.T("ctx.openhere"), () => OpenSelected(true)));
            if (entries is [{ IsDir: true } d])
                own.Add(new(Loc.T("ctx.opennew"), () => OpenInNewPane?.Invoke(this, d.FullPath)));
            own.Add(null);
            var files = entries.Any(e => !e.IsDrive);
            own.Add(new(Loc.T("ctx.copy"), () => CopyToOther?.Invoke(this), files));
            own.Add(new(Loc.T("ctx.move"), () => MoveToOther?.Invoke(this), files));
            hide.UnionWith(new[] { "open", "explore" }); // our "Open" does that, inside PiExplorer
        }
        else if (CurrentPath.Length > 0)
        {
            if (ClipboardHasFiles()) own.Add(new(Loc.T("ctx.paste"), PasteFromClipboard));
            own.Add(new(Loc.T("ctx.newfolder"), CreateFolder));
            own.Add(new(Loc.T("pane.refresh"), Refresh));
            hide.Add("paste");
        }
        own.Add(null);
        own.Add(new(Loc.T("pane.name"), () => NameRequested?.Invoke(this)));

        ShellContextMenu.Show(FindForm() ?? (IWin32Window)this, _list.PointToScreen(at),
            entries.Select(e => e.FullPath).ToList(), CurrentPath, own, hide, verb =>
            {
                switch (verb.ToLowerInvariant())
                {
                    case "rename": // the shell can only rename inside its own view: use our inline edit
                        if (_list.SelectedItems.Count > 0) _list.SelectedItems[0].BeginEdit();
                        return true;
                    case "delete":
                        DeleteSelected();
                        return true;
                    default:
                        return false;
                }
            });
    }

    // ---------------------------------------------------------------- drag & drop

    private void OnDrag(object? s, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(PaneFormat) == true) { OnPaneDrag(s, e); return; }
        if (CurrentPath.Length == 0 || e.Data?.GetDataPresent(DataFormats.FileDrop) != true) { e.Effect = DragDropEffects.None; return; }
        e.Effect = (e.KeyState & 4) != 0 ? DragDropEffects.Move : DragDropEffects.Copy; // Shift = move
    }

    private void OnDrop(object? s, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(PaneFormat) == true) { OnPaneDrop(s, e); return; }
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] src || CurrentPath.Length == 0) return;
        var pt = _list.PointToClient(new Point(e.X, e.Y));
        var dest = _list.GetItemAt(pt.X, pt.Y)?.Tag is Entry { IsDir: true, IsDrive: false } d ? d.FullPath : CurrentPath;
        var move = e.Effect == DragDropEffects.Move;
        var valid = src.Where(p => !SamePath(Path.GetDirectoryName(p), dest) && !SamePath(p, dest) && !IsInside(dest, p)).ToList();
        if (valid.Count == 0) return;
        BeginInvoke(() =>
        {
            if (move) ShellOps.Move(valid, dest, Handle); else ShellOps.Copy(valid, dest, Handle);
            FilesChanged?.Invoke();
        });
    }

    private static bool SamePath(string? a, string? b) =>
        a != null && b != null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private static bool IsInside(string child, string parent) =>
        child.StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- sorting

    private sealed class ItemSorter : IComparer
    {
        private int _col;
        private bool _asc = true;
        public void Toggle(int col) { if (col == _col) _asc = !_asc; else { _col = col; _asc = true; } }
        public int Compare(object? x, object? y)
        {
            var a = (Entry)((ListViewItem)x!).Tag!; var b = (Entry)((ListViewItem)y!).Tag!;
            if (a.IsDrive || b.IsDrive) return string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase);
            if (a.IsDir != b.IsDir) return a.IsDir ? -1 : 1; // folders always first
            var r = _col switch
            {
                1 => a.Size.CompareTo(b.Size),
                2 => a.Modified.CompareTo(b.Modified),
                _ => 0,
            };
            if (r == 0) r = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return _asc ? r : -r;
        }
    }
}
