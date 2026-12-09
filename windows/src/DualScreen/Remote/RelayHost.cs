using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DualScreen.Core;
using DualScreen.Net;

namespace DualScreen.Remote;

/// <summary>
/// "Por Internet" connections through the DualScreen relay (Cloudflare Worker, relay/). For every paired phone
/// the PC keeps one idle outbound WebSocket in that phone's private room; when the phone joins ("peer:1") the
/// socket becomes the session stream and the PC runs the usual TLS server handshake over it. Outbound port 443
/// only: works behind any NAT/firewall, with no admin rights and no TURN.
/// </summary>
public sealed class RelayHost : IDisposable
{
    private readonly HostIdentity _identity;
    private readonly PairingService _pairing;
    private readonly Func<System.IO.Stream, string, Task> _onRawStream; // TLS server handshake + session
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _rooms = new();
    private CancellationTokenSource? _cts;

    public string Url => !string.IsNullOrWhiteSpace(SettingsStore.Current.RelayUrl)
        ? SettingsStore.Current.RelayUrl.Trim() : AppInfo.Repo.RelayUrl;

    public int Connected => _connected;
    private int _connected;

    public RelayHost(HostIdentity identity, PairingService pairing, Func<System.IO.Stream, string, Task> onRawStream)
    {
        _identity = identity;
        _pairing = pairing;
        _onRawStream = onRawStream;
        _pairing.Changed += () => { if (_cts != null) Sync(); };
    }

    public void Start()
    {
        if (_cts != null || string.IsNullOrWhiteSpace(Url)) return;
        _cts = new CancellationTokenSource();
        Sync();
        Log.Info($"Relay enabled ({Url})");
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
        foreach (var c in _rooms.Values) c.Cancel();
        _rooms.Clear();
    }

    /// <summary>One room per paired device; rooms of revoked devices are closed.</summary>
    private void Sync()
    {
        var root = _cts;
        if (root == null) return;
        var wanted = _pairing.Devices
            .Where(d => !string.IsNullOrEmpty(d.TokenHash))
            .ToDictionary(d => RelayStream.RoomId(_identity.HostId, d.TokenHash), d => d.Name);
        foreach (var room in _rooms.Keys.Except(wanted.Keys).ToList())
            if (_rooms.TryRemove(room, out var c)) c.Cancel();
        foreach (var (room, name) in wanted)
        {
            if (_rooms.ContainsKey(room)) continue;
            var cts = CancellationTokenSource.CreateLinkedTokenSource(root.Token);
            if (_rooms.TryAdd(room, cts)) _ = RoomLoop(room, name, cts.Token);
        }
    }

    private async Task RoomLoop(string room, string deviceName, CancellationToken ct)
    {
        int backoff = 1;
        string wsUrl = Url.TrimEnd('/').Replace("https://", "wss://").Replace("http://", "ws://") + $"/v1/{room}?role=pc";
        while (!ct.IsCancellationRequested)
        {
            var ws = new ClientWebSocket();
            ws.Options.KeepAliveInterval = TimeSpan.Zero; // we send "ping" text ourselves (answered without waking the relay)
            bool handedOver = false;
            try
            {
                await ws.ConnectAsync(new Uri(wsUrl), ct).ConfigureAwait(false);
                backoff = 1;
                using var pinger = new Timer(_ =>
                {
                    if (ws.State == WebSocketState.Open && !handedOver)
                        _ = ws.SendAsync("ping"u8.ToArray(), WebSocketMessageType.Text, true, CancellationToken.None);
                }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

                // Wait until the phone is in the room.
                var buf = new byte[256];
                while (!ct.IsCancellationRequested)
                {
                    var r = await ws.ReceiveAsync(buf, ct).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    if (r.MessageType == WebSocketMessageType.Text && Encoding.UTF8.GetString(buf, 0, r.Count) == "peer:1")
                    {
                        handedOver = true;
                        break;
                    }
                }
                if (handedOver)
                {
                    Log.Info($"Relay: {deviceName} joined room {room[..8]}…");
                    Interlocked.Increment(ref _connected);
                    var stream = new RelayStream(ws);
                    try
                    {
                        await _onRawStream(stream, deviceName).ConfigureAwait(false);
                        // The session runs in the background: keep this room busy until it ends, otherwise a
                        // new "pc" socket would replace (and cut) the one carrying the session.
                        await stream.Closed.WaitAsync(ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { stream.Dispose(); throw; }
                    catch (Exception ex) { Log.Info($"Relay session with {deviceName} ended: {ex.Message}"); stream.Dispose(); }
                    finally { Interlocked.Decrement(ref _connected); }
                    // The session owns the stream; once it ends, open a fresh socket for the next connection.
                    continue;
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Log.Info($"Relay room {room[..8]}…: {ex.Message}");
            }
            finally
            {
                if (!handedOver) { try { ws.Abort(); } catch { } ws.Dispose(); }
            }
            try { await Task.Delay(TimeSpan.FromSeconds(backoff), ct).ConfigureAwait(false); } catch { break; }
            backoff = Math.Min(backoff * 2, 60);
        }
    }

    public void Dispose() => Stop();
}
