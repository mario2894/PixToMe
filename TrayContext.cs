namespace PixToMe;

/// <summary>Runs PixToMe in the system tray and listens for the capture hotkey.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly NotifyIcon tray;
    private readonly HotkeyManager hotkey = new();
    private readonly AppSettings settings = AppSettings.Load();
    private CaptureForm? capture;
    private SettingsForm? settingsForm;

    public TrayContext()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Capture text", null, (_, _) => StartCapture());
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        tray = new NotifyIcon
        {
            Icon = AppIcon.Create(),
            ContextMenuStrip = menu,
            Visible = true,
        };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) StartCapture();
        };

        hotkey.Pressed += StartCapture;
        string keys = HotkeyText.Format(settings.HotkeyModifiers, settings.HotkeyKey);
        if (hotkey.Register(settings.HotkeyModifiers, settings.HotkeyKey))
        {
            tray.ShowBalloonTip(3000, "PixToMe is running",
                $"Press {keys} to read text from the screen.", ToolTipIcon.Info);
        }
        else
        {
            tray.ShowBalloonTip(6000, "Hotkey is taken",
                $"Another app already uses {keys}. Right-click the PixToMe tray icon and open Settings to pick a different one.",
                ToolTipIcon.Warning);
        }
        UpdateTooltip();
    }

    private void UpdateTooltip()
    {
        string text = $"PixToMe ({HotkeyText.Format(settings.HotkeyModifiers, settings.HotkeyKey)})";
        tray.Text = text.Length > 63 ? text[..63] : text;
    }

    private void StartCapture()
    {
        if (capture != null) return;   // already capturing

        CaptureForm form;
        try
        {
            // Taking the screenshot fails while Windows shows a secure screen
            // (lock screen, UAC prompt, Ctrl+Alt+Del). Don't let that end the app.
            form = new CaptureForm(settings);
        }
        catch (Exception ex)
        {
            tray.ShowBalloonTip(4000, "Can't capture right now",
                "Windows did not allow a screenshot at this moment. Try again.", ToolTipIcon.Warning);
            System.Diagnostics.Debug.WriteLine(ex);
            return;
        }

        capture = form;
        form.FormClosed += (_, _) =>
        {
            capture = null;   // a closed window disposes itself
        };
        form.Show();
        form.Activate();
    }

    private void ShowSettings()
    {
        if (settingsForm != null)
        {
            settingsForm.Activate();
            return;
        }

        settingsForm = new SettingsForm(settings,
            register: (mods, key) => hotkey.Register(mods, key),
            unregister: hotkey.Unregister);
        settingsForm.FormClosed += (_, _) =>
        {
            settingsForm = null;
            UpdateTooltip();
        };
        settingsForm.Show();
        settingsForm.Activate();
    }

    protected override void ExitThreadCore()
    {
        capture?.Close();
        settingsForm?.Close();
        hotkey.Dispose();
        tray.Visible = false;
        tray.Dispose();
        base.ExitThreadCore();
    }
}
