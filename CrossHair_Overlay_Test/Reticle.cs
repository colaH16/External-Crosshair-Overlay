using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public sealed class Reticle : FrameworkElement
    {
        SightStyle config;
        OverlayConfig placement;
        BitmapSource image;
        int centerX, centerY;
        bool preview;

        public Reticle()
        {
            ClipToBounds = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        public void Apply(SightStyle value, BitmapSource picture, bool isPreview = false, OverlayConfig profile = null)
        {
            config = value;
            placement = profile ?? value as OverlayConfig;
            image = picture;
            preview = isPreview;
            Opacity = config.Opacity;
            InvalidateVisual();
        }

        public void Center(int x, int y)
        {
            if (x == centerX && y == centerY) return;
            centerX = x;
            centerY = y;
            InvalidateVisual();
        }

        static Brush BrushFor(string hex) =>
            new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        static void Paint(DrawingContext dc, Box box, Brush brush, int border = 0)
        {
            dc.DrawRectangle(brush, null, new Rect(box.X - border, box.Y - border,
                box.Width + border * 2, box.Height + border * 2));
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (config == null) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
            int h = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
            int cx = preview ? w / 2 : centerX + (placement?.OffsetX ?? 0);
            int cy = preview ? h / 2 : centerY + (placement?.OffsetY ?? 0);
            dc.PushTransform(new ScaleTransform(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY));
            if (image != null)
            {
                int iw = Math.Max(1, (int)Math.Round(image.PixelWidth * config.ImageScale));
                int ih = Math.Max(1, (int)Math.Round(image.PixelHeight * config.ImageScale));
                dc.DrawImage(image, new Rect(cx - iw / 2, cy - ih / 2, iw, ih));
            }
            else
            {
                var parts = CrosshairLayout.Parts(config, w, h, cx, cy).ToArray();
                var fill = BrushFor(config.Color);
                if (config.ShowLineOutline && config.OutlineThickness > 0)
                {
                    var border = BrushFor(config.OutlineColor);
                    foreach (var b in parts)
                        if (!b.IsDot) Paint(dc, b, border, config.OutlineThickness);
                }
                // Fill all arms over their borders. Paint the dot last, even at zero gap.
                foreach (var b in parts)
                {
                    if (!b.IsDot) { Paint(dc, b, fill); continue; }
                    if (config.ShowDotOutline && config.DotOutlineThickness > 0)
                        Paint(dc, b, BrushFor(config.EffectiveDotOutlineColor), config.DotOutlineThickness);
                    Paint(dc, b, BrushFor(config.EffectiveDotColor));
                }
            }
            dc.Pop();
        }
    }
}
