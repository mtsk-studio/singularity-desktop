using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

sealed class SmoothTrackBar : TrackBar
{
    public bool Dragging { get; private set; }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden
    )]
    internal int PointerStep { get; set; } = 1;

    public SmoothTrackBar()
    {
        SetStyle(
            ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
            !SystemInformation.HighContrast
        );
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast)
            base.OnPaint(e);
        else
            Theme.DrawSlider(e.Graphics, this);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (SystemInformation.HighContrast)
            base.OnPaintBackground(e);
    }

    protected override void OnValueChanged(EventArgs e)
    {
        base.OnValueChanged(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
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

    void Pointer(int x)
    {
        int left = 12,
            right = Math.Max(left + 1, ClientSize.Width - 13);
        int value =
            Minimum
            + (int)
                Math.Round(
                    (Maximum - Minimum) * Math.Clamp((x - left) / (double)(right - left), 0, 1)
                );
        if (PointerStep > 1)
            value = Math.Clamp(
                Minimum + (int)Math.Round((value - Minimum) / (double)PointerStep) * PointerStep,
                Minimum,
                Maximum
            );
        if (Value != value)
            Value = value;
    }

    protected override void WndProc(ref Message m)
    {
        const int Down = 0x201,
            Move = 0x200,
            Up = 0x202,
            CaptureChanged = 0x215;
        if (m.Msg is Down or Move or Up)
        {
            int x = unchecked((short)((long)m.LParam & 65535)),
                y = unchecked((short)((long)m.LParam >> 16));
            var e = new MouseEventArgs(MouseButtons.Left, 1, x, y, 0);
            if (m.Msg == Down && Enabled)
            {
                Focus();
                Dragging = true;
                Capture = true;
                OnMouseDown(e);
                Pointer(x);
                return;
            }
            if (m.Msg == Move && Dragging)
            {
                Pointer(x);
                OnMouseMove(e);
                return;
            }
            if (m.Msg == Up && Dragging)
            {
                Pointer(x);
                Dragging = false;
                OnMouseUp(e);
                Capture = false;
                return;
            }
        }
        if (m.Msg == CaptureChanged)
            Dragging = false;
        if (!SystemInformation.HighContrast && m.Msg is 0x317 or 0x318 && m.WParam != IntPtr.Zero)
        {
            using var g = Graphics.FromHdc(m.WParam);
            Theme.DrawSlider(g, this);
            return;
        }
        base.WndProc(ref m);
        if (m.Msg is 0x100 or 0x101 or 0x7 or 0x8)
            Invalidate();
    }
}
