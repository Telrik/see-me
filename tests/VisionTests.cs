using System.Drawing.Imaging;
using OpenCvSharp;
using Xunit;

namespace SeeMe.Tests;

public sealed class VisionTests
{
    [Fact]
    public void AcceptsMjpegWithoutRepeatedHuffmanTables()
    {
        // One uniform 8 x 8 grayscale block, default DC/AC tables and byte padding.
        var jpeg = Convert.FromHexString("FFD8FFC0000B080008000801011100FFDA0008010100003F002BFFD9");
        Assert.Equal(JpegCheck.Result.Ok, JpegCheck.Check(jpeg));
        Assert.Equal(JpegCheck.Result.Corrupt, JpegCheck.Check(jpeg.AsSpan(0, jpeg.Length - 1)));
    }

    [Fact]
    public void AcceptsCompleteJpegAndRejectsDroppedTail()
    {
        using var mat = new Mat(48, 64, MatType.CV_8UC3, Scalar.FromRgb(20, 60, 100));
        var bytes = mat.ImEncode(".jpg");
        Assert.Equal(JpegCheck.Result.Ok, JpegCheck.Check(bytes));
        Assert.Equal(JpegCheck.Result.Corrupt, JpegCheck.Check(bytes.AsSpan(0, bytes.Length - 2)));
        Assert.Equal(JpegCheck.Result.Corrupt, JpegCheck.Check(bytes.AsSpan(0, bytes.Length / 2)));
    }

    [Theory]
    [InlineData("FFD8FFC00002")]
    [InlineData("FFD8FFC4000301")]
    [InlineData("FFD8FFDD0002")]
    [InlineData("FFD8FFDA0002")]
    [InlineData("FFD8FFD9")]
    [InlineData("")]
    public void IncompleteWebcamHeadersAreDropped(string hex)
    {
        Assert.Equal(JpegCheck.Result.Corrupt, JpegCheck.Check(Convert.FromHexString(hex)));
    }

    [Fact]
    public void ProgressiveJpegIsDelegatedToOpenCv()
    {
        Assert.Equal(JpegCheck.Result.Unsupported, JpegCheck.Check([0xff, 0xd8, 0xff, 0xc2, 0, 2]));
    }

    [Fact]
    public void DashboardRendersWithoutUsingDevices()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new MainForm(preview: true);
                window.FormBorderStyle = FormBorderStyle.None;
                window.ClientSize = new System.Drawing.Size(1024, 900);
                window.ShowInTaskbar = false;
                window.Opacity = 0;
                window.StartPosition = FormStartPosition.Manual;
                window.Location = new System.Drawing.Point(-20000, -20000);
                window.Show();
                window.PerformLayout();
                using var bitmap = new Bitmap(window.Width, window.Height);
                window.DrawToBitmap(bitmap, window.ClientRectangle);
                Assert.Equal("See Me", window.Text);
                Assert.NotEqual(bitmap.GetPixel(2, 2), bitmap.GetPixel(70, 130));
                if (Environment.GetEnvironmentVariable("SEE_ME_SCREENSHOT") is { } path)
                    bitmap.Save(path, ImageFormat.Png);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        Assert.Null(failure);
    }
}
