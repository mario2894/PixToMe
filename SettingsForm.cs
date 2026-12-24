using Windows.Media.Ocr;

namespace PixToMe;

/// <summary>Lets the user change the hotkey, OCR language and a few options.</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings settings;
    private readonly Func<Keys, Keys, bool> register;
    private readonly Action unregister;

    private readonly TextBox hotkeyBox = new() { ReadOnly = true, Width = 240, Cursor = Cursors.Hand };
    private readonly Label hotkeyHint = new() { AutoSize = true, ForeColor = Color.DimGray };
    private readonly ComboBox languageBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
    private readonly CheckBox clipboardBox = new() { Text = "Copy the text to the clipboard automatically", AutoSize = true };
    private readonly CheckBox startupBox = new() { Text = "Start PixToMe when Windows starts", AutoSize = true };

    private Keys newModifiers;
    private Keys newKey;
    private bool saved;

    private sealed record LanguageItem(string? Tag, string Name)
    {
        public override string ToString() => Name;
    }

    public SettingsForm(AppSettings settings, Func<Keys, Keys, bool> register, Action unregister)
    {
        this.settings = settings;
        this.register = register;
        this.unregister = unregister;
        newModifiers = settings.HotkeyModifiers;
        newKey = settings.HotkeyKey;

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Text = "PixToMe Settings";
        Icon = AppIcon.Create();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9.5F);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(14),
            Dock = DockStyle.Fill,
        };

        layout.Controls.Add(MakeLabel("Capture hotkey:"), 0, 0);
        layout.Controls.Add(hotkeyBox, 1, 0);
        hotkeyHint.Text = "Click the box, then press the new key combination.";
        layout.Controls.Add(hotkeyHint, 1, 1);

        layout.Controls.Add(MakeLabel("Text language:"), 0, 2);
        layout.Controls.Add(languageBox, 1, 2);

        layout.Controls.Add(clipboardBox, 0, 3);
        layout.SetColumnSpan(clipboardBox, 2);
        layout.Controls.Add(startupBox, 0, 4);
        layout.SetColumnSpan(startupBox, 2);

        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 12, 0, 0),
        };
        var cancel = new Button { Text = "Cancel", AutoSize = true };
        var save = new Button { Text = "Save", AutoSize = true };
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        layout.Controls.Add(buttons, 0, 5);
        layout.SetColumnSpan(buttons, 2);

        Controls.Add(layout);
        CancelButton = cancel;

        hotkeyBox.Text = HotkeyText.Format(newModifiers, newKey);
        // While the box has focus the current hotkey is switched off, so pressing it here
        // records it instead of starting a capture.
        hotkeyBox.Enter += (_, _) => unregister();
        hotkeyBox.Leave += (_, _) => RestoreOldHotkey();
        hotkeyBox.KeyDown += OnHotkeyBoxKeyDown;

        clipboardBox.Checked = settings.CopyToClipboard;
        startupBox.Checked = Startup.IsEnabled();
        FillLanguages();
    }

    private static Label MakeLabel(string text) =>
        new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 12, 3) };

    private void FillLanguages()
    {
        languageBox.Items.Add(new LanguageItem(null, "Windows default"));
        try
        {
            foreach (var lang in OcrEngine.AvailableRecognizerLanguages)
                languageBox.Items.Add(new LanguageItem(lang.LanguageTag, $"{lang.DisplayName} ({lang.LanguageTag})"));
        }
        catch
        {
            // OCR not available on this Windows; leave only the default entry.
        }

        languageBox.SelectedIndex = 0;
        for (int i = 1; i < languageBox.Items.Count; i++)
        {
            if (((LanguageItem)languageBox.Items[i]!).Tag == settings.OcrLanguage)
                languageBox.SelectedIndex = i;
        }
    }

    private void OnHotkeyBoxKeyDown(object? sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;

        if (HotkeyText.IsModifierKey(e.KeyCode))
        {
            hotkeyBox.Text = HotkeyText.Format(e.Modifiers, Keys.None) + " + …";
            return;
        }

        if (e.Modifiers == Keys.None && !HotkeyText.WorksAlone(e.KeyCode))
        {
            hotkeyHint.Text = "Use Ctrl, Alt or Shift with that key, or pick F1–F24 or Pause.";
            hotkeyHint.ForeColor = Color.Firebrick;
            return;
        }

        newModifiers = e.Modifiers;
        newKey = e.KeyCode;
        hotkeyBox.Text = HotkeyText.Format(newModifiers, newKey);
        hotkeyHint.Text = "Click Save to use this hotkey.";
        hotkeyHint.ForeColor = Color.DimGray;
    }

    private void RestoreOldHotkey()
    {
        if (!saved) register(settings.HotkeyModifiers, settings.HotkeyKey);
    }

    private void Save()
    {
        bool hotkeyChanged = newModifiers != settings.HotkeyModifiers || newKey != settings.HotkeyKey;
        if (hotkeyChanged && !register(newModifiers, newKey))
        {
            register(settings.HotkeyModifiers, settings.HotkeyKey);
            MessageBox.Show(this,
                $"{HotkeyText.Format(newModifiers, newKey)} is already used by another app. Please pick a different combination.",
                "Hotkey is taken", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!hotkeyChanged) register(settings.HotkeyModifiers, settings.HotkeyKey);

        settings.HotkeyModifiers = newModifiers;
        settings.HotkeyKey = newKey;
        settings.OcrLanguage = (languageBox.SelectedItem as LanguageItem)?.Tag;
        settings.CopyToClipboard = clipboardBox.Checked;
        saved = true;   // the new hotkey is live from here on, even if writing the file fails

        try
        {
            settings.Save();
            Startup.SetEnabled(startupBox.Checked);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "The settings are in use now, but could not be saved for next time:\n\n" + ex.Message,
                "PixToMe", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        RestoreOldHotkey();
        base.OnFormClosed(e);
    }
}
