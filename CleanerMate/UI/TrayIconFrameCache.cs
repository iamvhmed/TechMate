using System;
using System.Collections;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Resources;
using CleanerMate.Core;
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
    /// Pre-rendered fixed pool of running character tray icons (3 performance states x 4 frames = 12 HICONs).
    /// Renders each monochrome running pose over a high-contrast light circular medallion with a state-tinted
    /// border ring so the character's black curly Afro hair and striding legs stay razor-sharp at 16x16 and 32x32
    /// on both dark and light Windows 11 taskbars with zero GDI allocations per animation tick.
    /// </summary>
    public sealed class TrayIconFrameCache : IDisposable
    {
        public const int StateCount = 3;
        public const int FramesPerState = 4;
        private const int CanvasSize = 32;

        private readonly Drawing.Icon[,] _frames = new Drawing.Icon[StateCount, FramesPerState];
        private bool _disposed;

        public TrayIconFrameCache()
        {
            using Drawing.Bitmap run1 = LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_run_1.png");
            using Drawing.Bitmap run2 = LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_run_2.png");
            using Drawing.Bitmap jogTired = LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_jog_tired.png");
            using Drawing.Bitmap exhausted = LoadEmbeddedMascotBitmap("assets/mascot/cleanermate_exhausted.png");

            BuildHealthyRunningFrames(run1, run2);
            BuildModerateJogFrames(jogTired);
            BuildHeavyExhaustedFrames(exhausted);
        }

        public Drawing.Icon GetFrame(TrayPerfState state, int frameIndex)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int s = Math.Clamp((int)state, 0, StateCount - 1);
            int f = ((frameIndex % FramesPerState) + FramesPerState) % FramesPerState;
            return _frames[s, f];
        }

        private void BuildHealthyRunningFrames(Drawing.Bitmap run1, Drawing.Bitmap run2)
        {
            // Energetic fast running loop alternating stride_1 <-> stride_2 with subtle vertical bounce
            Drawing.Bitmap[] sprites = { run1, run2, run1, run2 };
            float[] dyOffsets = { -0.8f, 0.2f, -0.5f, 0.5f };
            float[] dxOffsets = { 0.0f, 0.0f, 0.4f, -0.3f };

            Drawing.Color badgeFill = Drawing.Color.FromArgb(248, 245, 248, 255);
            Drawing.Color ringColor = Drawing.Color.FromArgb(245, 59, 130, 246);

            for (int f = 0; f < FramesPerState; f++)
            {
                _frames[(int)TrayPerfState.Healthy, f] = RenderCharacterTrayFrame(
                    sprites[f],
                    badgeFill,
                    ringColor,
                    dxOffsets[f],
                    dyOffsets[f],
                    tiltDegrees: 0.0f);
            }
        }

        private void BuildModerateJogFrames(Drawing.Bitmap jogTired)
        {
            // Noticeably slower tired jogging loop with subtle bob/lean and warm amber ring
            float[] dyOffsets = { -0.4f, 0.6f, -0.2f, 0.8f };
            float[] tilts = { -1.8f, 1.2f, -1.0f, 1.8f };
            int[] ringAlphas = { 215, 245, 225, 250 };

            Drawing.Color badgeFill = Drawing.Color.FromArgb(248, 255, 251, 235);

            for (int f = 0; f < FramesPerState; f++)
            {
                Drawing.Color ringColor = Drawing.Color.FromArgb(ringAlphas[f], 245, 158, 11);
                _frames[(int)TrayPerfState.Moderate, f] = RenderCharacterTrayFrame(
                    jogTired,
                    badgeFill,
                    ringColor,
                    dxOffset: 0.0f,
                    dyOffsets[f],
                    tilts[f]);
            }
        }

        private void BuildHeavyExhaustedFrames(Drawing.Bitmap exhausted)
        {
            // Very slow exhausted shuffling loop with slump and pulsing red alert ring
            float[] dyOffsets = { 0.2f, 1.0f, 1.3f, 0.6f };
            float[] tilts = { 0.5f, 2.6f, 3.4f, 1.6f };
            int[] ringAlphas = { 185, 245, 255, 210 };

            Drawing.Color badgeFill = Drawing.Color.FromArgb(248, 254, 242, 242);

            for (int f = 0; f < FramesPerState; f++)
            {
                Drawing.Color ringColor = Drawing.Color.FromArgb(ringAlphas[f], 239, 68, 68);
                _frames[(int)TrayPerfState.Heavy, f] = RenderCharacterTrayFrame(
                    exhausted,
                    badgeFill,
                    ringColor,
                    dxOffset: 0.0f,
                    dyOffsets[f],
                    tilts[f]);
            }
        }

        private static Drawing.Icon RenderCharacterTrayFrame(
            Drawing.Bitmap characterSprite,
            Drawing.Color badgeFillColor,
            Drawing.Color ringColor,
            float dxOffset,
            float dyOffset,
            float tiltDegrees)
        {
            using Drawing.Bitmap bmp = new Drawing.Bitmap(CanvasSize, CanvasSize, PixelFormat.Format32bppArgb);
            using (Drawing.Graphics g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Drawing.Color.Transparent);

                // Subtle outer shadow rim for crisp separation on light taskbars
                using (Drawing.Pen shadowPen = new Drawing.Pen(Drawing.Color.FromArgb(65, 15, 23, 42), 1.2f))
                {
                    g.DrawEllipse(shadowPen, 0.9f, 0.9f, 30.2f, 30.2f);
                }

                // Bright circular medallion so black Afro hair & black running legs pop on Windows 11 dark taskbar
                using (Drawing.SolidBrush fillBrush = new Drawing.SolidBrush(badgeFillColor))
                {
                    g.FillEllipse(fillBrush, 1.3f, 1.3f, 29.4f, 29.4f);
                }

                // State-tinted crisp accent ring
                using (Drawing.Pen ringPen = new Drawing.Pen(ringColor, 1.85f))
                {
                    g.DrawEllipse(ringPen, 1.6f, 1.6f, 28.8f, 28.8f);
                }

                // Draw running character centered with subtle bounce/tilt transform
                GraphicsState saved = g.Save();
                g.TranslateTransform(16.0f + dxOffset, 16.2f + dyOffset);
                if (Math.Abs(tiltDegrees) > 0.01f)
                {
                    g.RotateTransform(tiltDegrees);
                }

                const float spriteDrawSize = 27.6f;
                g.DrawImage(
                    characterSprite,
                    -spriteDrawSize * 0.5f,
                    -spriteDrawSize * 0.5f,
                    spriteDrawSize,
                    spriteDrawSize);
                g.Restore(saved);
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

        private static Drawing.Bitmap LoadEmbeddedMascotBitmap(string resourceKeyLower)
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

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            for (int s = 0; s < StateCount; s++)
            {
                for (int f = 0; f < FramesPerState; f++)
                {
                    _frames[s, f]?.Dispose();
                }
            }
        }
    }
}
