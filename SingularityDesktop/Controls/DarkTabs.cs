using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal sealed class DarkTabs : TabControl
{
    public DarkTabs()
    {
        DrawMode = TabDrawMode.OwnerDrawFixed;
        DoubleBuffered = true;
    }

    void PaintTabs(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);
        for (int i = 0; i < TabCount; i++)
        {
            var r = GetTabRect(i);
            r.Inflate(-3, -2);
            bool selected = i == SelectedIndex;
            using var path = Theme.Rounded(r, 7);
            using var b = new SolidBrush(selected ? Theme.Field : Theme.Surface);
            g.FillPath(b, path);
            if (selected)
            {
                using var pen = new Pen(Theme.Gold, 2);
                g.DrawLine(pen, r.Left + 12, r.Bottom - 2, r.Right - 12, r.Bottom - 2);
            }
            TextRenderer.DrawText(
                g,
                TabPages[i].Text,
                Font,
                r,
                selected ? Theme.Gold : Theme.Muted,
                TextFormatFlags.HorizontalCenter
                    | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix
            );
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (!SystemInformation.HighContrast)
            PaintTabs(e.Graphics);
        else
            base.OnDrawItem(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (!SystemInformation.HighContrast && m.Msg is 0x317 or 0x318 && m.WParam != IntPtr.Zero)
        {
            using var g = Graphics.FromHdc(m.WParam);
            PaintTabs(g);
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == 0xf && IsHandleCreated && TabCount > 0 && !SystemInformation.HighContrast)
        {
            using var g = Graphics.FromHwnd(Handle);
            PaintTabs(g);
        }
    }
}
