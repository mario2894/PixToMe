using System.Drawing.Imaging;

namespace PixToMe;

/// <summary>
/// Freezes the screen under a light shadow. The user drags a box, the box is shown at full
/// brightness, and the recognized text appears in a popup next to it.
/// </summary>
internal sealed class CaptureForm : Form
{
    /// <summary>How dark the shadow is (0–255). Lightshot is darker; this keeps the screen readable.</summary>
    private const int ShadowAlpha = 80;

    private static readonly Color AccentColor = Color.FromArgb(0, 120, 215);

    private readonly AppSettings settings;
    private readonly Rectangle virtualBounds;
    private readonly Bitmap screenshot;
    private readonly SolidBrush shadowBrush = new(Color.FromArgb(ShadowAlpha, 0, 0, 0));

    private Point dragStart;
    private bool dragging;
    private Rectangle selection;   // in this window's coordinates
    private ResultPopup? popup;
    private bool closing;

    public CaptureForm(AppSettings settings)
    {
        this.settings = settings;

        // Take the picture of every monitor before this window appears.
        virtualBounds = SystemInformation.VirtualScreen;
        screenshot = new Bitmap(virtualBounds.Width, virtualBounds.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(screenshot))
            g.CopyFromScreen(virtualBounds.Location, Point.Empty, virtualBounds.Size);

        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = virtualBounds;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        Text = "PixToMe capture";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    private float Px(float logicalPixels) => logicalPixels * DeviceDpi / 96f;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Bounds = virtualBounds;   // make sure Windows did not resize us for a different monitor scale
        Activate();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        // This window always covers every monitor exactly, so ignore the suggested new size.
        e.Cancel = true;
        Bounds = virtualBounds;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        closing = true;
        base.OnFormClosing(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Everything is drawn in OnPaint; skipping the background avoids flicker.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.DrawImage(screenshot, ClientRectangle, new Rectangle(Point.Empty, screenshot.Size), GraphicsUnit.Pixel);

        using (var shadow = new Region(ClientRectangle))
        {
            if (HasSelection) shadow.Exclude(selection);
            g.FillRegion(shadowBrush, shadow);
        }

        if (HasSelection)
        {
            using var pen = new Pen(AccentColor, Math.Max(1, Px(1)));
            g.DrawRectangle(pen, selection.X, selection.Y, selection.Width - 1, selection.Height - 1);
            if (dragging) DrawLabel(g, $"{selection.Width} × {selection.Height}", selection.Location, above: true);
        }
        else if (!dragging)
        {
            Rectangle primary = Screen.PrimaryScreen?.Bounds ?? virtualBounds;
            var hintPoint = new Point(primary.X - virtualBounds.X + primary.Width / 2, primary.Y - virtualBounds.Y + (int)Px(40));
            DrawLabel(g, "Drag over the text you want to read.   Esc to cancel", hintPoint, above: false, centered: true);
        }
    }

    private void DrawLabel(Graphics g, string text, Point anchor, bool above, bool centered = false)
    {
        using var font = new Font("Segoe UI", Px(13), GraphicsUnit.Pixel);
        SizeF size = g.MeasureString(text, font);
        float pad = Px(6);
        float width = size.Width + 2 * pad, height = size.Height + pad;
        float x = centered ? anchor.X - width / 2 : anchor.X;
        float y = above ? anchor.Y - height - Px(4) : anchor.Y;
        if (y < 0) y = anchor.Y + Px(4);   // no room above: put it inside the box

        using var background = new SolidBrush(Color.FromArgb(200, 30, 30, 30));
        g.FillRectangle(background, x, y, width, height);
        g.DrawString(text, font, Brushes.White, x + pad, y + pad / 2);
    }

    private bool HasSelection => selection.Width > 0 && selection.Height > 0;

    private void InvalidateAround(Rectangle r)
    {
        // Repaint the box plus room for its border and size label.
        int margin = (int)Px(40);
        Invalidate(Rectangle.Inflate(r, margin, margin));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right)
        {
            Close();
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        // Starting a new box replaces the previous result.
        var oldPopup = popup;
        popup = null;
        oldPopup?.Close();

        dragging = true;
        dragStart = e.Location;
        selection = Rectangle.Empty;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;

        Rectangle old = selection;
        selection = Rectangle.FromLTRB(
            Math.Min(dragStart.X, e.X), Math.Min(dragStart.Y, e.Y),
            Math.Max(dragStart.X, e.X), Math.Max(dragStart.Y, e.Y));
        selection.Intersect(ClientRectangle);
        InvalidateAround(Rectangle.Union(old, selection));
    }

    protected override async void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!dragging || e.Button != MouseButtons.Left) return;
        dragging = false;

        if (selection.Width < 4 || selection.Height < 4)
        {
            selection = Rectangle.Empty;   // a click, not a drag
            Invalidate();
            return;
        }
        Invalidate();
        await ReadSelectionAsync();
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

    private async Task ReadSelectionAsync()
    {
        Rectangle area = Rectangle.Intersect(selection, new Rectangle(Point.Empty, screenshot.Size));
        if (area.Width < 1 || area.Height < 1) return;
        var screenArea = new Rectangle(area.X + virtualBounds.X, area.Y + virtualBounds.Y, area.Width, area.Height);

        var myPopup = new ResultPopup();
        popup = myPopup;
        // Closing the popup (Close button, X or Esc) ends the capture.
        myPopup.FormClosed += (_, _) =>
        {
            if (popup == myPopup && !closing) Close();
        };

        // Show it on the same monitor first so it gets that monitor's scaling, then place it.
        myPopup.Location = screenArea.Location;
        myPopup.Show(this);
        myPopup.Location = PlaceNextTo(screenArea, myPopup.Size, Screen.FromRectangle(screenArea).WorkingArea);
        myPopup.ShowBusy();

        try
        {
            string text;
            using (Bitmap crop = screenshot.Clone(area, screenshot.PixelFormat))
                text = await OcrService.RecognizeAsync(crop, settings.OcrLanguage);

            if (popup != myPopup || myPopup.IsDisposed) return;   // user already moved on
            bool copied = settings.CopyToClipboard && ResultPopup.TryCopy(text);
            myPopup.ShowText(text, copied);
        }
        catch (Exception ex)
        {
            if (popup == myPopup && !myPopup.IsDisposed) myPopup.ShowError(ex.Message);
        }
    }

    /// <summary>Puts the popup to the right of the box, or left, below or above when there is no room.</summary>
    private static Point PlaceNextTo(Rectangle box, Size size, Rectangle screen)
    {
        const int gap = 10;
        int ClampX(int x) => Math.Clamp(x, screen.Left, Math.Max(screen.Left, screen.Right - size.Width));
        int ClampY(int y) => Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - size.Height));

        Point[] candidates =
        {
            new(box.Right + gap, ClampY(box.Top)),                 // right
            new(box.Left - gap - size.Width, ClampY(box.Top)),     // left
            new(ClampX(box.Left), box.Bottom + gap),               // below
            new(ClampX(box.Left), box.Top - gap - size.Height),    // above
        };
        foreach (Point p in candidates)
        {
            if (screen.Contains(new Rectangle(p, size))) return p;
        }
        // Huge selection: put it inside the box's top-right corner.
        return new Point(ClampX(box.Right - size.Width - gap), ClampY(box.Top + gap));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            var oldPopup = popup;
            popup = null;
            oldPopup?.Dispose();
            screenshot.Dispose();
            shadowBrush.Dispose();
        }
        base.Dispose(disposing);
    }
}
