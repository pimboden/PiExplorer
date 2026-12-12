namespace ImbotechConsulting.PiExplorer;

internal sealed class MainForm : Form
{
    private readonly TableLayoutPanel _host = new() { Dock = DockStyle.Fill, RowCount = 1, Padding = new Padding(2) };
    private readonly List<FilePane> _panes = new();
    private FilePane? _active, _previous;
    // read-only text box (not a label) so the path can be selected and copied
    private readonly TextBox _pathBar = new()
    {
        Dock = DockStyle.Bottom, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle,
        BackColor = SystemColors.Control,
    };

    private readonly ToolTip _pathTip = new();

    private void UpdatePathBar()
    {
        var p = _active?.FullPathInfo ?? "";
        _pathBar.Text = p.Length == 0 ? Loc.T("thispc") : p;
    }

    /// <summary>A plain click on the path bar copies the whole path (a drag-selection is left alone for manual copy).</summary>
    private void OnPathBarClick(object? s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _pathBar.SelectionLength > 0) return;
        var p = _active?.FullPathInfo ?? "";
        if (p.Length == 0) return; // "This PC" is not a path
        try { Clipboard.SetText(p); }
        catch (System.Runtime.InteropServices.ExternalException) { return; } // clipboard busy in another app
        ShowToast(Loc.T("path.copied"));
    }

    // ---------------------------------------------------------------- toast (short notice above the path bar)
    private readonly Label _toast = new()
    {
        AutoSize = true, Visible = false, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(10, 5, 10, 5),
        BackColor = SystemColors.Info, ForeColor = SystemColors.InfoText, UseMnemonic = false,
    };
    private readonly System.Windows.Forms.Timer _toastTimer = new() { Interval = 1500 };

    private void ShowToast(string text)
    {
        _toast.Text = text;
        _toast.Size = _toast.PreferredSize;
        _toast.Location = new Point((ClientSize.Width - _toast.Width) / 2, _pathBar.Top - _toast.Height - 8);
        _toast.Visible = true;
        _toast.BringToFront();
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    public MainForm()
    {
        Text = Loc.T("app.title");
        Size = new Size(1400, 800);
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var tools = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(4, 2, 4, 2) };
        var session = LoadSession();
        if (session != null)
        {
            AppOptions.FoldersOpenInNewPane = session.FoldersOpenInNewPane;
            AppOptions.ShowHidden = session.ShowHidden;
            _previewOn = session.Preview;
            _preview.Width = Math.Clamp(session.PreviewWidth, 200, 1200);
        }
        _preview.NoPreviewText = () => Loc.T("msg.nopreview");
        _preview.Visible = _previewSplitter.Visible = _previewOn;
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); UpdatePreview(); };
        Loc.Apply(session?.Language ?? "auto"); // "auto" = Windows display language
        ThemeSetting = session?.ColorMode ?? "system";
        ApplyColorMode(false);

        tools.ImageScalingSize = new Size(20, 20);
        tools.Items.Add(Btn(Glyphs.Add, Color.SeaGreen, "tb.newpane", NewPaneFromActive));
        tools.Items.Add(Btn(Glyphs.Close, Color.Firebrick, "tb.closepane", () => { if (_active != null) ClosePane(_active); }));
        tools.Items.Add(new ToolStripSeparator());
        tools.Items.Add(Btn(Glyphs.Copy, Color.RoyalBlue, "tb.copy", () => Transfer(false)));
        tools.Items.Add(Btn(Glyphs.Move, Color.DarkOrange, "tb.move", () => Transfer(true)));
        tools.Items.Add(Btn(Glyphs.NewFolder, Color.Goldenrod, "tb.newfolder", () => _active?.CreateFolder()));
        tools.Items.Add(Btn(Glyphs.Delete, Color.Firebrick, "tb.delete", () => _active?.DeleteSelected()));
        tools.Items.Add(Btn(Glyphs.Terminal, Color.SlateGray, "tb.terminal", () => TerminalLauncher.Open(_active?.CurrentPath ?? "")));
        tools.Items.Add(new ToolStripSeparator());
        tools.Items.Add(Toggle(Glyphs.Preview, "tb.preview", _previewOn, v => { _previewOn = v; ApplyPreviewVisibility(); }));
        tools.Items.Add(Toggle(Glyphs.NewWindow, "tb.foldersnew", AppOptions.FoldersOpenInNewPane, v => AppOptions.FoldersOpenInNewPane = v));
        tools.Items.Add(Toggle(Glyphs.Hidden, "tb.hidden", AppOptions.ShowHidden, v => { AppOptions.ShowHidden = v; foreach (var p in _panes) p.Refresh(); }));
        // right-aligned so showing/hiding it never shifts the other buttons
        _equalBtn = Btn(Glyphs.MakeColumnsBitmap(Color.SlateGray), "tb.equalwidths", EqualizeWidths);
        _equalBtn.Alignment = ToolStripItemAlignment.Right;
        _equalBtn.Visible = false;
        tools.Items.Add(_equalBtn);

        var favs = new FavoritesPanel { Dock = DockStyle.Left, Width = 240 };
        favs.FavoriteChosen += path => { if (_active != null) { _active.Navigate(path); _active.FocusList(); } };
        favs.NewPaneRequested += path => AddPane(path, _active).FocusList();
        favs.CurrentFolderRequested += () => _active?.CurrentPath;
        favs.FilesDropped += (src, dest, move) =>
        {
            if (move) ShellOps.Move(src, dest, Handle); else ShellOps.Copy(src, dest, Handle);
            RefreshAll();
        };
        var splitter = new Splitter { Dock = DockStyle.Left, Width = 4 };

        Controls.Add(_host);
        Controls.Add(_previewSplitter);
        Controls.Add(_preview);
        Controls.Add(splitter);
        Controls.Add(favs);
        Controls.Add(_pathBar); // added after favs so it spans the full window width
        Controls.Add(tools);
        Controls.Add(BuildMenu()); // added last = docked at the very top
        Controls.Add(_toast);      // not docked: floats over the panes while visible
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toast.Visible = false; };
        _toast.Click += (_, _) => { _toastTimer.Stop(); _toast.Visible = false; };
        _pathBar.MouseClick += OnPathBarClick;
        Loc.Changed += ApplyLanguage;
        ApplyLanguage();

        AddPanes(session?.Panes ?? new(), session?.PaneNames, session?.PaneWidths);
        if (_panes.Count == 0)
        {
            AddPane(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), null);
            AddPane(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), null);
        }
        var start = _panes[Math.Clamp(session?.Active ?? 0, 0, _panes.Count - 1)];
        SetActive(start);
        _skippedVersion = session?.SkippedVersion ?? "";
        Shown += async (_, _) => { start.FocusList(); await CheckForUpdates(false); };

        RestoreWindow(session);
        FormClosing += (_, _) => SaveSession();
    }

    // ---------------------------------------------------------------- preview pane (far right, optional)
    private bool _previewOn;
    private readonly PreviewPanel _preview = new() { Dock = DockStyle.Right, Width = 380 };
    private readonly Splitter _previewSplitter = new() { Dock = DockStyle.Right, Width = 4 };
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 200 }; // debounce while arrowing through files

    private void ApplyPreviewVisibility()
    {
        _preview.Visible = _previewSplitter.Visible = _previewOn;
        if (_previewOn) UpdatePreview(); else _preview.ShowFile(null);
    }

    private void SchedulePreview() { if (_previewOn) { _previewTimer.Stop(); _previewTimer.Start(); } }

    private void UpdatePreview()
    {
        if (!_previewOn) return;
        var sel = _active?.SelectedPaths;
        _preview.ShowFile(sel is { Count: 1 } ? sel[0] : null);
    }

    // toolbar/menu items whose text follows the selected language (item -> translation key)
    private readonly List<(ToolStripItem Item, string Key)> _localized = new();
    private readonly Dictionary<string, ToolStripMenuItem> _langItems = new();
    private readonly Dictionary<string, ToolStripMenuItem> _colourItems = new();

    /// <summary>"system" (follow Windows), "light" or "dark".</summary>
    private string ThemeSetting = "system";

#pragma warning disable WFO5001 // dark mode API is experimental in WinForms
    private void ApplyColorMode(bool live)
    {
        if (ThemeSetting is not ("system" or "light" or "dark")) ThemeSetting = "system";
        Application.SetColorMode(ThemeSetting switch
        {
            "dark" => SystemColorMode.Dark,
            "light" => SystemColorMode.Classic,
            _ => SystemColorMode.System,
        });
        foreach (var (code, mi) in _colourItems) mi.Checked = code == ThemeSetting;
        if (live) { UpdateMarkers(); Invalidate(true); }
    }
#pragma warning restore WFO5001

    private ToolStripButton Btn(string glyph, Color color, string key, Action a) => Btn(Glyphs.MakeBitmap(glyph, color), key, a);

    private ToolStripButton Btn(Image image, string key, Action a)
    {
        var b = new ToolStripButton(Loc.T(key), image) { DisplayStyle = ToolStripItemDisplayStyle.ImageAndText };
        b.Click += (_, _) => a();
        _localized.Add((b, key));
        return b;
    }

    private ToolStripButton Toggle(string glyph, string key, bool initial, Action<bool> set)
    {
        var b = new ToolStripButton(Loc.T(key), Glyphs.MakeBitmap(glyph, Color.SlateGray))
            { CheckOnClick = true, Checked = initial, DisplayStyle = ToolStripItemDisplayStyle.ImageAndText };
        b.CheckedChanged += (_, _) => set(b.Checked);
        _localized.Add((b, key));
        return b;
    }

    private MenuStrip BuildMenu()
    {
        var settings = new ToolStripMenuItem();
        var language = new ToolStripMenuItem();
        _localized.Add((settings, "menu.settings"));
        _localized.Add((language, "menu.language"));

        void AddLang(string code, string? key, string? name)
        {
            var mi = new ToolStripMenuItem(name ?? Loc.T(key!));
            if (key != null) _localized.Add((mi, key));
            mi.Click += (_, _) => Loc.Apply(code);
            _langItems[code] = mi;
            language.DropDownItems.Add(mi);
        }
        AddLang("auto", "lang.auto", null);
        language.DropDownItems.Add(new ToolStripSeparator());
        AddLang("en", null, "English");
        AddLang("de", null, "Deutsch");
        AddLang("es", null, "Español");

        settings.DropDownItems.Add(language);

        var colour = new ToolStripMenuItem();
        _localized.Add((colour, "menu.colour"));
        foreach (var (code, key) in new[] { ("system", "colour.system"), ("light", "colour.light"), ("dark", "colour.dark") })
        {
            var mi = new ToolStripMenuItem(Loc.T(key));
            _localized.Add((mi, key));
            var c = code;
            mi.Click += (_, _) =>
            {
                if (c == ThemeSetting) return;
                ThemeSetting = c;
                // WinForms cannot fully re-theme existing controls at runtime, so restart (session is restored)
                SaveSession();
                Application.Restart();
                Environment.Exit(0);
            };
            _colourItems[code] = mi;
            colour.DropDownItems.Add(mi);
        }
        settings.DropDownItems.Add(colour);

        var update = new ToolStripMenuItem();
        _localized.Add((update, "menu.update"));
        update.Click += async (_, _) => await CheckForUpdates(true);
        settings.DropDownItems.Add(new ToolStripSeparator());
        settings.DropDownItems.Add(update);

        var about = new ToolStripMenuItem();
        _localized.Add((about, "menu.about"));
        about.Click += (_, _) => ShowAbout();
        settings.DropDownItems.Add(about);

        var profiles = new ToolStripMenuItem();
        _localized.Add((profiles, "menu.profiles"));
        profiles.DropDownOpening += (_, _) => FillProfilesMenu(profiles);
        profiles.DropDownItems.Add(new ToolStripMenuItem()); // placeholder so the dropdown can open

        var menu = new MenuStrip();
        menu.Items.Add(profiles);
        menu.Items.Add(settings);
        return menu;
    }

    // ---------------------------------------------------------------- about

    private void ShowAbout()
    {
        const string url = "https://github.com/pimboden/PiExplorer";
        using var f = new Form
        {
            Text = Loc.T("menu.about").TrimEnd('…'), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, ClientSize = new Size(440, 220), Icon = Icon,
        };
        var title = new Label { Text = "PiExplorer", Left = 16, Top = 14, Width = 408, Height = 30, Font = new Font(Font.FontFamily, 14f, FontStyle.Bold) };
        var ver = new Label { Text = Loc.T("about.version", Updater.Current.ToString(3)), Left = 16, Top = 46, Width = 408, AutoSize = false };
        var text = new Label { Text = Loc.T("about.text"), Left = 16, Top = 72, Width = 408, Height = 60, AutoSize = false };
        var link = new LinkLabel { Text = url, Left = 16, Top = 136, Width = 408, AutoSize = false };
        link.LinkClicked += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 349, Top = 172, Width = 75, Height = 30 };
        f.Controls.AddRange(new Control[] { title, ver, text, link, ok });
        f.AcceptButton = ok;
        f.CancelButton = ok;
        f.ShowDialog(this);
    }

    // ---------------------------------------------------------------- updates

    private string _skippedVersion = ""; // release the user declined: not offered again automatically

    /// <param name="manual">true = from the menu: ignore the skipped version and report every outcome.</param>
    private async Task CheckForUpdates(bool manual)
    {
        try
        {
            var r = await Updater.CheckAsync();
            if (r == null)
            {
                if (manual) MessageBox.Show(this, Loc.T("upd.uptodate", Updater.Current.ToString(3)), Text);
                return;
            }
            if (!manual && r.Tag == _skippedVersion) return;
            var yes = MessageBox.Show(this, Loc.T("upd.available", r.Version.ToString(3), Updater.Current.ToString(3)),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            if (!yes) { _skippedVersion = r.Tag; return; }
            UseWaitCursor = true;
            try
            {
                _skippedVersion = "";
                await Updater.InstallAsync(r);
            }
            finally { UseWaitCursor = false; }
            SaveSession();
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            if (manual) MessageBox.Show(this, Loc.T("upd.failed", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            // automatic check at startup: stay silent (offline etc.)
        }
    }

    // ---------------------------------------------------------------- profiles (named sets of panes)

    private sealed class ProfileData
    {
        public List<string> Panes { get; set; } = new();
        /// <summary>Optional pane names, parallel to <see cref="Panes"/> ("" = unnamed). Absent in older files.</summary>
        public List<string>? Names { get; set; }
        /// <summary>Optional pane width ratios, parallel to <see cref="Panes"/>. Absent in older files.</summary>
        public List<float>? Widths { get; set; }
        public int Active { get; set; }
    }

    /// <summary>Profile menu tooltip: one line per pane, "name: path" when the pane is named.</summary>
    private static string DescribePanes(ProfileData p) => string.Join("\n", p.Panes.Select((path, i) =>
        p.Names?.ElementAtOrDefault(i) is { Length: > 0 } n ? $"{n}: {path}" : path));

    private static readonly string ProfilesPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PiExplorer", "profiles.json");

    private static Dictionary<string, ProfileData> LoadProfiles()
    {
        try
        {
            if (File.Exists(ProfilesPath))
                return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, ProfileData>>(File.ReadAllText(ProfilesPath)) ?? new();
        }
        catch { /* unreadable file: treat as empty */ }
        return new();
    }

    private bool StoreProfiles(Dictionary<string, ProfileData> all)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ProfilesPath)!);
            var tmp = ProfilesPath + ".tmp";
            File.WriteAllText(tmp, System.Text.Json.JsonSerializer.Serialize(all, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, ProfilesPath, true); // never leave a half-written file behind
            return true;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); return false; }
    }

    private void FillProfilesMenu(ToolStripMenuItem root)
    {
        root.DropDownItems.Clear();
        var all = LoadProfiles();
        var save = new ToolStripMenuItem(Loc.T("prof.save"));
        save.Click += (_, _) => SaveProfile();
        root.DropDownItems.Add(save);
        root.DropDownItems.Add(new ToolStripSeparator());
        if (all.Count == 0)
        {
            root.DropDownItems.Add(new ToolStripMenuItem(Loc.T("prof.none")) { Enabled = false });
            return;
        }
        var names = all.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var name in names)
        {
            var n = name;
            var item = new ToolStripMenuItem(n) { ToolTipText = DescribePanes(all[n]) };
            item.Click += (_, _) => LoadProfile(n);
            root.DropDownItems.Add(item);
        }
        var update = new ToolStripMenuItem(Loc.T("prof.update"));
        foreach (var name in names)
        {
            var n = name;
            var u = new ToolStripMenuItem(n);
            u.Click += (_, _) =>
            {
                if (MessageBox.Show(this, Loc.T("prof.confirmupdate", n), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                var cur = LoadProfiles();
                cur[n] = CurrentProfile();
                StoreProfiles(cur);
            };
            update.DropDownItems.Add(u);
        }
        var del = new ToolStripMenuItem(Loc.T("prof.delete"));
        foreach (var name in names)
        {
            var n = name;
            var d = new ToolStripMenuItem(n);
            d.Click += (_, _) =>
            {
                if (MessageBox.Show(this, Loc.T("prof.confirmdelete", n), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                var cur = LoadProfiles();
                if (cur.Remove(n)) StoreProfiles(cur);
            };
            del.DropDownItems.Add(d);
        }
        root.DropDownItems.Add(new ToolStripSeparator());
        root.DropDownItems.Add(update);
        root.DropDownItems.Add(del);
    }

    private ProfileData CurrentProfile() => new()
    {
        Panes = _panes.Select(p => p.CurrentPath).ToList(),
        Names = CurrentPaneNames(),
        Widths = CurrentWeights(),
        Active = _active == null ? 0 : Math.Max(0, _panes.IndexOf(_active)),
    };

    /// <summary>Names of the open panes, or null when none is named (keeps the saved files unchanged).</summary>
    private List<string>? CurrentPaneNames() =>
        _panes.Any(p => p.PaneName.Length > 0) ? _panes.Select(p => p.PaneName).ToList() : null;

    private void SaveProfile()
    {
        var name = AskName(Loc.T("menu.profiles"), Loc.T("prof.name"));
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        var all = LoadProfiles();
        var existing = all.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.CurrentCultureIgnoreCase));
        if (existing != null)
        {
            if (MessageBox.Show(this, Loc.T("prof.confirmoverwrite", existing), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            all.Remove(existing);
        }
        all[name] = CurrentProfile();
        StoreProfiles(all);
    }

    private void LoadProfile(string name)
    {
        if (!LoadProfiles().TryGetValue(name, out var prof) || prof.Panes.Count == 0) return;
        var old = _panes.ToList();
        _panes.Clear();
        _active = _previous = null;
        foreach (var p in old) { _host.Controls.Remove(p); p.Dispose(); }
        AddPanes(prof.Panes, prof.Names, prof.Widths);
        var target = _panes[Math.Clamp(prof.Active, 0, _panes.Count - 1)];
        SetActive(target);
        target.FocusList();
    }

    private string? AskName(string title, string label, string initial = "")
    {
        using var f = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, ClientSize = new Size(360, 100),
        };
        var l = new Label { Text = label, Left = 12, Top = 12, Width = 336, AutoSize = false };
        var tb = new TextBox { Left = 12, Top = 36, Width = 336, Text = initial };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 192, Top = 66, Width = 75 };
        var cancel = new Button { Text = Loc.T("btn.cancel"), DialogResult = DialogResult.Cancel, Left = 273, Top = 66, Width = 75 };
        f.Controls.AddRange(new Control[] { l, tb, ok, cancel });
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        return f.ShowDialog(this) == DialogResult.OK ? tb.Text : null;
    }

    private void ApplyLanguage()
    {
        Text = Loc.T("app.title");
        foreach (var (item, key) in _localized) { item.Text = Loc.T(key); item.ToolTipText = Loc.T(key); }
        foreach (var (code, mi) in _langItems) mi.Checked = code == Loc.Setting;
        foreach (var (code, mi) in _colourItems) mi.Checked = code == ThemeSetting;
        _pathTip.SetToolTip(_pathBar, Loc.T("path.copytip"));
        UpdatePathBar();
    }

    // ---------------------------------------------------------------- session (remembered between runs)

    private sealed class SessionData
    {
        public List<string> Panes { get; set; } = new();
        public List<string>? PaneNames { get; set; }
        public List<float>? PaneWidths { get; set; }
        public int Active { get; set; }
        public bool FoldersOpenInNewPane { get; set; } = true;
        public bool ShowHidden { get; set; }
        public bool Preview { get; set; }
        public int PreviewWidth { get; set; } = 380;
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool Maximized { get; set; }
        public string Language { get; set; } = "auto";
        public string ColorMode { get; set; } = "system";
        public string SkippedVersion { get; set; } = "";
    }

    private static readonly string SessionPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PiExplorer", "session.json");

    private static SessionData? LoadSession()
    {
        try { return File.Exists(SessionPath) ? System.Text.Json.JsonSerializer.Deserialize<SessionData>(File.ReadAllText(SessionPath)) : null; }
        catch { return null; }
    }

    private void SaveSession()
    {
        try
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var s = new SessionData
            {
                Panes = _panes.Select(p => p.CurrentPath).ToList(),
                PaneNames = CurrentPaneNames(),
                PaneWidths = CurrentWeights(),
                Active = _active == null ? 0 : Math.Max(0, _panes.IndexOf(_active)),
                FoldersOpenInNewPane = AppOptions.FoldersOpenInNewPane,
                ShowHidden = AppOptions.ShowHidden,
                Preview = _previewOn,
                PreviewWidth = _preview.Width,
                X = b.X, Y = b.Y, Width = b.Width, Height = b.Height,
                Maximized = WindowState == FormWindowState.Maximized,
                Language = Loc.Setting,
                ColorMode = ThemeSetting,
                SkippedVersion = _skippedVersion,
            };
            Directory.CreateDirectory(Path.GetDirectoryName(SessionPath)!);
            File.WriteAllText(SessionPath, System.Text.Json.JsonSerializer.Serialize(s));
        }
        catch { /* not critical */ }
    }

    private void RestoreWindow(SessionData? s)
    {
        if (s == null || s.Width < 300 || s.Height < 200) return;
        var r = new Rectangle(s.X, s.Y, s.Width, s.Height);
        if (!Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(r))) return; // monitor no longer there
        StartPosition = FormStartPosition.Manual;
        Bounds = r;
        if (s.Maximized) WindowState = FormWindowState.Maximized;
    }

    /// <summary>A remembered folder may be gone: fall back to the closest parent that still exists.</summary>
    private static string NearestExisting(string path)
    {
        if (path.Length == 0) return "";
        try
        {
            var p = path;
            while (!string.IsNullOrEmpty(p) && !Directory.Exists(p)) p = Path.GetDirectoryName(p);
            return p ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
        catch { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
    }

    // ---------------------------------------------------------------- panes

    private FilePane AddPane(string path, FilePane? after)
    {
        // no side margin: the splitter column between panes is the gap
        var p = new FilePane { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        if (_panes.Count > 0) p.Weight = _panes.Average(x => x.Weight); // takes an equal share; the others shrink in ratio
        p.OpenInNewPane += (src, dir) => AddPane(dir, src).FocusList();
        p.CloseRequested += ClosePane;
        p.Activated += SetActive;
        p.CopyToOther += src => Transfer(false, src);
        p.MoveToOther += src => Transfer(true, src);
        p.FilesChanged += RefreshAll;
        p.PaneDropped += MovePane;
        p.NameRequested += RenamePane;
        p.CloseOthersRequested += ClosePanes;
        p.PanePosition = x => (_panes.IndexOf(x), _panes.Count);
        p.StatusChanged += src => { if (src == _active) { UpdatePathBar(); SchedulePreview(); } };
        p.Navigate(path);

        var idx = after == null ? _panes.Count : _panes.IndexOf(after) + 1;
        _panes.Insert(idx, p);
        Rebuild();
        SetActive(p);
        return p;
    }

    /// <summary>Restores saved panes in order; names and width ratios (optional, may be shorter or missing) are matched by position.</summary>
    private void AddPanes(List<string> paths, List<string>? names, List<float>? weights)
    {
        for (var i = 0; i < paths.Count; i++)
        {
            var p = AddPane(NearestExisting(paths[i]), null);
            p.PaneName = names?.ElementAtOrDefault(i) ?? "";
            if (weights?.Count == paths.Count && weights[i] > 0) p.Weight = weights[i];
        }
        ApplyWeights();
    }

    private void RenamePane(FilePane p)
    {
        var name = AskName(Loc.T("pane.nametitle"), Loc.T("pane.namelabel"), p.PaneName);
        if (name != null) p.PaneName = name;
    }

    /// <summary>Drag-and-drop reorder: the dragged pane takes the slot of the pane it was dropped on.</summary>
    private void MovePane(FilePane dragged, FilePane onto)
    {
        var to = _panes.IndexOf(onto);
        if (to < 0 || !_panes.Remove(dragged)) return;
        _panes.Insert(to, dragged);
        Rebuild();
        SetActive(dragged);
        dragged.FocusList();
        UpdateMarkers();
    }

    private void NewPaneFromActive() => AddPane(_active?.CurrentPath ?? "", _active).FocusList();

    private void ClosePane(FilePane p)
    {
        if (_panes.Count <= 1) return;
        var idx = _panes.IndexOf(p);
        _panes.Remove(p);
        if (_previous == p) _previous = null;
        var wasActive = _active == p;
        if (wasActive) _active = null;
        _host.Controls.Remove(p);
        p.Dispose();
        Rebuild();
        if (wasActive) { var n = _panes[Math.Min(idx, _panes.Count - 1)]; SetActive(n); n.FocusList(); }
        else UpdateMarkers();
    }

    /// <summary>Closes every pane except <paramref name="keep"/> (or only those to its right).</summary>
    private void ClosePanes(FilePane keep, bool rightOnly)
    {
        var idx = _panes.IndexOf(keep);
        if (idx < 0) return;
        var doomed = _panes.Where((x, i) => x != keep && (!rightOnly || i > idx)).ToList();
        if (doomed.Count == 0) return;
        foreach (var d in doomed)
        {
            _panes.Remove(d);
            if (_previous == d) _previous = null;
            if (_active == d) _active = null;
            _host.Controls.Remove(d);
            d.Dispose();
        }
        Rebuild();
        if (_active == null) { SetActive(keep); keep.FocusList(); }
        else UpdateMarkers();
    }

    /// <summary>Lays the panes out left to right as columns [pane, splitter, pane, splitter, ..., pane].</summary>
    private void Rebuild()
    {
        _host.SuspendLayout();
        _host.Controls.Clear();
        foreach (var s in _splitters) s.Dispose();
        _splitters.Clear();
        _host.ColumnStyles.Clear();
        _host.RowStyles.Clear();
        _host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _host.ColumnCount = Math.Max(1, _panes.Count * 2 - 1);
        var sum = _panes.Sum(p => p.Weight);
        for (var i = 0; i < _panes.Count; i++)
        {
            if (i > 0)
            {
                var s = new PaneSplitter { Index = i - 1 };
                s.MouseDown += OnSplitterDown;
                s.MouseMove += OnSplitterMove;
                s.MouseUp += (_, _) => _dragStart = null;
                s.MouseCaptureChanged += (_, _) => _dragStart = null;
                _splitters.Add(s);
                _host.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SplitterWidth));
                _host.Controls.Add(s, i * 2 - 1, 0);
            }
            _host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f * _panes[i].Weight / sum));
            _host.Controls.Add(_panes[i], i * 2, 0);
        }
        // a pane that cannot get as narrow as its column overflows to the right: keep the bars on top so they stay grabbable
        foreach (var s in _splitters) s.BringToFront();
        _host.ResumeLayout(true);
        UpdateEqualButton();
    }

    // ---------------------------------------------------------------- pane widths (drag the bar between two panes)

    private const int SplitterWidth = 6;
    private readonly List<PaneSplitter> _splitters = new();
    private float[]? _dragStart; // pane widths (px) when the drag began
    private float[] _dragMin = Array.Empty<float>(); // narrowest each pane may get (px)
    private int _dragX;
    private ToolStripButton? _equalBtn; // "equal pane widths": only shown while the widths differ

    /// <summary>Thin draggable bar between <c>_panes[Index]</c> and <c>_panes[Index + 1]</c>.</summary>
    private sealed class PaneSplitter : Control
    {
        public int Index;
        private bool _hot;

        public PaneSplitter()
        {
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            Cursor = Cursors.VSplit;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { Invalidate(); base.OnMouseCaptureChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (!_hot && !Capture) return;
            using var b = new SolidBrush(SystemColors.Highlight);
            e.Graphics.FillRectangle(b, (Width - 2) / 2, 0, 2, Height);
        }
    }

    private float[] PaneWidths()
    {
        var cols = _host.GetColumnWidths();
        return _panes.Select((_, i) => (float)cols[i * 2]).ToArray();
    }

    private void OnSplitterDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (e.Clicks == 2) // double-click: give all panes the same width
        {
            _dragStart = null;
            EqualizeWidths();
            return;
        }
        _dragStart = PaneWidths();
        _dragMin = _panes.Select(p => (float)p.MinimumPaneWidth).ToArray();
        _dragX = Cursor.Position.X;
    }

    private void OnSplitterMove(object? sender, MouseEventArgs e)
    {
        if (_dragStart == null || sender is not PaneSplitter s || e.Button != MouseButtons.Left) return;
        var w = RatioResize(_dragStart, _dragMin, s.Index, Cursor.Position.X - _dragX);
        for (var i = 0; i < _panes.Count; i++) _panes[i].Weight = w[i];
        ApplyWeights();
    }

    /// <summary>Pushes the panes' weights into the column styles without rebuilding the controls.</summary>
    private void ApplyWeights()
    {
        var sum = _panes.Sum(p => p.Weight);
        if (sum <= 0 || _host.ColumnStyles.Count != _panes.Count * 2 - 1) return;
        _host.SuspendLayout();
        for (var i = 0; i < _panes.Count; i++) _host.ColumnStyles[i * 2].Width = 100f * _panes[i].Weight / sum;
        _host.ResumeLayout(true);
        UpdateEqualButton();
    }

    private void EqualizeWidths()
    {
        foreach (var p in _panes) p.Weight = 1f;
        ApplyWeights();
    }

    /// <summary>True when every pane has the same share of the space (within half a percentage point).</summary>
    private bool WidthsEqual()
    {
        var sum = _panes.Sum(p => p.Weight);
        return sum <= 0 || _panes.All(p => Math.Abs(p.Weight / sum - 1f / _panes.Count) < 0.005f);
    }

    private void UpdateEqualButton()
    {
        if (_equalBtn != null) _equalBtn.Visible = _panes.Count > 1 && !WidthsEqual();
    }

    /// <summary>
    /// Moves the bar after pane <paramref name="edge"/> by <paramref name="dx"/> pixels. Dragging right widens the pane on
    /// the left of the bar, dragging left widens the pane on its right; the space comes from <b>all</b> other panes, each
    /// giving up width in proportion to its own width (none below its <paramref name="min"/>). The grow amount is chosen
    /// so the bar stays under the mouse.
    /// </summary>
    private static float[] RatioResize(float[] start, float[] min, int edge, int dx)
    {
        if (dx == 0) return (float[])start.Clone();
        var grow = dx > 0 ? edge : edge + 1;
        var startEdge = start.Take(edge + 1).Sum();
        var target = startEdge + dx;
        var max = Enumerable.Range(0, start.Length).Where(j => j != grow).Sum(j => Math.Max(0f, start[j] - min[j]));

        // the bar position is monotonic in the grow amount: binary-search the amount that puts it at the mouse
        float lo = 0, hi = max;
        for (var k = 0; k < 40 && hi - lo > 0.25f; k++)
        {
            var mid = (lo + hi) / 2;
            var pos = Distribute(start, min, grow, mid).Take(edge + 1).Sum();
            if (dx > 0 ? pos < target : pos > target) lo = mid; else hi = mid;
        }
        return Distribute(start, min, grow, (lo + hi) / 2);
    }

    /// <summary>Widens pane <paramref name="grow"/> by <paramref name="amount"/>, taking it from the others in proportion to their width.</summary>
    private static float[] Distribute(float[] start, float[] min, int grow, float amount)
    {
        var w = (float[])start.Clone();
        var givers = Enumerable.Range(0, w.Length).Where(j => j != grow && w[j] > min[j]).ToList();
        var left = amount;
        while (left > 0.01f && givers.Count > 0)
        {
            var sum = givers.Sum(j => w[j]);
            // a pane that would drop below the minimum gives only what it can; the rest is shared again by the others
            var capped = givers.Where(j => w[j] - left * w[j] / sum < min[j]).ToList();
            if (capped.Count == 0)
            {
                foreach (var j in givers) w[j] -= left * w[j] / sum;
                left = 0;
                break;
            }
            foreach (var j in capped) { left -= w[j] - min[j]; w[j] = min[j]; givers.Remove(j); }
        }
        w[grow] += amount - Math.Max(0, left);
        return w;
    }

    /// <summary>Current width ratios (sum 1), for the session and profiles.</summary>
    private List<float> CurrentWeights()
    {
        var sum = _panes.Sum(p => p.Weight);
        return _panes.Select(p => (float)Math.Round(p.Weight / sum, 4)).ToList();
    }

    private void SetActive(FilePane p)
    {
        if (_active == p) return;
        if (_active != null && _panes.Contains(_active)) _previous = _active;
        _active = p;
        UpdateMarkers();
        UpdatePathBar();
        SchedulePreview();
    }

    private void UpdateMarkers()
    {
        var target = _active == null ? null : GetTarget(_active);
        foreach (var p in _panes) { p.IsActive = p == _active; p.IsTarget = p == target; }
    }

    /// <summary>Where files go: the pane you used before this one, else the neighbour on the right/left.</summary>
    private FilePane? GetTarget(FilePane src)
    {
        if (_previous != null && _previous != src && _panes.Contains(_previous)) return _previous;
        var i = _panes.IndexOf(src);
        if (i + 1 < _panes.Count) return _panes[i + 1];
        if (i > 0) return _panes[i - 1];
        return null;
    }

    private void RefreshAll() { foreach (var p in _panes) p.Refresh(); }

    // ---------------------------------------------------------------- copy / move

    private void Transfer(bool move, FilePane? src = null)
    {
        src ??= _active;
        if (src == null) return;
        var items = src.SelectedPaths;
        if (items.Count == 0) { MessageBox.Show(this, Loc.T("msg.selectfirst"), Text); return; }
        var target = GetTarget(src);
        if (target == null) { MessageBox.Show(this, Loc.T("msg.needsecond"), Text); return; }
        if (target.CurrentPath.Length == 0) { MessageBox.Show(this, Loc.T("msg.targetpc"), Text); return; }

        if (move) ShellOps.Move(items, target.CurrentPath, Handle); else ShellOps.Copy(items, target.CurrentPath, Handle);
        RefreshAll();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F5: Transfer(false); return true;
            case Keys.F6: Transfer(true); return true;
            case Keys.F7: _active?.CreateFolder(); return true;
            case Keys.Control | Keys.T: NewPaneFromActive(); return true;
            case Keys.Control | Keys.W: if (_active != null) ClosePane(_active); return true;
            case Keys.Control | Keys.Tab:
            case Keys.Control | Keys.Shift | Keys.Tab:
                if (_active != null && _panes.Count > 1)
                {
                    var step = keyData.HasFlag(Keys.Shift) ? -1 : 1;
                    _panes[(_panes.IndexOf(_active) + step + _panes.Count) % _panes.Count].FocusList();
                }
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
