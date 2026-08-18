using System.Drawing;
using System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace STranslate;

internal sealed class TrayMenuRenderer : Forms.ToolStripProfessionalRenderer
{
    private static readonly Color TextColor = Color.FromArgb(52, 64, 84);
    private static readonly Color SelectedTextColor = Color.FromArgb(23, 92, 211);
    private static readonly Color SelectedBackground = Color.FromArgb(238, 244, 255);
    private static readonly Color BorderColor = Color.FromArgb(208, 213, 221);
    private static readonly Color SeparatorColor = Color.FromArgb(234, 236, 240);

    internal TrayMenuRenderer() : base(new TrayMenuColorTable())
    {
        RoundedEdges = true;
    }

    internal static void ApplyRoundedRegion(Forms.ContextMenuStrip menu)
    {
        if (menu.Width <= 0 || menu.Height <= 0) return;
        using var path = RoundedRectangle(new Rectangle(0, 0, menu.Width, menu.Height), 10);
        var oldRegion = menu.Region;
        menu.Region = new Region(path);
        oldRegion?.Dispose();
    }

    protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var bounds = new Rectangle(4, 2, e.Item.Width - 8, e.Item.Height - 4);
        using var path = RoundedRectangle(bounds, 7);
        using var brush = new SolidBrush(SelectedBackground);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(brush, path);
    }

    protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Selected ? SelectedTextColor : TextColor;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
    {
        var y = e.Item.Height / 2;
        using var pen = new Pen(SeparatorColor);
        e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
    }

    protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
    {
        var bounds = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        using var path = RoundedRectangle(bounds, 10);
        using var pen = new Pen(BorderColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawPath(pen, path);
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class TrayMenuColorTable : Forms.ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.White;
        public override Color MenuBorder => BorderColor;
        public override Color MenuItemBorder => SelectedBackground;
        public override Color MenuItemSelected => SelectedBackground;
        public override Color MenuItemSelectedGradientBegin => SelectedBackground;
        public override Color MenuItemSelectedGradientEnd => SelectedBackground;
        public override Color ImageMarginGradientBegin => Color.White;
        public override Color ImageMarginGradientMiddle => Color.White;
        public override Color ImageMarginGradientEnd => Color.White;
        public override Color SeparatorDark => SeparatorColor;
        public override Color SeparatorLight => SeparatorColor;
        public override Color CheckBackground => Color.FromArgb(220, 232, 255);
        public override Color CheckSelectedBackground => Color.FromArgb(178, 204, 255);
        public override Color CheckPressedBackground => Color.FromArgb(132, 170, 246);
    }
}
