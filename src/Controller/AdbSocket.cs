using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Kingshot.Controller;

/// <summary>
/// Talks to the local adb server over its TCP socket. This is what "adb exec-out screencap" does
/// internally, minus starting an adb.exe process and piping 2 MB through it for every frame.
/// </summary>
public static class AdbSocket
{
    /// <summary>The adb server's port: ANDROID_ADB_SERVER_PORT when set, otherwise 5037.</summary>
    public static int DefaultPort =>
        int.TryParse(Environment.GetEnvironmentVariable("ANDROID_ADB_SERVER_PORT"), out var port) && port is > 0 and < 65536 ? port : 5037;

    /// <summary>
    /// Fetches one raw screencap from <paramref name="device"/>. Returns null on any failure (server
    /// not running, device offline, service refused, short or malformed data) so the caller can fall
    /// back to the adb.exe path. <paramref name="sizeHint"/> is the byte count of the previous
    /// capture (0 when unknown); frames are the same size every time, so it sizes the buffer exactly.
    /// </summary>
    public static Frame? Screencap(string device, int port, int sizeHint, out int length, int timeoutMs = 15000)
    {
        length = 0;
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true,
                ReceiveTimeout = timeoutMs,
                SendTimeout = 5000,
                ReceiveBufferSize = 1 << 20
            };
            socket.Connect(IPAddress.Loopback, port);
            if (!Request(socket, "host:transport:" + device) || !Request(socket, "exec:screencap"))
                return null;

            var buffer = new byte[sizeHint > 0 ? sizeHint + 4096 : 1 << 22];
            while (true)
            {
                if (length == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
                var read = socket.Receive(buffer, length, buffer.Length - length, SocketFlags.None);
                if (read <= 0) break;
                length += read;
            }
            return length < 16 ? null : Frame.FromRawScreencap(buffer, length);
        }
        catch (Exception error) when (error is SocketException or IOException or ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>Sends one request (4 hex digits of length, then the text) and reads the OKAY/FAIL status.</summary>
    static bool Request(Socket socket, string request)
    {
        var body = Encoding.ASCII.GetBytes(request);
        var message = new byte[4 + body.Length];
        Encoding.ASCII.GetBytes(body.Length.ToString("x4"), message);
        body.CopyTo(message, 4);
        socket.Send(message);

        Span<byte> status = stackalloc byte[4];
        var received = 0;
        while (received < 4)
        {
            var read = socket.Receive(status[received..]);
            if (read <= 0) return false;
            received += read;
        }
        return status.SequenceEqual("OKAY"u8);
    }
}
