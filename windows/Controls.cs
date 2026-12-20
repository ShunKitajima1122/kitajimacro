using System.Runtime.InteropServices;

namespace KeyMacro;

internal static class Ui
{
    internal static bool Dark => Application.IsDarkModeEnabled;
    internal static Color Background => Dark ? Color.FromArgb(26, 30, 39) : Color.FromArgb(246, 248, 252);
    internal static Color Ink => Dark ? Color.FromArgb(231, 236, 246) : Color.FromArgb(24, 34, 56);
    internal static Color Muted => Dark ? Color.FromArgb(169, 181, 202) : Color.FromArgb(78, 91, 113);
    internal static Color Error => Dark ? Color.LightSalmon : Color.Firebrick;
    internal static Color Success => Dark ? Color.FromArgb(114, 221, 178) : Color.FromArgb(0, 108, 75);
    private static Color Accent => Dark ? Color.FromArgb(55, 87, 179) : Color.FromArgb(42, 74, 171);
    private static Color Surface => Dark ? Color.FromArgb(35, 41, 54) : Color.White;
    private static Color Border => Dark ? Color.FromArgb(76, 89, 113) : Color.FromArgb(205, 214, 229);
    private static Color Selected => Dark ? Color.FromArgb(53, 74, 118) : Color.FromArgb(218, 230, 255);
    private static Color HeaderBack => Dark ? Color.FromArgb(43, 52, 70) : Color.FromArgb(235, 240, 249);
    private static Color TabIdle => Dark ? Color.FromArgb(31, 36, 47) : Color.FromArgb(225, 230, 239);
    private static Color TabHover => Dark ? Color.FromArgb(37, 44, 59) : Color.FromArgb(230, 235, 245);

    private sealed class StyledButton(bool primary) : Button
    {
        public void ApplyColors()
        {
            BackColor = primary ? Accent : Surface;
            ForeColor = primary ? Color.White : Ink;
            FlatAppearance.BorderColor = primary ? Accent : Border;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled || !Dark)
            {
                base.OnPaint(e);
                return;
            }

            // Flat buttons otherwise draw disabled text with a low-contrast dark shade.
            e.Graphics.Clear(Surface);
            using var border = new Pen(Border);
            e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    private sealed class StyledLabel(bool muted) : Label
    {
        public void ApplyColors() => ForeColor = muted ? Muted : Ink;
    }

    // A layer selector drawn as a tab. The selected tab takes the color of the table's header row
    // and TabFrame leaves the table's border open beneath it, so the two read as one piece.
    internal sealed class LayerTab : RadioButton
    {
        private bool _hover;

        public LayerTab()
        {
            Appearance = Appearance.Button;
            FlatStyle = FlatStyle.Flat;
            TextAlign = ContentAlignment.MiddleCenter;
            AutoSize = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            Invalidate();
            base.OnCheckedChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Checked ? HeaderBack : _hover ? TabHover : TabIdle);
            using var border = new Pen(Border);
            e.Graphics.DrawLines(border, new Point[]
            {
                new(0, Height - 1), new(0, 0), new(Width - 1, 0), new(Width - 1, Height - 1)
            });
            TextRenderer.DrawText(e.Graphics, Text, Checked ? Bold : Font, ClientRectangle, Checked ? Ink : Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
        }
    }

    // Hosts the table under the layer tabs and draws its border in place of the grid's own,
    // leaving the top edge open beneath the selected tab.
    internal sealed class TabFrame : Panel
    {
        private readonly LayerTab[] _tabs;

        public TabFrame(DataGridView grid, params LayerTab[] tabs)
        {
            _tabs = tabs;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            Padding = new Padding(1);
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            grid.BorderStyle = BorderStyle.None;
            grid.Dock = DockStyle.Fill;
            // The frame is the header row's top and left edge; header cells keep only their dividers.
            grid.AdvancedColumnHeadersBorderStyle.Top = DataGridViewAdvancedCellBorderStyle.None;
            grid.AdvancedColumnHeadersBorderStyle.Left = DataGridViewAdvancedCellBorderStyle.None;
            grid.AdvancedColumnHeadersBorderStyle.Right = DataGridViewAdvancedCellBorderStyle.Single;
            grid.AdvancedColumnHeadersBorderStyle.Bottom = DataGridViewAdvancedCellBorderStyle.Single;
            Controls.Add(grid);
            foreach (var tab in tabs)
            {
                tab.CheckedChanged += (_, _) => Invalidate();
                tab.LocationChanged += (_, _) => Invalidate();
                tab.SizeChanged += (_, _) => Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var border = new Pen(Border);
            e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            if (_tabs.FirstOrDefault(tab => tab.Checked) is not { } selected)
                return;
            var tab = RectangleToClient(selected.RectangleToScreen(selected.ClientRectangle));
            using var opening = new Pen(HeaderBack);
            e.Graphics.DrawLine(opening, Math.Max(1, tab.Left + 1), 0, Math.Min(Width - 2, tab.Right - 2), 0);
        }
    }

    internal static readonly Font Body = new("Yu Gothic UI", 10F);
    internal static readonly Font Bold = new("Yu Gothic UI", 10F, FontStyle.Bold);
    internal static readonly Font Title = new("Yu Gothic UI", 23F, FontStyle.Bold);
    // Windows 11 ships Segoe Fluent Icons; Windows 10 has Segoe MDL2 Assets with the same code points.
    private static readonly Font Icons = new(
        FontFamily.Families.Any(family => family.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 12F);

    internal static class Glyph
    {
        internal const string Add = "\uE710", Edit = "\uE70F", Delete = "\uE74D", Copy = "\uE8C8",
            Play = "\uE768", Stop = "\uE71A", Save = "\uE74E", Open = "\uE838", Keyboard = "\uE765",
            Sun = "\uE706", Moon = "\uE708", Lightbulb = "\uE82F";
    }

    internal static Button Button(string text, EventHandler click, bool primary = false)
    {
        var button = new StyledButton(primary)
        {
            Text = text, AutoSize = true, MinimumSize = new Size(68, 34),
            Padding = new Padding(10, 0, 10, 0), Margin = new Padding(0, 0, 8, 0),
            FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false
        };
        button.ApplyColors();
        button.Click += click;
        return button;
    }

    internal static Button IconButton(string glyph, string name, ToolTip tips, EventHandler click, bool primary = false)
    {
        var button = Button(glyph, click, primary);
        button.Font = Icons;
        button.MinimumSize = new Size(40, 34);
        button.Padding = new Padding(4, 0, 4, 0);
        SetIcon(button, glyph, name, tips);
        return button;
    }

    internal static void SetIcon(Button button, string glyph, string name, ToolTip tips)
    {
        button.Text = glyph;
        button.AccessibleName = name;
        tips.SetToolTip(button, name);
    }

    internal static Label Label(string text, Font? font = null, bool muted = false)
    {
        var label = new StyledLabel(muted)
        {
            Text = text, Font = font ?? Body,
            AutoSize = true, Margin = new Padding(0, 4, 8, 4), Anchor = AnchorStyles.Left
        };
        label.ApplyColors();
        return label;
    }

    internal static void ApplyTheme(Control control)
    {
        switch (control)
        {
            case Form form:
                form.BackColor = Background;
                form.ForeColor = Ink;
                if (form.IsHandleCreated)
                {
                    const int UseImmersiveDarkMode = 20;
                    int dark = Dark ? 1 : 0;
                    DwmSetWindowAttribute(form.Handle, UseImmersiveDarkMode, in dark, sizeof(int));
                }
                break;
            case StyledButton button:
                button.ApplyColors();
                break;
            case StyledLabel label:
                label.ApplyColors();
                break;
            case ProfileComboBox combo:
                combo.ApplyColors();
                break;
            case DataGridView grid:
                ApplyGridColors(grid);
                ApplyNativeTheme(grid);
                break;
        }
        foreach (Control child in control.Controls)
            ApplyTheme(child);
        control.Invalidate();
    }

    // WinForms gives a grid and its scroll bars the dark native theme only when their handles are
    // created, so switching modes afterwards would leave the scroll bars in the previous mode.
    private static void ApplyNativeTheme(Control control)
    {
        if (control.IsHandleCreated)
            SetWindowTheme(control.Handle, Dark ? "DarkMode_Explorer" : null, null);
        foreach (Control child in control.Controls)
            ApplyNativeTheme(child);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, in int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr handle, string? subAppName, string? subIdList);

    internal static FlowLayoutPanel Row(params Control[] children)
    {
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = Padding.Empty
        };
        row.Controls.AddRange(children);
        return row;
    }

    internal static TableLayoutPanel WithCapture(Form owner, MacroEngine engine, ButtonPicker picker, bool trigger = false)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 2, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(picker, 0, 0);
        var capture = Button("入力を取得", (_, _) =>
        {
            if (CaptureInput(owner, engine, trigger) is { } result)
                picker.Value = result;
        });
        capture.Margin = new Padding(8, 0, 0, 0);
        row.Controls.Add(capture, 1, 0);
        return row;
    }

    private static ButtonId? CaptureInput(Form owner, MacroEngine engine, bool trigger)
    {
        using var prompt = new Form
        {
            Text = "入力を取得", Font = Body, ForeColor = Ink, BackColor = Background,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            ControlBox = false, ShowInTaskbar = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(18)
        };
        prompt.Controls.Add(new Label
        {
            AutoSize = true, Dock = DockStyle.Fill, Text = "キー・マウスボタン・ホイールを操作してください。\nEscでキャンセル"
        });
        ButtonId? result = null;
        Action<ButtonId?> complete = value =>
        {
            try
            {
                prompt.BeginInvoke(() =>
                {
                    result = value;
                    prompt.DialogResult = value is null ? DialogResult.Cancel : DialogResult.OK;
                });
            }
            catch (InvalidOperationException) { }
        };
        prompt.Shown += (_, _) => engine.BeginCapture(trigger, complete);
        try
        {
            return prompt.ShowDialog(owner) == DialogResult.OK ? result : null;
        }
        finally
        {
            engine.EndCapture(complete);
        }
    }

    internal static ComboBox Combo() => new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, IntegralHeight = false, DropDownHeight = 320,
        Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 3, 0, 3)
    };

    internal sealed class ProfileComboBox : ComboBox
    {
        public ProfileComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            IntegralHeight = false;
            DropDownHeight = 320;
            Width = 190;
            // Keeps the profile name apart from the profile buttons that follow it.
            Margin = new Padding(0, 3, 16, 3);
        }

        public void ApplyColors()
        {
            bool changed = BackColor != Surface || ForeColor != Ink;
            BackColor = Surface;
            ForeColor = Ink;
            // The native drop-down caches the visual style assigned at handle creation.
            if (changed && IsHandleCreated)
                RecreateHandle();
        }
    }

    internal static DataGridView Grid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle,
            AutoGenerateColumns = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, ReadOnly = true, MultiSelect = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ColumnHeadersHeight = 36,
            RowTemplate = { Height = 33 },
            EnableHeadersVisualStyles = false, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { Font = Bold },
            DefaultCellStyle = new DataGridViewCellStyle { Padding = new Padding(7, 0, 5, 0) }
        };
        ApplyGridColors(grid);
        return grid;
    }

    private static void ApplyGridColors(DataGridView grid)
    {
        grid.BackgroundColor = Surface;
        grid.GridColor = Dark ? Color.FromArgb(53, 62, 79) : Color.FromArgb(227, 231, 241);
        grid.ColumnHeadersDefaultCellStyle.BackColor = HeaderBack;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
        grid.DefaultCellStyle.BackColor = Surface;
        grid.DefaultCellStyle.ForeColor = Ink;
        grid.DefaultCellStyle.SelectionBackColor = Selected;
        grid.DefaultCellStyle.SelectionForeColor = Ink;
    }

    internal static void AddColumn(this DataGridView grid, string title, float weight)
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title, FillWeight = weight, SortMode = DataGridViewColumnSortMode.NotSortable
        });
    }

    internal static (string Label, Behavior Value)[] Behaviors { get; } =
        [("入力の置き換え", Behavior.Remap), ("シーケンス", Behavior.Sequence), ("SKキー", Behavior.Shift)];

    internal static (string Label, Operation Value)[] Operations { get; } =
    [
        ("押して離す", Operation.Tap), ("押下", Operation.Down), ("解放", Operation.Up),
        ("長押し", Operation.Hold), ("待機", Operation.Wait), ("文字入力", Operation.Text), ("コマンド実行", Operation.Command)
    ];

    internal static string Describe(Step step)
    {
        var values = new List<string>(2);
        if (step.UsesButton)
            values.Add(ButtonPicker.DisplayName(step.Button));
        if (step.UsesTime)
            values.Add($"{step.Milliseconds:N0} ms");
        if (step.UsesValue)
            values.Add(step.Value.ReplaceLineEndings(" "));
        return string.Join("   ", values);
    }
}

internal sealed class ButtonPicker : ComboBox
{
    internal const string NextProfileName = "次のプロファイルへ切り替え";
    internal static readonly ButtonId NextProfileChoice = new(Device.Keyboard, -1);
    private sealed record Choice(ButtonId Id, string Label)
    {
        public override string ToString() => Label;
    }

    private static readonly Dictionary<int, string> CommonKeys = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x10D] = "テンキー Enter",
        [0x14] = "Caps Lock", [0x16] = "IME On", [0x1A] = "IME Off",
        [0x1B] = "Esc", [0x20] = "Space",
        [0x21] = "Page Up", [0x22] = "Page Down", [0x25] = "←", [0x26] = "↑", [0x27] = "→", [0x28] = "↓",
        [0x2C] = "Print Screen", [0x5B] = "左 Windows", [0x5C] = "右 Windows",
        [0xA0] = "左 Shift", [0xA1] = "右 Shift", [0xA2] = "左 Ctrl", [0xA3] = "右 Ctrl",
        [0xA4] = "左 Alt", [0xA5] = "右 Alt", [0x1C] = "変換", [0x1D] = "無変換",
        [0xBA] = "OEM 1（JIS コロン / US セミコロン）", [0xBB] = "OEM Plus",
        [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/",
        [0xC0] = "OEM 3（JIS @）", [0xDB] = "OEM 4（[）",
        [0xDC] = "OEM 5（JIS ¥）", [0xDD] = "OEM 6（]）",
        [0xDE] = "OEM 7（JIS ^）", [0xE2] = "OEM 102（JIS ろ）"
    };

    public ButtonPicker(ShortcutKeys? reserved = null, bool allowProfileSwitch = false)
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        IntegralHeight = false;
        DropDownHeight = 360;
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
        Margin = new Padding(0, 3, 0, 3);
        var keys = Enumerable.Range(8, 247)
            .Where(code => code is not (0x10 or 0x11 or 0x12 or 0xE7) &&
                (CommonKeys.ContainsKey(code) || Enum.IsDefined((Keys)code)))
            .Append(0x10D)
            .Select(code => new ButtonId(Device.Keyboard, code));
        var buttons = keys.Concat(Enumerable.Range(1, 7).Select(code => new ButtonId(Device.Mouse, code)));
        if (allowProfileSwitch)
            Items.Add(new Choice(NextProfileChoice, NextProfileName));
        Items.AddRange(buttons.Where(id => reserved?.Contains(id) != true)
            .Select(id => new Choice(id, DisplayName(id))).ToArray());
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ButtonId Value
    {
        get => SelectedItem is Choice choice ? choice.Id : default;
        set
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i] is Choice choice && choice.Id == value)
                {
                    SelectedIndex = i;
                    return;
                }
            }
            if (!value.IsValid)
            {
                SelectedIndex = -1;
                return;
            }
            SelectedIndex = Items.Add(new Choice(value, DisplayName(value)));
        }
    }

    internal static string DisplayName(ButtonId button)
    {
        if (button.Device == Device.Mouse)
        {
            return button.Code switch
            {
                1 => "マウス 左", 2 => "マウス 右", 3 => "マウス 中央",
                4 => "マウス X1", 5 => "マウス X2", 6 => "ホイール 上", 7 => "ホイール 下", _ => $"マウス {button.Code}"
            };
        }
        if (CommonKeys.TryGetValue(button.Code, out var label))
            return label;
        if (button.Code is >= '0' and <= '9')
            return ((char)button.Code).ToString();
        if (button.Code is >= 0x60 and <= 0x69)
            return $"テンキー {button.Code - 0x60}";
        return Enum.IsDefined((Keys)button.Code) ? ((Keys)button.Code).ToString() : $"VK 0x{button.Code:X2}";
    }
}
