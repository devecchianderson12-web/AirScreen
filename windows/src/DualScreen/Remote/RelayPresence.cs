using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using DualScreen.Core;

namespace DualScreen.Remote;

/// <summary>
/// Which linked PCs are on, asked to the relay (GET /v1/&lt;room&gt;/presence). Works from any network, like the
/// Android list. Results are cached; refresh runs in the background at most every 15 s.
/// </summary>
public static class RelayPresence
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private static readonly ConcurrentDictionary<string, bool> Online = new();
    private static DateTime _last = DateTime.MinValue;
    private static int _busy;

    public static string BaseUrl => (!string.IsNullOrWhiteSpace(SettingsStore.Current.RelayUrl)
        ? SettingsStore.Current.RelayUrl.Trim() : AppInfo.Repo.RelayUrl).TrimEnd('/');

    /// <summary>Room shared with that PC (same formula as RelayStream.RoomId / Android).</summary>
    public static string Room(string hostId, string token) =>
        RelayStream.RoomId(hostId, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant());

    /// <summary>true = on, false = off, null = unknown (not checked yet or no Internet).</summary>
    public static bool? Of(string hostId) => Online.TryGetValue(hostId, out bool v) ? v : null;

    public static event Action? Changed;

    public static void Refresh(System.Collections.Generic.IEnumerable<(string HostId, string Token)> hosts, bool force = false)
    {
        if (string.IsNullOrEmpty(BaseUrl)) return;
        if (!force && DateTime.UtcNow - _last < TimeSpan.FromSeconds(15)) return;
        if (System.Threading.Interlocked.Exchange(ref _busy, 1) == 1) return;
        _last = DateTime.UtcNow;
        var list = new System.Collections.Generic.List<(string, string)>(hosts);
        _ = Task.Run(async () =>
        {
            bool changed = false;
            try
            {
                foreach (var (hostId, token) in list)
                {
                    bool? v = null;
                    try
                    {
                        string json = await Http.GetStringAsync($"{BaseUrl}/v1/{Room(hostId, token)}/presence").ConfigureAwait(false);
                        using var doc = JsonDocument.Parse(json);
                        v = doc.RootElement.GetProperty("pc").GetBoolean();
                    }
                    catch { }
                    if (v == null) { changed |= Online.TryRemove(hostId, out _); }
                    else if (!Online.TryGetValue(hostId, out bool old) || old != v) { Online[hostId] = v.Value; changed = true; }
                }
            }
            finally { System.Threading.Interlocked.Exchange(ref _busy, 0); }
            if (changed) Changed?.Invoke();
        });
    }
}
