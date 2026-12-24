namespace PixToMe;

/// <summary>The small window next to the selection that shows the recognized text.</summary>
internal sealed class ResultPopup : Form
{
    private readonly TextBox textBox;
    private readonly Button copyButton;
    private readonly Label status;

    public ResultPopup()
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Text = "PixToMe";
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        Font = new Font("Segoe UI", 9.5F);
        ClientSize = new Size(380, 190);
        MinimumSize = new Size(240, 140);

        textBox = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 11F),
            BorderStyle = BorderStyle.None,
        };
        var textHolder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8), BackColor = SystemColors.Window };
        textHolder.Controls.Add(textBox);

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(4),
        };
        var close = new Button { Text = "Close", AutoSize = true };
        close.Click += (_, _) => Close();
        copyButton = new Button { Text = "Copy", AutoSize = true, Enabled = false };
        copyButton.Click += (_, _) => CopyToClipboard();
        status = new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(3, 8, 12, 3) };
        bottom.Controls.Add(close);
        bottom.Controls.Add(copyButton);
        bottom.Controls.Add(status);

        Controls.Add(textHolder);
        Controls.Add(bottom);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }
        base.OnKeyDown(e);
    }

    public void ShowBusy()
    {
        textBox.Text = "";
        status.Text = "Reading text…";
        copyButton.Enabled = false;
    }

    public void ShowText(string text, bool alreadyCopied)
    {
        if (text.Length == 0)
        {
            status.Text = "No text found. Try selecting a slightly bigger area.";
            return;
        }
        textBox.Text = text;
        textBox.SelectionStart = textBox.TextLength;
        copyButton.Enabled = true;
        status.Text = alreadyCopied ? "Copied to clipboard" : "";
        textBox.Focus();
    }

    public void ShowError(string message)
    {
        textBox.Text = message;
        status.Text = "Could not read text";
    }

    public bool CopyToClipboard() => CopyToClipboard(textBox.Text, this);

    private static bool CopyToClipboard(string text, ResultPopup? popup)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try
        {
            Clipboard.SetText(text);
            if (popup != null) popup.status.Text = "Copied to clipboard";
            return true;
        }
        catch
        {
            if (popup != null) popup.status.Text = "Clipboard is busy, try Copy again";
            return false;
        }
    }

    public static bool TryCopy(string text) => CopyToClipboard(text, null);
}
