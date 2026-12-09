using System;
using System.Diagnostics;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DualScreen.Remote;
using Xunit;
using Xunit.Abstractions;

/// <summary>End-to-end through a running relay (DS_TEST_RELAY_URL, e.g. ws://127.0.0.1:8787 from `wrangler dev`).</summary>
public class RelayTests
{
    private readonly ITestOutputHelper _out;
    public RelayTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void RoomIdIsStableAndPrivate()
    {
        string a = RelayStream.RoomId("ABCDEF0123456789abcdef0123456789", new string('A', 64));
        Assert.Equal(40, a.Length);
        Assert.Equal(a, RelayStream.RoomId("abcdef0123456789abcdef0123456789", new string('a', 64)));
        Assert.NotEqual(a, RelayStream.RoomId("abcdef0123456789abcdef0123456789", new string('b', 64)));
        // Same formula as Android (StreamHub/RelayTransport.roomId): sha256("dualscreen/relay/1|host|hash")[:40]
        string expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "dualscreen/relay/1|abcdef0123456789abcdef0123456789|" + new string('a', 64)))).ToLowerInvariant()[..40];
        Assert.Equal(expected, a);
    }

    private static async Task<ClientWebSocket> Join(string baseUrl, string room, string role, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri($"{baseUrl}/v1/{room}?role={role}"), ct);
        return ws;
    }

    private static async Task WaitPeer(ClientWebSocket ws, CancellationToken ct)
    {
        var buf = new byte[64];
        while (true)
        {
            var r = await ws.ReceiveAsync(buf, ct);
            if (r.MessageType == WebSocketMessageType.Text && Encoding.UTF8.GetString(buf, 0, r.Count) == "peer:1") return;
        }
    }

    [Fact]
    public async Task TlsSessionThroughRelay()
    {
        string? url = Environment.GetEnvironmentVariable("DS_TEST_RELAY_URL");
        if (string.IsNullOrEmpty(url)) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        string room = RelayStream.RoomId(Guid.NewGuid().ToString("N"), Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var req = new CertificateRequest("CN=test", key, HashAlgorithmName.SHA256);
        using var eph = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var cert = new X509Certificate2(eph.Export(X509ContentType.Pfx));
        string fp = Convert.ToHexString(SHA256.HashData(cert.RawData));

        var pcWs = await Join(url, room, "pc", cts.Token);   // PC waits first, like RelayHost
        await Task.Delay(300);
        var devWs = await Join(url, room, "dev", cts.Token);
        await Task.WhenAll(WaitPeer(pcWs, cts.Token), WaitPeer(devWs, cts.Token));

        using var pcSsl = new SslStream(new RelayStream(pcWs));
        using var devSsl = new SslStream(new RelayStream(devWs), false,
            (_, c, _, _) => Convert.ToHexString(SHA256.HashData(c!.GetRawCertData())) == fp); // pinning like the phone
        await Task.WhenAll(
            pcSsl.AuthenticateAsServerAsync(cert),
            devSsl.AuthenticateAsClientAsync("dualscreen"));

        byte[] payload = RandomNumberGenerator.GetBytes(20 * 1024 * 1024);
        var sw = Stopwatch.StartNew();
        var send = Task.Run(async () => { await pcSsl.WriteAsync(payload, cts.Token); await pcSsl.FlushAsync(cts.Token); });
        byte[] got = new byte[payload.Length];
        await devSsl.ReadExactlyAsync(got, cts.Token);
        await send;
        _out.WriteLine($"20 MiB through relay+TLS in {sw.ElapsedMilliseconds} ms ({payload.Length * 8.0 / sw.Elapsed.TotalSeconds / 1e6:0} Mbit/s, local)");
        Assert.Equal(SHA256.HashData(payload), SHA256.HashData(got));

        // Phone → PC direction (input/stats)
        await devSsl.WriteAsync("hola"u8.ToArray(), cts.Token);
        var back = new byte[4];
        await pcSsl.ReadExactlyAsync(back, cts.Token);
        Assert.Equal("hola", Encoding.UTF8.GetString(back));

        // Phone leaves: the PC stream ends (peer:0)
        devWs.Abort();
        var one = new byte[1];
        await Assert.ThrowsAnyAsync<Exception>(async () => { if (await pcSsl.ReadAsync(one, cts.Token) == 0) throw new System.IO.EndOfStreamException(); });
    }
}
