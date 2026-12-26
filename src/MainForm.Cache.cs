using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;
using System.Windows.Forms;

namespace SoundRoute
{
    public sealed partial class MainForm
    {
        // Retained rendering: the expensive artwork and the last presented frame are
        // kept in physical-pixel bitmaps. A repaint becomes a single copy, and a drag
        // only refreshes the tiny animated regions instead of rebuilding the artwork.
        private static readonly RectangleF CardsLayerRect = new RectangleF(30f, 130f, 900f, 232f);
        private static readonly RectangleF ListLayerRect = new RectangleF(28f, 416f, 904f, 240f);

        private Bitmap _backdropCache;
        private Bitmap _cardsCache;
        private Bitmap _listCache;
        private Bitmap _baseCache;
        private Bitmap _frameCache;
        private string _cardsSignature = "";
        private string _listSignature = "";
        private Size _cacheSize = Size.Empty;
        private bool _baseDirty = true;
        private bool _frameFullDirty = true;
        private Rectangle _pendingDirty = Rectangle.Empty;
        private bool _movingWindow;

        private static void ConfigureCanvas(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        private void BeginWorld(Graphics g)
        {
            ConfigureCanvas(g);
            g.CompositingMode = CompositingMode.SourceOver;
            g.ResetTransform();
            g.ScaleTransform(_scale, _scale);
            g.SetClip(new RectangleF(0f, 0f, UiW, UiH), CombineMode.Intersect);
        }

        private static void BeginPixel(Graphics g)
        {
            g.ResetTransform();
            g.ResetClip();
            g.CompositingMode = CompositingMode.SourceOver;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            // HighQuality compositing is needed for gradient/text artwork, but makes
            // opaque bitmap-to-bitmap copies several times slower. Always drop back to
            // the fast path before blitting a cached layer.
            g.CompositingQuality = CompositingQuality.HighSpeed;
        }

        private Rectangle LayerPixels(RectangleF logical)
        {
            int x = (int)Math.Floor(logical.X * _scale);
            int y = (int)Math.Floor(logical.Y * _scale);
            int r = (int)Math.Ceiling(logical.Right * _scale);
            int b = (int)Math.Ceiling(logical.Bottom * _scale);
            return new Rectangle(x, y, r - x, b - y);
        }

        private static Bitmap NewCanvas(int width, int height)
        {
            return new Bitmap(Math.Max(1, width), Math.Max(1, height), PixelFormat.Format32bppPArgb);
        }

        private void ReleaseRenderCaches()
        {
            // Dispose in reverse dependency order. The underlying cached bitmaps are
            // independent, so no order is required, but releasing them promptly keeps
            // memory low when the window is recreated.
            if (_debugBackdropCache != null) { try { _debugBackdropCache.Dispose(); } catch { } _debugBackdropCache = null; }
            _debugBackdropSize = Size.Empty;
            _debugBackdropScale = 0f;
            if (_frameCache != null) { try { _frameCache.Dispose(); } catch { } _frameCache = null; }
            if (_baseCache != null) { try { _baseCache.Dispose(); } catch { } _baseCache = null; }
            if (_listCache != null) { try { _listCache.Dispose(); } catch { } _listCache = null; }
            if (_cardsCache != null) { try { _cardsCache.Dispose(); } catch { } _cardsCache = null; }
            if (_backdropCache != null) { try { _backdropCache.Dispose(); } catch { } _backdropCache = null; }
            _cardsSignature = "";
            _listSignature = "";
            _cacheSize = Size.Empty;
            _pendingDirty = Rectangle.Empty;
            _baseDirty = true;
            _frameFullDirty = true;
        }

        private bool EnsureRenderBuffers()
        {
            Size want = ClientSize;
            if (want.Width <= 0 || want.Height <= 0) return false;
            if (_frameCache != null && _baseCache != null && _cacheSize == want) return true;

            // A new window size invalidates every pixel-addressed cache.
            ReleaseRenderCaches();
            _cacheSize = want;
            _baseCache = NewCanvas(want.Width, want.Height);
            _frameCache = NewCanvas(want.Width, want.Height);
            using (Graphics g = Graphics.FromImage(_frameCache)) { g.Clear(Palette.BgBottom); }
            _baseDirty = true;
            _frameFullDirty = true;
            return true;
        }

        private void EnsureBackdrop()
        {
            if (_backdropCache != null) return;
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            _backdropCache = NewCanvas(ClientSize.Width, ClientSize.Height);
            using (Graphics g = Graphics.FromImage(_backdropCache))
            {
                g.Clear(Palette.BgBottom);
                ConfigureCanvas(g);
                g.ScaleTransform(_scale, _scale);
                g.SetClip(new RectangleF(0f, 0f, UiW, UiH), CombineMode.Intersect);
                PaintBackdrop(g);
            }
            _cardsSignature = "";
            _listSignature = "";
            if (_cardsCache != null) { try { _cardsCache.Dispose(); } catch { } _cardsCache = null; }
            if (_listCache != null) { try { _listCache.Dispose(); } catch { } _listCache = null; }
        }

        private static string DeviceSignature(AudioDevice d)
        {
            if (d == null) return "-";
            return (d.Id ?? "") + "\u001f" + (d.Name ?? "") + "\u001f" + (d.InterfaceName ?? "") + "\u001f" + (d.IsVirtual ? "1" : "0");
        }

        private string CardsSignature()
        {
            return DeviceSignature(_roles.Speaker) + "\u001e" + DeviceSignature(_roles.Headphone) + "\u001e" + (_currentId ?? "") + "\u001e" +
                (_hover == "card:speaker" ? "1" : "0") + (_hover == "card:headphone" ? "1" : "0");
        }

        private string ListSignature()
        {
            StringBuilder sb = new StringBuilder(256);
            sb.Append(_showAll ? '1' : '0').Append('|').Append(_devices.Count).Append('|').Append(_listScroll).Append('|');
            sb.Append(_currentId ?? "").Append('|');
            sb.Append(_roles.Speaker != null ? _roles.Speaker.Id : "").Append('|');
            sb.Append(_roles.Headphone != null ? _roles.Headphone.Id : "").Append('|');
            // Only hover tokens that affect the list itself belong in this key.
            string listHover = "";
            if (_hover == "filter" || _hover.StartsWith("row:", StringComparison.Ordinal) ||
                _hover.StartsWith("chipS:", StringComparison.Ordinal) || _hover.StartsWith("chipH:", StringComparison.Ordinal))
                listHover = _hover;
            sb.Append(listHover).Append('|');
            for (int i = 0; i < _visible.Count; i++)
            {
                AudioDevice d = _visible[i];
                sb.Append(DeviceSignature(d)).Append('\u001d');
            }
            return sb.ToString();
        }

        private void RenderLayerInto(Bitmap bmp, RectangleF logicalRect, Action<Graphics> paint)
        {
            Rectangle dev = LayerPixels(logicalRect);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                // Start from the already-rendered backdrop so the layer stays opaque.
                // This lets subsequent composites use a plain, fast bitmap copy.
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_backdropCache, new Rectangle(0, 0, dev.Width, dev.Height), dev.X, dev.Y, dev.Width, dev.Height, GraphicsUnit.Pixel);

                ConfigureCanvas(g);
                g.CompositingMode = CompositingMode.SourceOver;
                g.ScaleTransform(_scale, _scale);
                g.TranslateTransform(-dev.X / _scale, -dev.Y / _scale);
                g.SetClip(logicalRect, CombineMode.Intersect);
                paint(g);
            }
        }

        private Bitmap EnsureLayerBitmap(Bitmap bmp, RectangleF logicalRect)
        {
            Rectangle dev = LayerPixels(logicalRect);
            if (bmp != null && bmp.Width == dev.Width && bmp.Height == dev.Height) return bmp;
            if (bmp != null) { try { bmp.Dispose(); } catch { } }
            return NewCanvas(dev.Width, dev.Height);
        }

        private void EnsureCardsLayer()
        {
            string sig = CardsSignature();
            if (_cardsCache != null && sig == _cardsSignature) return;
            _cardsSignature = sig;
            // Reuse the layer's pixels: hover changes must not allocate multi-megabyte
            // bitmaps on every pointer move, which would trigger large-object GC stalls.
            _cardsCache = EnsureLayerBitmap(_cardsCache, CardsLayerRect);
            RenderLayerInto(_cardsCache, CardsLayerRect, PaintCards);
        }

        private void EnsureListLayer()
        {
            string sig = ListSignature();
            if (_listCache != null && sig == _listSignature) return;
            _listSignature = sig;
            _listCache = EnsureLayerBitmap(_listCache, ListLayerRect);
            RenderLayerInto(_listCache, ListLayerRect, PaintDeviceList);
        }

        private static void BlitOpaque(Graphics g, Bitmap src, int x, int y)
        {
            BeginPixel(g);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(src, x, y);
        }

        private void BuildBaseFrame()
        {
            EnsureBackdrop();
            EnsureCardsLayer();
            EnsureListLayer();
            if (_backdropCache == null || _cardsCache == null || _listCache == null) return;

            Rectangle cardsDev = LayerPixels(CardsLayerRect);
            Rectangle listDev = LayerPixels(ListLayerRect);
            using (Graphics g = Graphics.FromImage(_baseCache))
            {
                BeginPixel(g);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(_backdropCache, 0, 0);

                BeginWorld(g);
                PaintHeader(g);
                PaintHeadline(g);

                BlitOpaque(g, _cardsCache, cardsDev.X, cardsDev.Y);

                BeginWorld(g);
                PaintVolumeStripBase(g);

                BlitOpaque(g, _listCache, listDev.X, listDev.Y);

                BeginWorld(g);
                PaintFooter(g);
            }
        }

        private void PaintDynamicOverlays(Graphics g)
        {
            if (_settingsOpen)
            {
                // The dialog dims and covers the live controls; skip their artwork
                // while it is open. The retained base frame already has a static copy.
                PaintSettings(g);
                PaintToast(g);
                return;
            }
            if (_debugOpen)
            {
                PaintDebugOverlay(g);
                PaintToast(g);
                PaintKeyboardFocus(g);
                return;
            }
            PaintSwap(g);
            PaintVolumeControls(g);
            PaintToast(g);
            PaintKeyboardFocus(g);
        }

        private void BuildPresentedFrame()
        {
            using (Graphics g = Graphics.FromImage(_frameCache))
            {
                BeginPixel(g);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(_baseCache, 0, 0);
                BeginWorld(g);
                PaintDynamicOverlays(g);
            }
        }

        private void RefreshPresentedRegion(Rectangle dev)
        {
            dev.Intersect(new Rectangle(0, 0, _cacheSize.Width, _cacheSize.Height));
            if (dev.Width <= 0 || dev.Height <= 0) return;
            using (Graphics g = Graphics.FromImage(_frameCache))
            {
                // Restore the clean base pixels first, then repaint only the live
                // overlays that intersect this small region.
                BeginPixel(g);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(_baseCache, dev, dev, GraphicsUnit.Pixel);

                ConfigureCanvas(g);
                g.CompositingMode = CompositingMode.SourceOver;
                g.ScaleTransform(_scale, _scale);
                const float bleed = 0.03f;
                g.SetClip(new RectangleF(dev.X / _scale - bleed, dev.Y / _scale - bleed,
                    dev.Width / _scale + bleed * 2f, dev.Height / _scale + bleed * 2f), CombineMode.Intersect);
                PaintDynamicOverlays(g);
            }
        }

        private void EnsurePresentedFrame()
        {
            if (!EnsureRenderBuffers()) return;
            if (_baseDirty)
            {
                BuildBaseFrame();
                _baseDirty = false;
                _frameFullDirty = true;
                _pendingDirty = Rectangle.Empty;
            }
            if (_frameFullDirty)
            {
                BuildPresentedFrame();
                _frameFullDirty = false;
                _pendingDirty = Rectangle.Empty;
            }
            else if (!_pendingDirty.IsEmpty)
            {
                RefreshPresentedRegion(_pendingDirty);
                _pendingDirty = Rectangle.Empty;
            }
        }

        private void InvalidateBase()
        {
            _baseDirty = true;
            _frameFullDirty = true;
            _pendingDirty = Rectangle.Empty;
            if (IsHandleCreated && !IsDisposed) base.Invalidate();
        }

        private void InvalidateDynamicAll()
        {
            _frameFullDirty = true;
            _pendingDirty = Rectangle.Empty;
            if (IsHandleCreated && !IsDisposed) base.Invalidate();
        }

        private void InvalidateDynamicLogical(RectangleF r)
        {
            if (!IsHandleCreated || IsDisposed) return;
            int x = (int)Math.Floor(r.X * _scale) - 2;
            int y = (int)Math.Floor(r.Y * _scale) - 2;
            int w = (int)Math.Ceiling(r.Width * _scale) + 4;
            int h = (int)Math.Ceiling(r.Height * _scale) + 4;
            Rectangle rc = new Rectangle(x, y, w, h);
            rc.Intersect(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
            if (rc.Width <= 0 || rc.Height <= 0) return;

            if (_frameFullDirty || _baseDirty) return; // the next full composite covers this request
            if (_pendingDirty.IsEmpty) _pendingDirty = rc;
            else _pendingDirty = Rectangle.Union(_pendingDirty, rc);
            base.Invalidate(rc);
        }
    }
}
