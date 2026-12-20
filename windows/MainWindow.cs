namespace KeyMacro;

internal sealed class MainWindow : Form
{
    private readonly Button _toggle;
    private readonly Button _themeToggle;
    private readonly Label _state = Ui.Label("停止中", Ui.Bold);
    private readonly Label _layerState = Ui.Label("", muted: true);
    private readonly Label _shortcutSummary = Ui.Label("", muted: true);
    private readonly Label _notice = Ui.Label("", muted: true);
    private readonly DataGridView _grid = Ui.Grid();
    private readonly Button _edit;
    private readonly Button _delete;
    private readonly Ui.LayerTab _normalLayer;
    private readonly Ui.LayerTab _skLayer;
    private readonly ComboBox _profilePicker = new Ui.ProfileComboBox();
    private readonly Button _deleteProfile;
    private readonly Dictionary<string, EditHistory> _history = new(StringComparer.Ordinal);
    private readonly ToolTip _tips = new();
    private ProfileSet _profiles = ProfileSet.FromLegacy([]);

    private EditHistory History
    {
        get
        {
            var name = _profiles.Profiles[_profiles.Active].Name;
            if (!_history.TryGetValue(name, out var history))
                _history.Add(name, history = new EditHistory());
            return history;
        }
    }

    private sealed class EditHistory
    {
        public readonly Stack<BindingEdit> Undo = new();
        public readonly Stack<BindingEdit> Redo = new();
    }
    private MacroEngine? _engine;
    private Binding[] _bindings = [];
    private Layer _layer;
    private int _refreshPosted;

    public event Action? ProfileChanged;

    public string ProfileName => _profiles.Profiles[_profiles.Active].Name;

    private sealed record BindingEdit(Binding[] Before, Binding[] After, Layer Layer,
        Binding[] BeforeSelection, Binding[] AfterSelection);

    public MainWindow()
    {
        Text = Program.AppName;
        Font = Ui.Body;
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Ui.Background;
        ForeColor = Ui.Ink;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(820, 540);
        MinimumSize = new Size(650, 410);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 18, 24, 12), ColumnCount = 1 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var size in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize })
            layout.RowStyles.Add(size == SizeType.Percent ? new RowStyle(size, 100) : new RowStyle(size));
        Controls.Add(layout);

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, 0, 0, 13) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var title = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
        title.Controls.Add(Ui.Label(Program.AppName, Ui.Title));
        title.Controls.Add(Ui.Label("キーとマウスの割り当て", muted: true));
        header.Controls.Add(title, 0, 0);
        var tools = Ui.Row(
            Ui.IconButton(Ui.Glyph.Save, "エクスポート", _tips, (_, _) => ExportBindings()),
            Ui.IconButton(Ui.Glyph.Open, "インポート", _tips, (_, _) => ImportBindings()),
            Ui.IconButton(Ui.Glyph.Keyboard, "ショートカット設定", _tips, (_, _) => EditShortcuts()),
            _themeToggle = Ui.IconButton(ThemeToggleGlyph(), ThemeToggleText(), _tips, (_, _) => ToggleTheme()));
        // Centered beside the on/off button, with a wider gap than between the tools themselves.
        tools.Dock = DockStyle.None;
        tools.Anchor = AnchorStyles.Right;
        tools.Margin = new Padding(0, 0, 12, 0);
        header.Controls.Add(tools, 1, 0);
        _toggle = Ui.IconButton(Ui.Glyph.Play, "有効にする", _tips, (_, _) => _engine?.Toggle(), primary: true);
        _toggle.Anchor = AnchorStyles.Right;
        header.Controls.Add(_toggle, 2, 0);
        layout.Controls.Add(header, 0, 0);

        var statusRow = Ui.Row(_state, _layerState);
        statusRow.Margin = new Padding(0, 0, 0, 13);
        layout.Controls.Add(statusRow, 0, 1);

        _profilePicker.SelectionChangeCommitted += (_, _) => SelectProfile(_profilePicker.SelectedIndex);
        var profileRow = Ui.Row(Ui.Label("プロファイル"), _profilePicker,
            Ui.IconButton(Ui.Glyph.Add, "新しいプロファイル", _tips, (_, _) => EditProfile(create: true)),
            Ui.IconButton(Ui.Glyph.Copy, "プロファイルを複製", _tips, (_, _) => DuplicateProfile()),
            Ui.IconButton(Ui.Glyph.Edit, "プロファイルの名前を変更", _tips, (_, _) => EditProfile(create: false)),
            _deleteProfile = Ui.IconButton(Ui.Glyph.Delete, "プロファイルを削除", _tips, (_, _) => DeleteProfile()));
        profileRow.Margin = new Padding(0, 0, 0, 8);
        layout.Controls.Add(profileRow, 0, 2);

        var layerTabs = Ui.Row(
            _normalLayer = LayerSelector("通常レイヤー", Layer.Normal),
            _skLayer = LayerSelector("SKレイヤー", Layer.Shift));
        layout.Controls.Add(layerTabs, 0, 3);

        _grid.MultiSelect = true;
        _grid.AddColumn("割り当て元", 27);
        _grid.AddColumn("動作", 26);
        _grid.AddColumn("内容", 47);
        _grid.SelectionChanged += (_, _) => UpdateSelection();
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].Tag is Binding binding)
                EditBinding(binding, false);
        };
        _grid.Paint += PaintEmpty;
        layout.Controls.Add(new Ui.TabFrame(_grid, _normalLayer, _skLayer), 0, 4);
        var bindingTools = Ui.Row(
            Ui.IconButton(Ui.Glyph.Add, "割り当てを追加", _tips, (_, _) => EditBinding(null, false)),
            _edit = Ui.IconButton(Ui.Glyph.Edit, "割り当てを編集", _tips, (_, _) => EditBinding(Selected, false)),
            _delete = Ui.IconButton(Ui.Glyph.Delete, "割り当てを削除", _tips, (_, _) => DeleteBindings()),
            Ui.IconButton(Ui.Glyph.Lightbulb, "例を追加", _tips, (_, _) => EditBinding(null, true)));
        bindingTools.Margin = new Padding(0, 8, 0, 0);
        layout.Controls.Add(bindingTools, 0, 5);
        layout.Controls.Add(_shortcutSummary, 0, 6);
        layout.ClientSizeChanged += (_, _) => _shortcutSummary.MaximumSize = new Size(
            Math.Max(1, layout.ClientSize.Width - layout.Padding.Horizontal - _shortcutSummary.Margin.Horizontal), 0);
        UpdateShortcutSummary(ShortcutKeys.Defaults);
        layout.Controls.Add(_notice, 0, 7);
        UpdateProfiles();
        Ui.ApplyTheme(this);
        RefreshGrid();
    }

    private static string ThemeToggleText() => Ui.Dark ? "ライトモードに切り替え" : "ダークモードに切り替え";

    private static string ThemeToggleGlyph() => Ui.Dark ? Ui.Glyph.Sun : Ui.Glyph.Moon;

    private void ToggleTheme()
    {
        bool dark = !Ui.Dark;
        bool wasError = _notice.ForeColor == Ui.Error;
        try
        {
            BindingStore.SaveTheme(dark);
            Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
            Ui.ApplyTheme(this);
            Ui.SetIcon(_themeToggle, ThemeToggleGlyph(), ThemeToggleText(), _tips);
            RefreshState();
            if (wasError)
                _notice.ForeColor = Ui.Error;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ReportError("表示モードを保存できませんでした。 " + error.Message);
        }
    }

    public void Attach(MacroEngine engine)
    {
        _engine = engine;
        engine.StateChanged += RefreshStateFromHook;
        engine.NextProfileRequested += PostNextProfile;
        try
        {
            engine.SetShortcuts(BindingStore.LoadShortcuts());
        }
        catch (Exception ex)
        {
            ReportError("ショートカット設定の読み込みに失敗しました。 " + ex.Message);
        }
        UpdateShortcutSummary(engine.Shortcuts);
        try
        {
            _profiles = BindingStore.LoadProfiles();
            var shortcuts = engine.Shortcuts;
            try
            {
                _profiles = BindingStore.MigrateProfileShortcut(_profiles, shortcuts);
                engine.SetShortcuts(shortcuts with { NextProfile = null });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                ReportError("プロファイル切り替えの割り当てを移行できませんでした。 " + error.Message);
                _profiles = BindingStore.LoadProfiles();
            }
            _bindings = _profiles.Profiles[_profiles.Active].Bindings;
            engine.ReplaceBindings(_bindings);
            foreach (var profile in _profiles.Profiles)
                engine.Shortcuts.ValidateBindings(profile.Bindings);
        }
        catch (Exception ex)
        {
            ReportError("設定の読み込みに失敗しました。 " + ex.Message);
        }
        UpdateProfiles();
        RefreshGrid();
        RefreshState();
    }

    private void UpdateProfiles()
    {
        _profilePicker.Items.Clear();
        _profilePicker.Items.AddRange(_profiles.Profiles.Select(profile => profile.Name).ToArray());
        _profilePicker.SelectedIndex = _profiles.Active;
        _deleteProfile.Enabled = _profiles.Profiles.Length > 1;
        ProfileChanged?.Invoke();
    }

    private void PostNextProfile()
    {
        try
        {
            BeginInvoke(() =>
            {
                if (IsWindowEnabled(Handle) && _profiles.Profiles.Length > 1)
                    SelectProfile((_profiles.Active + 1) % _profiles.Profiles.Length);
            });
        }
        catch (InvalidOperationException) { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr handle);

    private void SelectProfile(int index)
    {
        if (index < 0 || index >= _profiles.Profiles.Length || index == _profiles.Active)
            return;
        try { ChangeProfiles(_profiles with { Active = index }); }
        catch (Exception error)
        {
            UpdateProfiles();
            ReportError(error.Message);
        }
    }

    private void ChangeProfiles(ProfileSet profiles)
    {
        BindingStore.SaveProfiles(profiles);
        _profiles = profiles;
        var current = profiles.Profiles[profiles.Active];
        if (!ReferenceEquals(_bindings, current.Bindings))
        {
            _bindings = current.Bindings;
            _engine?.ReplaceBindings(_bindings);
            RefreshGrid();
        }
        UpdateProfiles();
        _notice.Text = $"プロファイル「{current.Name}」";
        _notice.ForeColor = Ui.Muted;
    }

    private void DuplicateProfile()
    {
        var current = _profiles.Profiles[_profiles.Active];
        string title = current.Name + " のコピー";
        string name = title;
        for (int number = 2; _profiles.Profiles.Any(profile => profile.Name == name); number++)
            name = $"{title} ({number})";
        try
        {
            ChangeProfiles(new ProfileSet(_profiles.Profiles.Length,
                [.. _profiles.Profiles, new(name, current.Bindings.ToArray())]));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ReportError(error.Message);
        }
    }

    private void EditProfile(bool create)
    {
        var current = _profiles.Profiles[_profiles.Active];
        using var dialog = new ProfileNameEditor(create ? "プロファイルを作成" : "プロファイルの名前を変更",
            create ? "" : current.Name, name =>
            {
                if (create)
                    ChangeProfiles(new ProfileSet(_profiles.Profiles.Length, [.. _profiles.Profiles, new(name, [])]));
                else if (name != current.Name)
                {
                    var profiles = _profiles.Profiles.ToArray();
                    profiles[_profiles.Active] = current with { Name = name };
                    ChangeProfiles(_profiles with { Profiles = profiles });
                    if (_history.Remove(current.Name, out var history))
                        _history[name] = history;
                }
            });
        dialog.ShowDialog(this);
    }

    private void DeleteProfile()
    {
        if (_profiles.Profiles.Length <= 1)
            return;
        var current = _profiles.Profiles[_profiles.Active];
        if (MessageBox.Show(this, $"プロファイル「{current.Name}」とその割り当てを削除しますか？", "プロファイルを削除",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        try
        {
            var profiles = _profiles.Profiles.Where((_, index) => index != _profiles.Active).ToArray();
            ChangeProfiles(new ProfileSet(Math.Min(_profiles.Active, profiles.Length - 1), profiles));
            _history.Remove(current.Name);
        }
        catch (Exception error) { ReportError(error.Message); }
    }

    private void EditShortcuts()
    {
        if (_engine is not { } engine)
            return;
        using var dialog = new ShortcutEditor(engine, shortcuts =>
        {
            foreach (var profile in _profiles.Profiles)
                shortcuts.ValidateBindings(profile.Bindings);
            BindingStore.SaveShortcuts(shortcuts);
            engine.SetShortcuts(shortcuts);
            UpdateShortcutSummary(shortcuts);
            _notice.Text = "ショートカット設定を保存しました";
            _notice.ForeColor = Ui.Muted;
        });
        dialog.ShowDialog(this);
    }

    private void UpdateShortcutSummary(ShortcutKeys shortcuts) =>
        _shortcutSummary.Text = $"有効・停止  {ButtonPicker.DisplayName(shortcuts.Toggle)}    シーケンス停止  {ButtonPicker.DisplayName(shortcuts.Stop)}";

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _engine?.StopForEditor();
    }

    private Ui.LayerTab LayerSelector(string text, Layer layer)
    {
        var button = new Ui.LayerTab
        {
            Text = text, MinimumSize = new Size(110, 36), Margin = new Padding(0, 0, 2, 0), Checked = layer == Layer.Normal
        };
        button.CheckedChanged += (_, _) =>
        {
            if (!button.Checked || _layer == layer)
                return;
            _layer = layer;
            RefreshGrid();
        };
        return button;
    }

    private Binding? Selected => _grid.SelectedRows.Count == 1 ? _grid.SelectedRows[0].Tag as Binding : null;

    private Binding[] SelectedBindings() => _grid.SelectedRows.Cast<DataGridViewRow>()
        .Select(row => row.Tag).OfType<Binding>().ToArray();

    private void RefreshGrid(Binding[]? selection = null)
    {
        _grid.Rows.Clear();
        var selectedRows = new List<DataGridViewRow>();
        foreach (var binding in _bindings.Where(item => item.Layer == _layer)
                     .OrderBy(item => item.Trigger.Device).ThenBy(item => item.Trigger.Code))
        {
            var detail = binding.Behavior switch
            {
                Behavior.Remap => ButtonPicker.DisplayName(binding.Output),
                Behavior.NextProfile => ButtonPicker.NextProfileName,
                Behavior.Shift => "押している間はSKレイヤー",
                _ => $"{binding.Steps.Length} ステップ  ·  " + (binding switch
                {
                    { Repeat: true } => "停止入力まで繰り返す",
                    { WhileHeld: true } => "押している間だけ繰り返す",
                    { RepeatCount: > 0 } => $"{binding.RepeatCount:N0}回",
                    _ => "1回"
                })
            };
            var row = _grid.Rows[_grid.Rows.Add(ButtonPicker.DisplayName(binding.Trigger),
                Ui.Behaviors.First(item => item.Value ==
                    (binding.Behavior == Behavior.NextProfile ? Behavior.Remap : binding.Behavior)).Label, detail)];
            row.Tag = binding;
            if (selection?.Contains(binding) == true)
                selectedRows.Add(row);
        }
        if (selection is not null)
        {
            if (selectedRows.Count > 0)
                _grid.CurrentCell = selectedRows[0].Cells[0];
            _grid.ClearSelection();
            foreach (var row in selectedRows)
                row.Selected = true;
        }
        UpdateSelection();
        _grid.Invalidate();
    }

    private void PaintEmpty(object? sender, PaintEventArgs e)
    {
        if (_grid.RowCount != 0)
            return;
        var area = _grid.ClientRectangle;
        area.Y += _grid.ColumnHeadersHeight;
        area.Height -= _grid.ColumnHeadersHeight;
        TextRenderer.DrawText(e.Graphics, "このレイヤーには割り当てがありません", Ui.Body, area, Ui.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private void UpdateSelection()
    {
        _edit.Enabled = Selected is not null;
        _delete.Enabled = _grid.SelectedRows.Count > 0;
    }

    private void EditBinding(Binding? current, bool example)
    {
        if (_engine is null)
            return;
        using var editor = new BindingEditor(_engine, _layer, current, example);
        editor.SaveBinding = binding => Save(_bindings.Where(item => item != current).Append(binding).ToArray(), [binding]);
        editor.ShowDialog(this);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Delete && _grid.ContainsFocus)
        {
            DeleteBindings();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Z))
        {
            Restore(History.Undo, History.Redo, undo: true);
            return true;
        }
        if (keyData == (Keys.Control | Keys.Y))
        {
            Restore(History.Redo, History.Undo, undo: false);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void DeleteBindings()
    {
        var selected = SelectedBindings().ToHashSet();
        if (selected.Count == 0)
            return;
        try { Save(_bindings.Where(item => !selected.Contains(item)).ToArray(), []); }
        catch (Exception ex) { ReportError(ex.Message); }
    }

    private void Save(Binding[] bindings, Binding[] selection, bool pause = false)
    {
        if (_bindings.SequenceEqual(bindings))
        {
            if (pause)
                _engine?.Pause();
            return;
        }
        var edit = new BindingEdit(_bindings, bindings, _layer, SelectedBindings(), selection);
        Apply(edit.After, edit.Layer, edit.AfterSelection, pause);
        History.Undo.Push(edit);
        History.Redo.Clear();
    }

    private void Restore(Stack<BindingEdit> from, Stack<BindingEdit> to, bool undo)
    {
        if (!from.TryPeek(out var edit))
            return;
        try
        {
            Apply(undo ? edit.Before : edit.After, edit.Layer, undo ? edit.BeforeSelection : edit.AfterSelection);
            from.Pop();
            to.Push(edit);
        }
        catch (Exception ex) { ReportError(ex.Message); }
    }

    private void Apply(Binding[] bindings, Layer layer, Binding[] selection, bool pause = false)
    {
        _engine?.Shortcuts.ValidateBindings(bindings);
        var profiles = _profiles.Profiles.ToArray();
        profiles[_profiles.Active] = profiles[_profiles.Active] with { Bindings = bindings };
        var updated = _profiles with { Profiles = profiles };
        BindingStore.SaveProfiles(updated);
        _profiles = updated;
        if (pause)
            _engine?.Pause();
        _bindings = bindings;
        _engine?.ReplaceBindings(bindings);
        _layer = layer;
        (layer == Layer.Normal ? _normalLayer : _skLayer).Checked = true;
        _notice.Text = "設定を保存しました";
        _notice.ForeColor = Ui.Muted;
        RefreshGrid(selection);
    }

    private const string SettingsFilter = "Kitajimacro 設定 (*.json)|*.json";

    private void ExportBindings()
    {
        bool includeCommands = false;
        if (_bindings.Any(BindingStore.HasCommands))
        {
            var choice = MessageBox.Show(this,
                "コマンドを含む割り当ても保存しますか？ 共有用なら「いいえ」を選んでください。",
                "設定のエクスポート", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (choice == DialogResult.Cancel)
                return;
            includeCommands = choice == DialogResult.Yes;
        }
        using var dialog = new SaveFileDialog
        {
            Title = "現在のプロファイルをエクスポート", Filter = SettingsFilter, FileName = "kitajimacro.json", OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            BindingStore.SaveExchange(dialog.FileName, _bindings, includeCommands);
            _notice.ForeColor = Ui.Muted;
            _notice.Text = "設定をエクスポートしました";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ReportError(ex.Message);
        }
    }

    private void ImportBindings()
    {
        using var dialog = new OpenFileDialog { Title = "現在のプロファイルにインポート", Filter = SettingsFilter };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            var incoming = BindingStore.LoadExchange(dialog.FileName, out int excluded);
            using var review = new ImportReview(incoming, excluded);
            if (review.ShowDialog(this) != DialogResult.OK)
                return;
            var selected = review.IncludeCommands ? incoming : incoming.Where(item => !BindingStore.HasCommands(item)).ToArray();
            Save(selected, [], pause: true);
            _notice.ForeColor = Ui.Muted;
            _notice.Text = $"{selected.Length}件をインポートしました。マクロは停止中です。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            ReportError(ex.Message);
        }
    }

    private void RefreshStateFromHook()
    {
        if (!IsHandleCreated || Interlocked.Exchange(ref _refreshPosted, 1) != 0)
            return;
        try
        {
            BeginInvoke(() =>
            {
                Interlocked.Exchange(ref _refreshPosted, 0);
                RefreshState();
            });
        }
        catch (InvalidOperationException) { Interlocked.Exchange(ref _refreshPosted, 0); }
    }

    private void RefreshState()
    {
        if (_engine is null)
            return;
        var (enabled, shift) = _engine.State;
        Ui.SetIcon(_toggle, enabled ? Ui.Glyph.Stop : Ui.Glyph.Play, enabled ? "停止する" : "有効にする", _tips);
        _state.Text = enabled ? "● 有効" : "○ 停止中";
        _state.ForeColor = enabled ? Ui.Success : Ui.Muted;
        _layerState.Text = enabled ? (shift ? "SKレイヤーで動作中" : "設定画面の外で通常レイヤーが動作します") : "";
    }

    public void ReportError(string error)
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(() => ReportError(error)); }
            catch (InvalidOperationException) { }
            return;
        }
        if (IsDisposed)
            return;
        _notice.Text = error;
        _notice.ForeColor = Ui.Error;
    }
}
