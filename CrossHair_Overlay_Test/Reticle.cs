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

        // Rasterize only the small center tile. AA averages disjoint subpixels,
        // never alpha-blends two layers covering the same sample.
        void PaintDot(DrawingContext dc, Layer[] arms, Rect tile, Color fill, Color rim, int edge)
        {
            int size = (int)tile.Width;
            int n = config.EffectiveAA ? 4 : 1;
            var pixels = new byte[size * size * 4];
            int index = 0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var under = Top(arms, tile.X + x + .5, tile.Y + y + .5)?.Color ?? default(Color);
                    int a = 0, r = 0, g = 0, b = 0;
                    for (int j = 0; j < n; j++)
                        for (int i = 0; i < n; i++)
                        {
                            var sample = CrosshairLayout.DotSample(config,
                                x + (i + .5) / n - size * .5, y + (j + .5) / n - size * .5, edge);
                            if (sample == CrosshairLayout.Ink.Hole) continue;
                            var c = sample == CrosshairLayout.Ink.Arms ? under :
                                sample == CrosshairLayout.Ink.Fill ? fill : rim;
                            b += c.B * c.A;
                            g += c.G * c.A;
                            r += c.R * c.A;
                            a += c.A;
                        }
                    int divisor = n * n * 255;
                    pixels[index++] = (byte)((b + divisor / 2) / divisor);
                    pixels[index++] = (byte)((g + divisor / 2) / divisor);
                    pixels[index++] = (byte)((r + divisor / 2) / divisor);
                    pixels[index++] = (byte)((a * 255 + divisor / 2) / divisor);
                }
            var image = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
            image.Freeze();
            dc.DrawImage(image, tile);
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
                    int edge = config.ShowDotOutline ? config.DotOutlineThickness : 0;
                    var rim = BrushFor(config.EffectiveDotOutlineColor, config.DotOutlineOpacity);
                    var dot = BrushFor(config.EffectiveDotColor, config.DotOpacity);
                    // Integer-aligned squares have full coverage even with AA enabled.
                    if (config.Shape == DotShape.Square)
                    {
                        if (edge > 0) layers.Add(new Layer(b, rim, edge));
                        layers.Add(new Layer(b, dot));
                    }
                    else
                    {
                        var tile = new Layer(b, null, edge);
                        PaintDot(dc, layers.ToArray(), tile.Area, dot.Color, rim.Color, edge);
                        layers.Add(tile); // exclude this tile from the rectangular spans
                    }
                }
                Paint(dc, layers.ToArray());
            }
            dc.Pop();
        }
    }
}
