using System;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DualScreen.Remote;

/// <summary>
/// Byte stream over a relay WebSocket (binary messages). Text messages are relay control ("peer:0", "pong")
/// and never reach the stream; "peer:0" ends it. Writes are chunked at 64 KiB and awaited, so a slow
/// mobile link shows up as write time — the bitrate controller reacts to it as it does on TCP.
/// </summary>
public sealed class RelayStream : Stream
{
    private const int Chunk = 64 * 1024;
    private readonly ClientWebSocket _ws;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly byte[] _rx = new byte[256 * 1024];
    private int _rxPos, _rxLen;
    private bool _eof;
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the stream is disposed or the relay connection ends.</summary>
    public Task Closed => _closed.Task;

    public RelayStream(ClientWebSocket ws) => _ws = ws;

    /// <summary>Room id shared by a PC and one paired phone (see relay/src/index.js).</summary>
    public static string RoomId(string hostId, string tokenHash)
    {
        byte[] h = SHA256.HashData(Encoding.UTF8.GetBytes($"dualscreen/relay/1|{hostId.ToLowerInvariant()}|{tokenHash.ToLowerInvariant()}"));
        return Convert.ToHexString(h).ToLowerInvariant()[..40];
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        while (_rxPos >= _rxLen)
        {
            if (_eof) return 0;
            var r = await _ws.ReceiveAsync(_rx.AsMemory(), ct).ConfigureAwait(false);
            if (r.MessageType == WebSocketMessageType.Close) { _eof = true; _closed.TrySetResult(); return 0; }
            if (r.MessageType == WebSocketMessageType.Text)
            {
                string text = Encoding.UTF8.GetString(_rx, 0, r.Count);
                if (text == "peer:0") { _eof = true; _closed.TrySetResult(); return 0; }
                continue; // "pong", "peer:1"
            }
            _rxPos = 0;
            _rxLen = r.Count;
        }
        int n = Math.Min(buffer.Length, _rxLen - _rxPos);
        _rx.AsMemory(_rxPos, n).CopyTo(buffer);
        _rxPos += n;
        return n;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            for (int pos = 0; pos < buffer.Length; pos += Chunk)
            {
                var part = buffer.Slice(pos, Math.Min(Chunk, buffer.Length - pos));
                await _ws.SendAsync(part, WebSocketMessageType.Binary, true, ct).ConfigureAwait(false);
            }
        }
        finally { _sendLock.Release(); }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override void Write(byte[] buffer, int offset, int count) =>
        WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override void Flush() { }
    public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _ws.Abort(); } catch { }
            _ws.Dispose();
            _closed.TrySetResult();
        }
        base.Dispose(disposing);
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
