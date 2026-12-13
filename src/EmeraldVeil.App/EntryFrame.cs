using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace EmeraldVeil.App;

/// <summary>Sample the composition on the physical target only during launch.</summary>
internal static class EntryFrame
{
    internal static bool IsBlank(Rectangle bounds)
    {
        // Nearest samples, not an averaged downscale. No screen-sized bitmap or saved pixels.
        using var samples = new Bitmap(24, 14, PixelFormat.Format32bppRgb);
        using (var screen = Graphics.FromHwnd(nint.Zero))
        using (var output = Graphics.FromImage(samples))
        {
            nint source = screen.GetHdc();
            try
            {
                nint destination = output.GetHdc();
                try
                {
                    const int colorOnColor = 3;
                    const uint sourceCopy = 0x00CC0020, captureBlt = 0x40000000;
                    if (SetStretchBltMode(destination, colorOnColor) == 0 ||
                        !StretchBlt(destination, 0, 0, samples.Width, samples.Height,
                            source, bounds.Left, bounds.Top, bounds.Width, bounds.Height, sourceCopy | captureBlt))
                        throw new Win32Exception(Marshal.GetLastPInvokeError(), "Cannot sample the screen saver background.");
                }
                finally { output.ReleaseHdc(destination); }
            }
            finally { screen.ReleaseHdc(source); }
        }
        return IsFlatGray(samples);
    }

    private static bool IsFlatGray(Bitmap samples)
    {
        // A monochrome photo has many gray levels. A blank frame with a few bubbles
        // has a single dominant gray, even allowing for display dithering.
        Span<int> levels = stackalloc int[256];
        levels.Clear();
        for (int y = 0; y < samples.Height; y++)
        for (int x = 0; x < samples.Width; x++)
        {
            var color = samples.GetPixel(x, y);
            if (Math.Abs(color.R - color.G) <= 4 && Math.Abs(color.B - color.G) <= 4)
                levels[color.G]++;
        }
        int count = 0;
        for (int i = 0; i < levels.Length; i++)
        {
            count += levels[i];
            if (i >= 5) count -= levels[i - 5];
            if (count * 4 >= samples.Width * samples.Height * 3) return true;
        }
        return false;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool StretchBlt(nint dest, int x, int y, int width, int height,
        nint source, int left, int top, int sourceWidth, int sourceHeight, uint operation);
}
