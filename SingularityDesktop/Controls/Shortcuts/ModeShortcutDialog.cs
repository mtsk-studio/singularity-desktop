using System.Drawing.Drawing2D;

namespace SingularityDesktop;

internal sealed class ModeShortcutDialog : Form
{
    readonly Dictionary<DevourMode, DevourBinding> draft;
    readonly Func<Dictionary<DevourMode, DevourBinding>, bool> save;
    readonly Dictionary<DevourMode, (Label Key, RecordingDot Dot)> rows = new();
    readonly Label status;
    readonly DarkButton apply,
        cancel,
        reset;
    ShortcutRecorder? recorder;
    DevourMode? recording;

    internal ModeShortcutDialog(
        Dictionary<DevourMode, DevourBinding> bindings,
        Func<Dictionary<DevourMode, DevourBinding>, bool> save
    )
    {
        draft = DevourModes.Normalize(bindings);
        this.save = save;
        Text = "Behavior shortcuts";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.None;
        ControlBox = false;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(440, 247);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        Controls.Add(Theme.TitleBar(this, "Behavior shortcuts", false));
        var hint = new Label
        {
            Text = "Click a dot, then press a shortcut combination.",
            Location = new Point(20, 54),
            Size = new Size(400, 24),
            ForeColor = Theme.Muted,
        };
        Controls.Add(hint);
        int y = 89;
        foreach (var mode in new[] { DevourMode.Classic, DevourMode.Shutdown })
        {
            var name = new Label
            {
                Text = DevourModes.Label(mode),
                Location = new Point(20, y),
                Size = new Size(130, 34),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            Controls.Add(name);
            var key = new Label
            {
                Location = new Point(151, y),
                Size = new Size(218, 34),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = Theme.Gold,
                AutoEllipsis = true,
            };
            Controls.Add(key);
            var dot = new RecordingDot
            {
                Bounds = new Rectangle(382, y, 34, 34),
                AccessibleName = "Record " + name.Text + " shortcut",
                AccessibleDescription =
                    "Record this mode's shortcut. Backspace clears it while recording; Escape cancels recording.",
            };
            dot.Click += (s, e) => BeginRecording(mode);
            dot.Leave += (s, e) =>
            {
                if (recording == mode)
                    StopRecording();
            };
            Controls.Add(dot);
            rows.Add(mode, (key, dot));
            y += 43;
        }
        status = new Label
        {
            Location = new Point(20, 166),
            Size = new Size(400, 32),
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Theme.Muted,
        };
        apply = new DarkButton
        {
            Text = "Save shortcuts",
            Accent = true,
            Bounds = new Rectangle(258, 205, 162, 34),
        };
        cancel = new DarkButton
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(136, 205, 110, 34),
        };
        reset = new DarkButton
        {
            Text = "Reset",
            AccessibleDescription =
                "Restore Classic to Ctrl+D and clear Shutdown. Save applies the reset.",
            Bounds = new Rectangle(20, 205, 104, 34),
        };
        reset.Click += (s, e) => ResetDraft();
        apply.Click += (s, e) =>
        {
            StopRecording();
            if (DevourModes.Normalize(draft).Count != draft.Count)
            {
                status.Text = "Each mode must have a distinct shortcut.";
                return;
            }
            if (!save(new(draft)))
            {
                status.Text = "Shortcut unavailable. Choose another combination.";
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.AddRange([status, reset, cancel, apply]);
        CancelButton = cancel;
        Theme.Apply(this);
        StopRecording();
        Deactivate += (s, e) => StopRecording();
        Shown += (s, e) => cancel.Focus();
    }

    internal Dictionary<DevourMode, DevourBinding> Draft => new(draft);

    internal void ResetDraft()
    {
        draft.Clear();
        foreach (var p in DevourModes.DefaultBindings())
            draft[p.Key] = p.Value;
        StopRecording("Defaults restored. Save shortcuts to apply.");
    }

    internal bool StageBinding(DevourMode mode, uint modifier, int key)
    {
        if (
            !DevourModes.ValidBinding(mode, new(modifier, key))
            || draft.Any(p => p.Key != mode && p.Value == new DevourBinding(modifier, key))
        )
        {
            status.Text = "Use a distinct, supported shortcut.";
            return false;
        }
        draft[mode] = new(modifier, key);
        StopRecording("Recorded. Save shortcuts to apply.");
        return true;
    }

    internal void ClearBinding(DevourMode mode)
    {
        draft.Remove(mode);
        StopRecording("Cleared. Save shortcuts to apply.");
    }

    void RefreshRows()
    {
        foreach (var p in rows)
        {
            p.Value.Key.Text =
                recording == p.Key ? "Press keys..."
                : draft.TryGetValue(p.Key, out var b)
                    ? Config.ModifierName(b.Modifier) + " + " + ShortcutKeys.Label(b.Key)
                : "Not assigned";
            p.Value.Dot.Recording = recording == p.Key;
            p.Value.Dot.Invalidate();
        }
    }

    void BeginRecording(DevourMode mode)
    {
        if (recording == mode)
        {
            StopRecording();
            return;
        }
        StopRecording();
        recording = mode;
        var dot = rows[mode].Dot;
        dot.Focus();
        RefreshRows();
        status.Text = "Hold a modifier + key. Backspace clears; Esc cancels.";
        recorder = new ShortcutRecorder(
            this,
            dot,
            (m, k) =>
            {
                if (m == 0 && k == 8)
                {
                    ClearBinding(mode);
                    return true;
                }
                return StageBinding(mode, m, k);
            },
            message => status.Text = message,
            () => StopRecording(),
            allowClear: true
        );
        if (!recorder.Start())
            StopRecording("Recording unavailable. Try again.");
    }

    void StopRecording(string? message = null)
    {
        recorder?.Dispose();
        recorder = null;
        recording = null;
        RefreshRows();
        status.Text = message ?? "Backspace while recording clears a shortcut.";
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Round();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Round();
    }

    void Round()
    {
        if (!IsHandleCreated || Width < 10 || Height < 10)
            return;
        var old = Region;
        if (SystemInformation.HighContrast)
            Region = null;
        else
        {
            using var p = Theme.Rounded(new RectangleF(0, 0, Width, Height), 14 * DeviceDpi / 96f);
            Region = new Region(p);
        }
        old?.Dispose();
        Theme.RoundWindow(this);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (SystemInformation.HighContrast)
            return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var p = Theme.Rounded(
            new RectangleF(.5f, .5f, Width - 1, Height - 1),
            14 * DeviceDpi / 96f
        );
        using var pen = new Pen(Theme.Line);
        e.Graphics.DrawPath(pen, p);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            recorder?.Dispose();
        base.Dispose(disposing);
    }

    internal sealed class RecordingDot : Button
    {
        internal bool Recording;
        bool hover;

        public RecordingDot()
        {
            Text = SystemInformation.HighContrast ? "Record" : "";
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            SetStyle(
                ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.ResizeRedraw,
                true
            );
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast)
                base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnPaint(e);
                return;
            }
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float d = 14 * DeviceDpi / 96f,
                x = (Width - d) / 2,
                y = (Height - d) / 2;
            using var brush = new SolidBrush(Recording ? Color.IndianRed : Theme.Gold);
            g.FillEllipse(brush, x, y, d, d);
            if (hover || Focused || Recording)
            {
                using var pen = new Pen(Recording ? Color.IndianRed : Theme.Gold, 1.4f);
                g.DrawEllipse(pen, x - 4, y - 4, d + 8, d + 8);
            }
        }
    }
}
