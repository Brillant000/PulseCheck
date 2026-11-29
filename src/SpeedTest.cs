using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace PulseCheck;

public enum SpeedPhase { Idle, Ping, Download, Upload, Done }

/// <summary>A live reading while the test runs: which phase, the current speed in Mb/s, and how far the phase has gone (0 to 1).</summary>
public readonly record struct SpeedUpdate(SpeedPhase Phase, double Mbps, double Fraction);

public sealed record SpeedResult(double PingMs, double JitterMs, double DownMbps, double UpMbps, string Server, DateTime When);

/// <summary>
/// Connection speed test: latency and jitter, then download and upload throughput, measured over several parallel connections
/// to Cloudflare's public speed-test servers (speed.cloudflare.com). Only random test data travels; nothing about the user.
/// </summary>
public sealed class SpeedTest : IDisposable
{
    public string Host { get; init; } = "https://speed.cloudflare.com";
    public int Streams { get; init; } = 4;
    /// <summary>The first seconds of a transfer are not counted: connections are still ramping up.</summary>
    public TimeSpan Warmup { get; init; } = TimeSpan.FromSeconds(1.5);
    public TimeSpan Measure { get; init; } = TimeSpan.FromSeconds(8);
    public int PingSamples { get; init; } = 15;

    readonly HttpClient http;

    public SpeedTest(HttpMessageHandler? handler = null)
    {
        http = new HttpClient(handler ?? new SocketsHttpHandler { MaxConnectionsPerServer = 16, EnableMultipleHttp2Connections = true }, disposeHandler: true)
        { Timeout = Timeout.InfiniteTimeSpan };
    }

    public void Dispose() => http.Dispose();

    public static double Mbps(long bytes, double seconds) => seconds <= 0 ? 0 : bytes * 8.0 / seconds / 1e6;

    /// <summary>
    /// Mean difference between two consecutive latency readings. The 20 % largest differences are left out, so that one
    /// isolated spike (a Wi-Fi hiccup) does not make a steady connection look unstable.
    /// </summary>
    public static double Jitter(IReadOnlyList<double> ms)
    {
        if (ms.Count < 2) return 0;
        var diffs = new List<double>();
        for (int i = 1; i < ms.Count; i++) diffs.Add(Math.Abs(ms[i] - ms[i - 1]));
        diffs.Sort();
        int keep = diffs.Count - (int)(diffs.Count * 0.2);
        return diffs.Take(keep).Average();
    }
    public static double Median(IReadOnlyList<double> v)
    {
        if (v.Count == 0) return 0;
        var s = v.OrderBy(x => x).ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }

    public async Task<SpeedResult> RunAsync(IProgress<SpeedUpdate>? progress, CancellationToken ct)
    {
        progress?.Report(new SpeedUpdate(SpeedPhase.Ping, 0, 0));
        var (ping, jitter, server) = await PingAsync(ct);
        double down = await TransferAsync(download: true, progress, ct);
        double up = await TransferAsync(download: false, progress, ct);
        progress?.Report(new SpeedUpdate(SpeedPhase.Done, 0, 1));
        return new SpeedResult(ping, jitter, down, up, server, DateTime.Now);
    }

    async Task<(double ping, double jitter, string server)> PingAsync(CancellationToken ct)
    {
        var times = new List<double>(); string server = "Cloudflare";
        for (int i = 0; i <= PingSamples; i++)
        {
            ct.ThrowIfCancellationRequested();
            var sw = Stopwatch.StartNew();
            using var r = await http.GetAsync($"{Host}/__down?bytes=0", HttpCompletionOption.ResponseHeadersRead, ct);
            r.EnsureSuccessStatusCode();
            await r.Content.ReadAsByteArrayAsync(ct);
            sw.Stop();
            if (i == 0) { server = ServerName(r); continue; }     // the first request also opens the connection: not a latency reading
            times.Add(sw.Elapsed.TotalMilliseconds);
        }
        return (Median(times), Jitter(times), server);
    }

    static string ServerName(HttpResponseMessage r)
    {
        string? city = r.Headers.TryGetValues("cf-meta-city", out var c) ? c.FirstOrDefault() : null;
        return string.IsNullOrWhiteSpace(city) ? "Cloudflare" : "Cloudflare · " + WebUtility.UrlDecode(city);
    }

    async Task<double> TransferAsync(bool download, IProgress<SpeedUpdate>? progress, CancellationToken ct)
    {
        var phase = download ? SpeedPhase.Download : SpeedPhase.Upload;
        long total = 0, atWarm = -1; double warmSec = 0; Exception? failure = null;
        void Add(long n) => Interlocked.Add(ref total, n);

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var whole = Warmup + Measure;
        stop.CancelAfter(whole);
        var workers = Enumerable.Range(0, Streams).Select(_ => Task.Run(async () =>
        {
            try { if (download) await DownloadWorker(Add, stop.Token); else await UploadWorker(Add, stop.Token); }
            catch (Exception) when (stop.IsCancellationRequested) { }          // time is up (or the user cancelled)
            catch (Exception e) { lock (stop) failure ??= e; }
        })).ToList();

        var sw = Stopwatch.StartNew();
        long last = 0; double lastT = 0, live = 0;
        while (!stop.IsCancellationRequested && !(failure != null && Interlocked.Read(ref total) == 0))
        {
            try { await Task.Delay(150, stop.Token); } catch (OperationCanceledException) { break; }
            double t = sw.Elapsed.TotalSeconds; long cur = Interlocked.Read(ref total);
            if (atWarm < 0 && t >= Warmup.TotalSeconds) { atWarm = cur; warmSec = t; }
            live = live == 0 ? Mbps(cur - last, t - lastT) : 0.6 * live + 0.4 * Mbps(cur - last, t - lastT);
            last = cur; lastT = t;
            progress?.Report(new SpeedUpdate(phase, live, Math.Min(1, t / whole.TotalSeconds)));
        }
        stop.Cancel();
        await Task.WhenAll(workers);
        ct.ThrowIfCancellationRequested();

        long all = Interlocked.Read(ref total);
        if (failure != null && all == 0) throw failure;
        double elapsed = sw.Elapsed.TotalSeconds;
        double result = atWarm >= 0 ? Mbps(all - atWarm, elapsed - warmSec) : Mbps(all, elapsed);
        progress?.Report(new SpeedUpdate(phase, result, 1));
        return result;
    }

    async Task DownloadWorker(Action<long> add, CancellationToken token)
    {
        var buffer = new byte[64 * 1024];
        while (!token.IsCancellationRequested)
        {
            using var resp = await http.GetAsync($"{Host}/__down?bytes=25000000", HttpCompletionOption.ResponseHeadersRead, token);
            resp.EnsureSuccessStatusCode();
            using var s = await resp.Content.ReadAsStreamAsync(token);
            int n;
            while ((n = await s.ReadAsync(buffer, token)) > 0) add(n);
        }
    }

    async Task UploadWorker(Action<long> add, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            using var content = new RandomContent(10_000_000, add);
            using var resp = await http.PostAsync($"{Host}/__up", content, token);
            resp.EnsureSuccessStatusCode();
        }
    }

    /// <summary>Random (incompressible) bytes sent as they are produced; each written block is counted.</summary>
    sealed class RandomContent : HttpContent
    {
        static readonly byte[] Block = MakeBlock();
        readonly long size; readonly Action<long> add;

        public RandomContent(long size, Action<long> add)
        {
            this.size = size; this.add = add;
            Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        }

        static byte[] MakeBlock() { var b = new byte[64 * 1024]; RandomNumberGenerator.Fill(b); return b; }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            long left = size;
            while (left > 0)
            {
                int n = (int)Math.Min(Block.Length, left);
                await stream.WriteAsync(Block.AsMemory(0, n), cancellationToken);
                add(n); left -= n;
            }
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override bool TryComputeLength(out long length) { length = size; return true; }
    }
}

/// <summary>The last speed tests, newest first, kept in a small local file.</summary>
public static class SpeedHistory
{
    public const int Keep = 20;

    public static string FilePath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseCheck", "speedtests.json");

    public static List<SpeedResult> Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<List<SpeedResult>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { /* a damaged history is simply empty */ }
        return new();
    }

    public static void Add(SpeedResult r)
    {
        try
        {
            var list = Load(); list.Insert(0, r);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(list.Take(Keep).ToList()));
        }
        catch (Exception e) { CrashLog.Write(e, "speed history"); }
    }
}
