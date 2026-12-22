using Avalonia;
using Avalonia.Media.Imaging;
using Xunit;

namespace AbRdfSuite.Support;

/// <summary>
/// Compares a rendered window with a stored picture of how it should look, within a tolerance (ADR 0011, stage 8).
/// The check runs only when <c>ABRDF_GOLDEN=1</c> (CI on Linux sets it); <c>ABRDF_UPDATE_GOLDEN=1</c> writes the pictures instead
/// (<c>scripts/update-golden.sh</c>). A failing check leaves the rendered picture in <c>artifacts/ui-golden-actual</c>.
/// </summary>
internal static class GoldenImage
{
    /// <summary>A channel may differ by this much before a pixel counts as changed (text edges move a little between machines).</summary>
    private const int ChannelTolerance = 40;

    /// <summary>The share of changed pixels that is still accepted.</summary>
    private const double PixelTolerance = 0.02;

    /// <summary>Gets a value indicating whether pictures are compared or written in this run.</summary>
    internal static bool Active => Environment.GetEnvironmentVariable("ABRDF_GOLDEN") == "1" || Updating;

    private static bool Updating => Environment.GetEnvironmentVariable("ABRDF_UPDATE_GOLDEN") == "1";

    /// <summary>Checks a rendered frame against the stored picture of the same name.</summary>
    /// <param name="frame">The frame, from <c>CaptureRenderedFrame</c>.</param>
    /// <param name="name">The picture name, for example <c>dark-canvas</c>.</param>
    internal static void Check(WriteableBitmap? frame, string name)
    {
        if (!Active)
        {
            return;
        }

        Assert.NotNull(frame);
        var root = Root();
        var golden = Path.Combine(root, "tests", "ui-golden", name + ".png");
        using var encoded = new MemoryStream();
        frame.Save(encoded, new PngBitmapEncoderOptions());
        if (Updating)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(golden)!);
            File.WriteAllBytes(golden, encoded.ToArray());
            return;
        }

        var actualPath = Path.Combine(root, "artifacts", "ui-golden-actual", name + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(actualPath)!);
        File.WriteAllBytes(actualPath, encoded.ToArray());
        Assert.True(File.Exists(golden), $"No stored picture for {name}. Run scripts/update-golden.sh and commit tests/ui-golden.");

        encoded.Position = 0;
        using var actual = WriteableBitmap.Decode(encoded);
        using var expected = WriteableBitmap.Decode(File.OpenRead(golden));
        Assert.True(actual.PixelSize == expected.PixelSize, $"{name}: the picture is {actual.PixelSize} but the stored one is {expected.PixelSize}.");
        var share = ChangedShare(actual, expected);
        Assert.True(share <= PixelTolerance, $"{name}: {share:P2} of the pixels changed (limit {PixelTolerance:P1}). See artifacts/ui-golden-actual/{name}.png; if the change is wanted run scripts/update-golden.sh.");
        File.Delete(actualPath);
    }

    private static double ChangedShare(WriteableBitmap a, WriteableBitmap b)
    {
        var left = Pixels(a);
        var right = Pixels(b);
        long changed = 0;
        for (var i = 0; i + 3 < left.Length; i += 4)
        {
            if (Math.Abs(left[i] - right[i]) > ChannelTolerance
                || Math.Abs(left[i + 1] - right[i + 1]) > ChannelTolerance
                || Math.Abs(left[i + 2] - right[i + 2]) > ChannelTolerance)
            {
                changed++;
            }
        }

        return changed / (double)(left.Length / 4);
    }

    private static byte[] Pixels(WriteableBitmap bitmap)
    {
        using var buffer = bitmap.Lock();
        var width = buffer.Size.Width * 4;
        var result = new byte[width * buffer.Size.Height];
        for (var y = 0; y < buffer.Size.Height; y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(buffer.Address + (y * buffer.RowBytes), result, y * width, width);
        }

        return result;
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "AbRdfSuite.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new DirectoryNotFoundException("The repository root was not found.");
    }
}
