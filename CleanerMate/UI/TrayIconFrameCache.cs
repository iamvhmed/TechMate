using System;
using System.Collections;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;
using CleanerMate.Core;
using Microsoft.Win32;
using Drawing = System.Drawing;

namespace CleanerMate.UI
{
    public enum TrayPerfState
    {
        Healthy = 0,
        Moderate = 1,
        Heavy = 2
    }

    /// <summary>
    /// Pre-rendered fixed pool of free-standing transparent running character tray icons
    /// (3 performance states x 4 frames = 12 HICONs, zero circular background badge).
    /// Renders at native DPI-aware tray size (>= 32x32) with tight-cropped maximum figure scale
    /// and a crisp 1.35px pure-white outer sticker contour on dark Windows 11 taskbars.
    /// Allocates zero GDI handles during animation ticks.
    /// </summary>
    public sealed class TrayIconFrameCache : IDisposable
    {
        public const int StateCount = 3;
        public const int FramesPerState = 4;

        private readonly object _sync = new object();
        private readonly Drawing.Icon[,] _frames = new Drawing.Icon[StateCount, FramesPerState];
        private readonly int _canvasSize;
        private bool _isDarkTaskbar;
        private bool _disposed;

        public TrayIconFrameCache(bool? darkTaskbarOverride = null)
        {
            _canvasSize = ResolveNativeTrayCanvasSize();
            _isDarkTaskbar = darkTaskbarOverride ?? IsWindowsTaskbarDark();
            BuildAllFramesLocked(_isDarkTaskbar);
        }

        public int CanvasSize => _canvasSize;
        public bool IsDarkTaskbar => _isDarkTaskbar;

        public static int ResolveNativeTrayCanvasSize()
        {
            try
            {
                int smIcon = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSMICON);
                // Always render at >= 32x32 so 125%-200% DPI trays look razor-sharp (never locked to 16x16)
                return Math.Clamp(Math.Max(32, smIcon), 32, 64);
            }
            catch
            {
                return 32;
            }
        }

        public static bool IsWindowsTaskbarDark()
        {
            try
            {
                using RegistryKey? personalize = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                object? val = personalize?.GetValue("SystemUsesLightTheme");
                if (val != null)
                {
                    return Convert.ToInt32(val) == 0;
                }
            }
            catch
            {
                // Default to dark taskbar styling if registry key is unavailable.
            }

            return true;
        }

        public Drawing.Icon GetFrame(TrayPerfState state, int frameIndex)
        {
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                int s = Math.Clamp((int)state, 0, StateCount - 1);
                int f = ((frameIndex % FramesPerState) + FramesPerState) % FramesPerState;
                return _frames[s, f];
            }
        }

        public bool RebuildForTaskbarTheme(bool isDarkTaskbar)
        {
            lock (_sync)
            {
                if (_disposed || _isDarkTaskbar == isDarkTaskbar)
                {
                    return false;
                }

                DisposeFramesLocked();
                _isDarkTaskbar = isDarkTaskbar;
                BuildAllFramesLocked(_isDarkTaskbar);
                return true;
            }
        }

        private void BuildAllFramesLocked(bool darkTaskbar)
        {
            using Drawing.Bitmap run1 = LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_run_1.png");
            using Drawing.Bitmap run2 = LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_run_2.png");
            using Drawing.Bitmap jogTired = LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_jog_tired.png");
            using Drawing.Bitmap exhausted = LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_exhausted.png");

            BuildHealthyRunningFrames(run1, run2, darkTaskbar);
            BuildModerateJogFrames(jogTired, darkTaskbar);
            BuildHeavyExhaustedFrames(exhausted, darkTaskbar);
        }

        private void BuildHealthyRunningFrames(Drawing.Bitmap run1, Drawing.Bitmap run2, bool darkTaskbar)
        {
            Drawing.Bitmap[] sprites = { run1, run2, run1, run2 };
            float[] dyOffsets = { -0.7f, 0.2f, -0.4f, 0.4f };
            float[] dxOffsets = { 0.0f, 0.0f, 0.35f, -0.25f };

            for (int f = 0; f < FramesPerState; f++)
            {
                using Drawing.Bitmap bmp = RenderFreeStandingFrameBitmap(
                    sprites[f],
                    _canvasSize,
                    darkTaskbar,
                    dxOffsets[f],
                    dyOffsets[f],
                    tiltDegrees: 0.0f);
                _frames[(int)TrayPerfState.Healthy, f] = ConvertBitmapToClonedIcon(bmp);
            }
        }

        private void BuildModerateJogFrames(Drawing.Bitmap jogTired, bool darkTaskbar)
        {
            float[] dyOffsets = { -0.4f, 0.5f, -0.2f, 0.6f };
            float[] tilts = { -1.8f, 1.2f, -1.0f, 1.8f };

            for (int f = 0; f < FramesPerState; f++)
            {
                using Drawing.Bitmap bmp = RenderFreeStandingFrameBitmap(
                    jogTired,
                    _canvasSize,
                    darkTaskbar,
                    dxOffset: 0.0f,
                    dyOffsets[f],
                    tilts[f]);
                _frames[(int)TrayPerfState.Moderate, f] = ConvertBitmapToClonedIcon(bmp);
            }
        }

        private void BuildHeavyExhaustedFrames(Drawing.Bitmap exhausted, bool darkTaskbar)
        {
            float[] dyOffsets = { 0.1f, 0.7f, 1.0f, 0.4f };
            float[] tilts = { 0.5f, 2.4f, 3.2f, 1.5f };

            for (int f = 0; f < FramesPerState; f++)
            {
                using Drawing.Bitmap bmp = RenderFreeStandingFrameBitmap(
                    exhausted,
                    _canvasSize,
                    darkTaskbar,
                    dxOffset: 0.0f,
                    dyOffsets[f],
                    tilts[f]);
                _frames[(int)TrayPerfState.Heavy, f] = ConvertBitmapToClonedIcon(bmp);
            }
        }

        internal static Drawing.Rectangle ComputeTightSilhouetteBounds(Drawing.Bitmap bmp)
        {
            BitmapData data = bmp.LockBits(
                new Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            byte[] buf = new byte[Math.Abs(stride) * bmp.Height];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            bmp.UnlockBits(data);

            int minX = bmp.Width;
            int minY = bmp.Height;
            int maxX = -1;
            int maxY = -1;

            for (int y = 0; y < bmp.Height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < bmp.Width; x++)
                {
                    if (buf[row + (x * 4) + 3] >= 72)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX < minX || maxY < minY)
            {
                return new Drawing.Rectangle(0, 0, bmp.Width, bmp.Height);
            }

            return Drawing.Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
        }

        /// <summary>
        /// Renders a pure transparent free-standing character cutout maximized to ~95-100% of the canvas.
        /// On dark Windows taskbars, applies a crisp 1.35px pure-white outer sticker contour while
        /// keeping all exterior pixels strictly Alpha = 0 (zero circle or box backdrop).
        /// </summary>
        internal static Drawing.Bitmap RenderFreeStandingFrameBitmap(
            Drawing.Bitmap sprite,
            int canvasSize,
            bool darkTaskbar,
            float dxOffset,
            float dyOffset,
            float tiltDegrees)
        {
            Drawing.Rectangle tight = ComputeTightSilhouetteBounds(sprite);

            // Reserve just 1px margin on dark taskbar so the white contour is never clipped; 0px on light
            int pad = darkTaskbar ? 1 : 0;
            float avail = Math.Max(8.0f, canvasSize - (pad * 2.0f));
            float scale = Math.Min(avail / tight.Width, avail / tight.Height);
            float drawW = tight.Width * scale;
            float drawH = tight.Height * scale;

            Drawing.Bitmap charCanvas = new Drawing.Bitmap(canvasSize, canvasSize, PixelFormat.Format32bppArgb);
            using (Drawing.Graphics g = Drawing.Graphics.FromImage(charCanvas))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Drawing.Color.Transparent);

                GraphicsState saved = g.Save();
                g.TranslateTransform((canvasSize * 0.5f) + dxOffset, (canvasSize * 0.5f) + dyOffset);
                if (Math.Abs(tiltDegrees) > 0.01f)
                {
                    g.RotateTransform(tiltDegrees);
                }

                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    Drawing.PointF[] destPoints =
                    {
                        new Drawing.PointF(-drawW * 0.5f, -drawH * 0.5f),
                        new Drawing.PointF(drawW * 0.5f, -drawH * 0.5f),
                        new Drawing.PointF(-drawW * 0.5f, drawH * 0.5f)
                    };
                    g.DrawImage(sprite, destPoints, tight, Drawing.GraphicsUnit.Pixel, ia);
                }

                g.Restore(saved);
            }

            if (!darkTaskbar)
            {
                return charCanvas;
            }

            BitmapData cData = charCanvas.LockBits(
                new Drawing.Rectangle(0, 0, canvasSize, canvasSize),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            int stride = cData.Stride;
            byte[] cBuf = new byte[Math.Abs(stride) * canvasSize];
            Marshal.Copy(cData.Scan0, cBuf, 0, cBuf.Length);
            charCanvas.UnlockBits(cData);
            charCanvas.Dispose();

            Drawing.Bitmap outlined = new Drawing.Bitmap(canvasSize, canvasSize, PixelFormat.Format32bppArgb);
            BitmapData oData = outlined.LockBits(
                new Drawing.Rectangle(0, 0, canvasSize, canvasSize),
                ImageLockMode.WriteOnly,
                PixelFormat.Format32bppArgb);
            byte[] oBuf = new byte[Math.Abs(oData.Stride) * canvasSize];

            // Crisp 1.35px anti-aliased pure-white sticker contour seeded strictly from solid silhouette pixels
            double contourRadius = canvasSize >= 48 ? 1.85 : 1.35;
            int kBound = (int)Math.Ceiling(contourRadius + 0.5);

            for (int y = 0; y < canvasSize; y++)
            {
                for (int x = 0; x < canvasSize; x++)
                {
                    int off = (y * stride) + (x * 4);
                    double fgA = cBuf[off + 3] / 255.0;

                    double maxOutline = 0.0;
                    for (int ky = -kBound; ky <= kBound; ky++)
                    {
                        int ny = y + ky;
                        if (ny < 0 || ny >= canvasSize) continue;
                        int nRow = ny * stride;

                        for (int kx = -kBound; kx <= kBound; kx++)
                        {
                            int nx = x + kx;
                            if (nx < 0 || nx >= canvasSize) continue;

                            double dist = Math.Sqrt((kx * kx) + (ky * ky));
                            if (dist > contourRadius + 0.35) continue;

                            double na = cBuf[nRow + (nx * 4) + 3] / 255.0;
                            if (na < 0.28) continue;

                            double w = Math.Clamp((contourRadius + 0.35 - dist) / 0.55, 0.0, 1.0);
                            double cand = Math.Min(1.0, na * 1.15) * w;
                            if (cand > maxOutline)
                            {
                                maxOutline = cand;
                            }
                        }
                    }

                    double bgA = Math.Min(1.0, maxOutline * 0.96);
                    double outA = fgA + (bgA * (1.0 - fgA));
                    if (outA > 0.004)
                    {
                        double r = ((cBuf[off + 2] * fgA) + (255.0 * bgA * (1.0 - fgA))) / outA;
                        double g = ((cBuf[off + 1] * fgA) + (255.0 * bgA * (1.0 - fgA))) / outA;
                        double b = ((cBuf[off] * fgA) + (255.0 * bgA * (1.0 - fgA))) / outA;

                        oBuf[off + 3] = (byte)Math.Clamp((int)Math.Round(outA * 255.0), 0, 255);
                        oBuf[off + 2] = (byte)Math.Clamp((int)Math.Round(r), 0, 255);
                        oBuf[off + 1] = (byte)Math.Clamp((int)Math.Round(g), 0, 255);
                        oBuf[off] = (byte)Math.Clamp((int)Math.Round(b), 0, 255);
                    }
                }
            }

            Marshal.Copy(oBuf, 0, oData.Scan0, oBuf.Length);
            outlined.UnlockBits(oData);
            return outlined;
        }

        private static Drawing.Icon ConvertBitmapToClonedIcon(Drawing.Bitmap bmp)
        {
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                hIcon = bmp.GetHicon();
                using Drawing.Icon borrowed = Drawing.Icon.FromHandle(hIcon);
                return (Drawing.Icon)borrowed.Clone();
            }
            finally
            {
                if (hIcon != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        internal static Drawing.Bitmap LoadEmbeddedMascotBitmap(string resourceKeyLower)
        {
            Assembly asm = typeof(TrayIconFrameCache).Assembly;
            string gResName = asm.GetName().Name + ".g.resources";

            using Stream? gStream = asm.GetManifestResourceStream(gResName);
            if (gStream != null)
            {
                using ResourceReader reader = new ResourceReader(gStream);
                foreach (DictionaryEntry entry in reader)
                {
                    string key = (entry.Key as string) ?? string.Empty;
                    if (string.Equals(Uri.UnescapeDataString(key), resourceKeyLower, StringComparison.OrdinalIgnoreCase) &&
                        entry.Value is Stream imgStream)
                    {
                        using Drawing.Bitmap decoded = new Drawing.Bitmap(imgStream);
                        return new Drawing.Bitmap(decoded);
                    }
                }
            }

            throw new FileNotFoundException($"Embedded mascot sprite '{resourceKeyLower}' was not found in {gResName}.");
        }

        private void DisposeFramesLocked()
        {
            for (int s = 0; s < StateCount; s++)
            {
                for (int f = 0; f < FramesPerState; f++)
                {
                    _frames[s, f]?.Dispose();
                    _frames[s, f] = null!;
                }
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                DisposeFramesLocked();
            }
        }
    }
}
