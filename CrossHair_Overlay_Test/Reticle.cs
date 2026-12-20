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
        OverlayConfig config;
        BitmapSource image;
        int centerX, centerY;
        bool preview;

        public Reticle()
        {
            ClipToBounds = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        public void Apply(OverlayConfig value, BitmapSource picture, bool isPreview = false)
        {
            config = value;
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

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (config == null) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
            int h = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
            int cx = preview ? w / 2 : centerX + config.OffsetX;
            int cy = preview ? h / 2 : centerY + config.OffsetY;
            dc.PushTransform(new ScaleTransform(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY));
            if (image != null)
            {
                int iw = Math.Max(1, (int)Math.Round(image.PixelWidth * config.ImageScale));
                int ih = Math.Max(1, (int)Math.Round(image.PixelHeight * config.ImageScale));
                dc.DrawImage(image, new Rect(cx - iw / 2, cy - ih / 2, iw, ih));
            }
            else
            {
                var fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(config.Color));
                var parts = CrosshairLayout.Parts(config, w, h, cx, cy).ToArray();
                if (config.Outline)
                    foreach (var b in parts)
                        dc.DrawRectangle(Brushes.Black, null, new Rect(b.X - 1, b.Y - 1, b.Width + 2, b.Height + 2));
                foreach (var b in parts)
                    dc.DrawRectangle(fill, null, new Rect(b.X, b.Y, b.Width, b.Height));
            }
            dc.Pop();
        }
    }
}
