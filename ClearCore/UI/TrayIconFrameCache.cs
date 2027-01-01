using System;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using ClearCore.Core;
using ClearCore.Services;
using Drawing = System.Drawing;

namespace ClearCore.UI
{
    /// <summary>
    /// Fixed pre-rendered pool of pulsing status orb icons (3 bands x 8 frames = 24 icons).
    /// Created once at startup and disposed on shutdown so the tray animation timer allocates
    /// zero GDI or managed objects per tick.
    /// </summary>
    public sealed class TrayIconFrameCache : IDisposable
    {
        public const int BandCount = 3;
        public const int FramesPerBand = 8;
        private const int CanvasSize = 32;

        private readonly Drawing.Icon[,] _frames = new Drawing.Icon[BandCount, FramesPerBand];
        private bool _disposed;

        public TrayIconFrameCache()
        {
            BuildBandFrames(RamSeverityBand.SafeGreen, Drawing.Color.FromArgb(255, 0x10, 0xB9, 0x81));
            BuildBandFrames(RamSeverityBand.RisingAmber, Drawing.Color.FromArgb(255, 0xF5, 0x9E, 0x0B));
            BuildBandFrames(RamSeverityBand.HighRed, Drawing.Color.FromArgb(255, 0xEF, 0x44, 0x44));
        }

        public Drawing.Icon GetFrame(RamSeverityBand band, int frameIndex)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int b = Math.Clamp((int)band, 0, BandCount - 1);
            int f = ((frameIndex % FramesPerBand) + FramesPerBand) % FramesPerBand;
            return _frames[b, f];
        }

        private void BuildBandFrames(RamSeverityBand band, Drawing.Color baseColor)
        {
            int b = (int)band;
            for (int f = 0; f < FramesPerBand; f++)
            {
                // Smooth cosine wave 0 -> 1 -> 0 across 8 frames
                double phase = 0.5 - (0.5 * Math.Cos((2.0 * Math.PI * f) / FramesPerBand));
                _frames[b, f] = RenderSingleOrbFrame(baseColor, phase);
            }
        }

        private static Drawing.Icon RenderSingleOrbFrame(Drawing.Color baseColor, double phase)
        {
            using Drawing.Bitmap bmp = new Drawing.Bitmap(CanvasSize, CanvasSize, PixelFormat.Format32bppArgb);
            using (Drawing.Graphics g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Drawing.Color.Transparent);

                float center = CanvasSize / 2.0f;

                // Subtle dark circular backing plate for contrast on both dark and light Windows 11 taskbars
                float plateRadius = 14.5f;
                using (Drawing.SolidBrush plateBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(220, 17, 22, 32)))
                {
                    g.FillEllipse(plateBrush, center - plateRadius, center - plateRadius, plateRadius * 2f, plateRadius * 2f);
                }

                // Pulsing translucent outer aura ring
                float haloRadius = (float)(9.6 + (4.2 * phase));
                int haloAlpha = (int)Math.Round(38 + (95 * phase));
                using (Drawing.SolidBrush haloBrush = new Drawing.SolidBrush(
                    Drawing.Color.FromArgb(haloAlpha, baseColor.R, baseColor.G, baseColor.B)))
                {
                    g.FillEllipse(haloBrush, center - haloRadius, center - haloRadius, haloRadius * 2f, haloRadius * 2f);
                }

                // Outer crisp rim ring
                using (Drawing.Pen rimPen = new Drawing.Pen(
                    Drawing.Color.FromArgb((int)Math.Round(95 + (115 * phase)), baseColor.R, baseColor.G, baseColor.B),
                    1.6f))
                {
                    g.DrawEllipse(rimPen, center - 13.6f, center - 13.6f, 27.2f, 27.2f);
                }

                // Core glowing orb
                float coreRadius = (float)(6.6 + (2.0 * phase));
                using (Drawing.SolidBrush coreBrush = new Drawing.SolidBrush(baseColor))
                {
                    g.FillEllipse(coreBrush, center - coreRadius, center - coreRadius, coreRadius * 2f, coreRadius * 2f);
                }

                // Subtle specular highlight dot
                float hlRadius = coreRadius * 0.34f;
                using (Drawing.SolidBrush hlBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(145, 255, 255, 255)))
                {
                    g.FillEllipse(
                        hlBrush,
                        center - (coreRadius * 0.42f),
                        center - (coreRadius * 0.48f),
                        hlRadius * 2f,
                        hlRadius * 2f);
                }
            }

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

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            for (int b = 0; b < BandCount; b++)
            {
                for (int f = 0; f < FramesPerBand; f++)
                {
                    _frames[b, f]?.Dispose();
                }
            }
        }
    }
}
