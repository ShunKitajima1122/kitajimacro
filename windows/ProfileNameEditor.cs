namespace KeyMacro;

internal sealed class ProfileNameEditor : Form
{
    public ProfileNameEditor(string title, string name, Action<string> save)
    {
        Text = title;
        Font = Ui.Body;
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(400, 115);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1 };
        Controls.Add(layout);
        var input = new TextBox { Text = name, Dock = DockStyle.Top };
        layout.Controls.Add(Ui.Label("名前"));
        layout.Controls.Add(input);
        var confirm = Ui.Button("保存", (_, _) =>
        {
            try
            {
                save(input.Text.Trim());
                DialogResult = DialogResult.OK;
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }, primary: true);
        var cancel = Ui.Button("キャンセル", (_, _) => DialogResult = DialogResult.Cancel);
        var footer = Ui.Row(confirm, cancel);
        footer.FlowDirection = FlowDirection.RightToLeft;
        layout.Controls.Add(footer);
        AcceptButton = confirm;
        CancelButton = cancel;
        Shown += (_, _) => input.SelectAll();
    }
}
