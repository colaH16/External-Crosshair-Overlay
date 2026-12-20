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
            Opacity = image == null ? 1.0 : config.ImageOpacity;
            InvalidateVisual();
        }

        public void Center(int x, int y)
        {
            if (x == centerX && y == centerY) return;
            centerX = x;
            centerY = y;
            InvalidateVisual();
        }

        static SolidColorBrush BrushFor(string hex, double opacity)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            color.A = (byte)Math.Round(255 * opacity, MidpointRounding.AwayFromZero);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        // AC-009, AC-014. Split at integer edges, then paint each span once using
        // the topmost shape. Work is bounded by part count, not monitor area.
        struct Layer
        {
            public Rect Area;
            public SolidColorBrush Brush;
            public Layer(Box b, SolidColorBrush brush, int edge = 0)
            {
                Area = new Rect(b.X - edge, b.Y - edge, b.Width + 2 * edge, b.Height + 2 * edge);
                Brush = brush;
            }
        }

        static SolidColorBrush Top(Layer[] layers, double x, double y)
        {
            for (int i = layers.Length - 1; i >= 0; i--)
                if (layers[i].Area.Contains(x, y)) return layers[i].Brush;
            return null;
        }

        static void Paint(DrawingContext dc, Layer[] layers)
        {
            var xs = layers.SelectMany(l => new[] { l.Area.Left, l.Area.Right }).Distinct().OrderBy(x => x).ToArray();
            var ys = layers.SelectMany(l => new[] { l.Area.Top, l.Area.Bottom }).Distinct().OrderBy(y => y).ToArray();
            for (int y = 1; y < ys.Length; y++)
                for (int x = 1; x < xs.Length; x++)
                {
                    var brush = Top(layers, xs[x-1] + 0.5, ys[y-1] + 0.5);
                    if (brush != null)
                        dc.DrawRectangle(brush, null, new Rect(xs[x-1], ys[y-1], xs[x]-xs[x-1], ys[y]-ys[y-1]));
                }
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
                var layers = new System.Collections.Generic.List<Layer>(10);
                var fill = BrushFor(config.Color, config.LineOpacity);
                if (config.ShowLineOutline && config.OutlineThickness > 0)
                {
                    var border = BrushFor(config.OutlineColor, config.LineOutlineOpacity);
                    foreach (var b in parts)
                        if (!b.IsDot) layers.Add(new Layer(b, border, config.OutlineThickness));
                }
                foreach (var b in parts)
                {
                    if (!b.IsDot) { layers.Add(new Layer(b, fill)); continue; }
                    if (config.ShowDotOutline && config.DotOutlineThickness > 0)
                        layers.Add(new Layer(b, BrushFor(config.EffectiveDotOutlineColor,
                            config.DotOutlineOpacity), config.DotOutlineThickness));
                    layers.Add(new Layer(b, BrushFor(config.EffectiveDotColor, config.DotOpacity)));
                }
                Paint(dc, layers.ToArray());
            }
            dc.Pop();
        }
    }
}
