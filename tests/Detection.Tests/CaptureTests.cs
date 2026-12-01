using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Kingshot.Controller;
using Xunit;

namespace Detection.Tests;

/// <summary>
/// The capture path: raw screencap parsing, the adb server socket (against a fake server, so no
/// emulator is needed), and the OCR crop, which must match cropping the full frame to within rounding.
/// </summary>
public class CaptureTests
{
    const string GiantRhino = "giant-rhino-two-max.png";

    static Frame Load(string name) => Frame.FromFile(Path.Combine(AppContext.BaseDirectory, "fixtures", name));

    /// <summary>Encodes a frame the way Android's screencap does: optional text, header, RGBA pixels.</summary>
    static byte[] ToRawScreencap(Frame frame, int headerSize = 16, string prefix = "", int slack = 0)
    {
        var lead = Encoding.ASCII.GetBytes(prefix);
        var raw = new byte[lead.Length + headerSize + frame.Width * frame.Height * 4 + slack];
        lead.CopyTo(raw, 0);
        BitConverter.GetBytes(frame.Width).CopyTo(raw, lead.Length);
        BitConverter.GetBytes(frame.Height).CopyTo(raw, lead.Length + 4);
        BitConverter.GetBytes(1).CopyTo(raw, lead.Length + 8);
        for (var y = 0; y < frame.Height; y++)
        for (var x = 0; x < frame.Width; x++)
        {
            var (r, g, b) = frame.Pixel(x, y);
            var index = lead.Length + headerSize + (y * frame.Width + x) * 4;
            raw[index] = r; raw[index + 1] = g; raw[index + 2] = b; raw[index + 3] = 0; // alpha is forced opaque
        }
        return raw;
    }

    static void AssertSamePixels(Frame expected, Frame actual)
    {
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);
        for (var y = 0; y < Frame.LogicalHeight; y++)
        for (var x = 0; x < Frame.LogicalWidth; x++)
            if (expected.Pixel(x, y) != actual.Pixel(x, y))
                Assert.Fail($"Pixel ({x},{y}) differs: {expected.Pixel(x, y)} vs {actual.Pixel(x, y)}");
    }

    [Theory]
    [InlineData(16, "", 0)]
    [InlineData(12, "", 0)]
    [InlineData(16, "WARNING: linker: something unimportant\n", 0)]
    [InlineData(16, "", 4096)]
    [InlineData(12, "WARNING: x\n", 777)]
    public void Raw_screencap_is_parsed_in_place(int headerSize, string prefix, int slack)
    {
        var frame = Load(GiantRhino);
        var raw = ToRawScreencap(frame, headerSize, prefix, slack);
        var parsed = Frame.FromRawScreencap(raw, raw.Length - slack);
        Assert.NotNull(parsed);
        AssertSamePixels(frame, parsed!);
        Assert.Equal(Detector.DetectLevels(frame), Detector.DetectLevels(parsed!));
        using var bitmap = parsed!.ToBitmap();
        Assert.Equal(255, bitmap.GetPixel(10, 10).A);
    }

    [Fact]
    public void Raw_screencap_with_a_wrong_length_is_rejected()
    {
        var raw = ToRawScreencap(Load(GiantRhino));
        Assert.Null(Frame.FromRawScreencap(raw, raw.Length - 8)); // truncated capture
        Assert.Null(Frame.FromRawScreencap(new byte[64]));
    }

    public static IEnumerable<object[]> CropCases()
    {
        foreach (var scale in new[] { 2, 3, 4 })
        {
            for (var row = 0; row < 6; row++)
                yield return new object[] { 255, Detector.RowCenterY(row) - 16, 230, 22, scale }; // stat percentage
            yield return new object[] { 112, 710, 150, 40, scale };   // stone counter
            yield return new object[] { 0, 0, 60, 30, scale };        // top-left corner
            yield return new object[] { 490, 935, 50, 25, scale };    // bottom-right corner
        }
    }

    [Theory]
    [MemberData(nameof(CropCases))]
    public void CropScaled_matches_cropping_the_full_frame(int x, int y, int width, int height, int scale)
    {
        var frame = Load(GiantRhino);
        var logical = new Rectangle(x, y, width, height);
        using var actual = frame.CropScaled(logical, scale);

        // Reference: the original implementation, which drew from a bitmap of the whole frame.
        var source = logical;
        source.Intersect(new Rectangle(0, 0, frame.Width, frame.Height));
        using var expected = new Bitmap(source.Width * scale, source.Height * scale, PixelFormat.Format32bppArgb);
        using (var full = frame.ToBitmap())
        using (var graphics = Graphics.FromImage(expected))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            graphics.DrawImage(full, new Rectangle(0, 0, expected.Width, expected.Height), source, GraphicsUnit.Pixel);
        }

        // GDI+ rounds the filter differently depending on where the region sits in its source bitmap,
        // so a channel may be off by one level; anything more means the crop is reading the wrong pixels.
        Assert.Equal(expected.Size, actual.Size);
        for (var py = 0; py < expected.Height; py++)
        for (var px = 0; px < expected.Width; px++)
        {
            var a = expected.GetPixel(px, py);
            var b = actual.GetPixel(px, py);
            if (Math.Abs(a.R - b.R) > 1 || Math.Abs(a.G - b.G) > 1 || Math.Abs(a.B - b.B) > 1 || a.A != b.A)
                Assert.Fail($"Crop pixel ({px},{py}) differs: {a} vs {b}");
        }
    }

    // ------------------------------------------------------------------ fake adb server

    /// <summary>Serves one connection the way the adb server does and records the requests it saw.</summary>
    sealed class FakeAdbServer : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly Task serving;
        public List<string> Requests { get; } = new();
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public FakeAdbServer(byte[] payload, string? failOn = null)
        {
            listener.Start();
            serving = Task.Run(() =>
            {
                using var client = listener.AcceptTcpClient();
                var stream = client.GetStream();
                for (var step = 0; step < 2; step++)
                {
                    var request = ReadRequest(stream);
                    lock (Requests) Requests.Add(request);
                    if (failOn is not null && request.StartsWith(failOn))
                    {
                        var reason = "device offline";
                        stream.Write(Encoding.ASCII.GetBytes("FAIL" + reason.Length.ToString("x4") + reason));
                        return;
                    }
                    stream.Write("OKAY"u8);
                }
                // Dribble the frame out in uneven chunks, like a real socket.
                for (var sent = 0; sent < payload.Length;)
                {
                    var chunk = Math.Min(payload.Length - sent, 60_000 + sent % 7919);
                    stream.Write(payload, sent, chunk);
                    sent += chunk;
                }
            });
        }

        static string ReadRequest(NetworkStream stream)
        {
            var header = new byte[4];
            stream.ReadExactly(header);
            var body = new byte[Convert.ToInt32(Encoding.ASCII.GetString(header), 16)];
            stream.ReadExactly(body);
            return Encoding.ASCII.GetString(body);
        }

        public void Dispose()
        {
            try { serving.Wait(5000); } catch { }
            listener.Stop();
        }
    }

    [Theory]
    [InlineData(0)]          // first capture: size unknown
    [InlineData(-1)]         // later captures: exact size known (filled in below)
    [InlineData(1000)]       // stale hint (resolution changed): buffer must grow
    public void Socket_screencap_returns_the_frame_the_server_sent(int sizeHint)
    {
        var frame = Load(GiantRhino);
        var raw = ToRawScreencap(frame);
        if (sizeHint < 0) sizeHint = raw.Length;
        using var server = new FakeAdbServer((byte[])raw.Clone());

        var captured = AdbSocket.Screencap("127.0.0.1:16384", server.Port, sizeHint, out var length, timeoutMs: 5000);

        Assert.NotNull(captured);
        Assert.Equal(raw.Length, length);
        AssertSamePixels(frame, captured!);
        Assert.Equal(new[] { "host:transport:127.0.0.1:16384", "exec:screencap" }, server.Requests);
    }

    [Theory]
    [InlineData("host:transport")]
    [InlineData("exec:")]
    public void Socket_screencap_returns_null_when_the_server_refuses(string failOn)
    {
        using var server = new FakeAdbServer(Array.Empty<byte>(), failOn);
        Assert.Null(AdbSocket.Screencap("emulator-5554", server.Port, 0, out _, timeoutMs: 5000));
    }

    [Fact]
    public void Socket_screencap_returns_null_for_a_truncated_frame()
    {
        var raw = ToRawScreencap(Load(GiantRhino));
        using var server = new FakeAdbServer(raw[..(raw.Length / 2)]);
        Assert.Null(AdbSocket.Screencap("emulator-5554", server.Port, raw.Length, out _, timeoutMs: 5000));
    }

    [Fact]
    public void Socket_screencap_returns_null_when_no_server_is_listening()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        Assert.Null(AdbSocket.Screencap("emulator-5554", port, 0, out _, timeoutMs: 2000));
    }

    [Fact]
    public void Pace_cap_defaults_to_4200_and_can_be_turned_off()
    {
        Assert.Equal(4200, Options.Parse(Array.Empty<string>()).MaxRate);
        Assert.Equal(0, Options.Parse(new[] { "--max-rate=0" }).MaxRate);
    }
}
