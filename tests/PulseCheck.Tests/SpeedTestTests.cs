using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using PulseCheck;
using Xunit;

namespace PulseCheck.Tests;

public class SpeedTestTests
{
    /// <summary>A pretend speed server: instant latency answers, an endless download, and an upload that swallows everything.</summary>
    sealed class FakeServer : HttpMessageHandler
    {
        public int Downloads, Uploads;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            if (request.Method == HttpMethod.Post)
            {
                Interlocked.Increment(ref Uploads);
                await request.Content!.CopyToAsync(Stream.Null, ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            var resp = new HttpResponseMessage(HttpStatusCode.OK);
            resp.Headers.Add("cf-meta-city", "Paris");
            if (url.EndsWith("bytes=0")) { resp.Content = new ByteArrayContent(Array.Empty<byte>()); return resp; }
            Interlocked.Increment(ref Downloads);
            resp.Content = new StreamContent(new EndlessStream());
            return resp;
        }
    }

    sealed class EndlessStream : Stream
    {
        public override int Read(byte[] buffer, int offset, int count) { Thread.Sleep(1); return count; }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) { await Task.Delay(1, ct); return buffer.Length; }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    static SpeedTest Make(FakeServer s) => new(s) { Streams = 2, Warmup = TimeSpan.FromMilliseconds(150), Measure = TimeSpan.FromMilliseconds(500), PingSamples = 4 };

    [Fact]
    public async Task A_complete_test_reports_latency_download_upload_and_the_server_name()
    {
        var server = new FakeServer(); var updates = new System.Collections.Generic.List<SpeedUpdate>();
        using var test = Make(server);
        var r = await test.RunAsync(new Progress<SpeedUpdate>(updates.Add), CancellationToken.None);
        Assert.True(r.PingMs >= 0); Assert.True(r.JitterMs >= 0);
        Assert.True(r.DownMbps > 0); Assert.True(r.UpMbps > 0);
        Assert.Equal("Cloudflare · Paris", r.Server);
        Assert.True(server.Downloads > 0); Assert.True(server.Uploads > 0);
        await Task.Delay(50);                                           // Progress posts its callbacks asynchronously
        Assert.Contains(updates, u => u.Phase == SpeedPhase.Download && u.Fraction >= 1);
        Assert.Contains(updates, u => u.Phase == SpeedPhase.Upload && u.Fraction >= 1);
        Assert.Contains(updates, u => u.Phase == SpeedPhase.Done);
    }

    [Fact]
    public async Task Cancelling_stops_the_test_with_an_OperationCanceledException()
    {
        using var test = Make(new FakeServer());
        using var cts = new CancellationTokenSource(); cts.CancelAfter(200);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.RunAsync(null, cts.Token));
    }

    sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => throw new HttpRequestException("no network");
    }

    [Fact]
    public async Task Without_a_connection_the_test_fails_with_the_network_error_instead_of_reporting_zero()
    {
        using var test = new SpeedTest(new Offline()) { PingSamples = 2 };
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => test.RunAsync(null, CancellationToken.None));
        Assert.Contains("no network", e.Message);
    }

    [Theory]
    [InlineData(12_500_000L, 1.0, 100.0)]
    [InlineData(0L, 5.0, 0.0)]
    [InlineData(1_000_000L, 0.0, 0.0)]
    public void Throughput_is_bits_per_second_in_megabits(long bytes, double seconds, double mbps) => Assert.Equal(mbps, SpeedTest.Mbps(bytes, seconds), 6);

    [Fact]
    public void Jitter_is_the_mean_difference_between_consecutive_readings_and_the_median_ignores_outliers()
    {
        Assert.Equal(0, SpeedTest.Jitter(new double[] { 20 }));
        Assert.Equal(2, SpeedTest.Jitter(new double[] { 10, 12, 10, 12 }), 6);
        Assert.Equal(12, SpeedTest.Median(new double[] { 10, 12, 500, 11, 13 }));
        // one spike among 15 readings must not drown a steady 30 ms connection
        var steady = new double[] { 30, 31, 30, 32, 30, 31, 30, 1600, 31, 30, 32, 30, 31, 30, 31 };
        Assert.True(SpeedTest.Jitter(steady) < 5);
        Assert.Equal(11.5, SpeedTest.Median(new double[] { 10, 11, 12, 13 }));
    }

    [Fact]
    public void The_gauge_uses_a_log_scale_between_0_and_1000_megabits()
    {
        Assert.Equal(0, SpeedGauge.Fraction(0), 6);
        Assert.Equal(1, SpeedGauge.Fraction(1000), 6);
        Assert.Equal(1, SpeedGauge.Fraction(5000), 6);                  // beyond the scale: full
        Assert.True(SpeedGauge.Fraction(10) > 0.3 && SpeedGauge.Fraction(10) < 0.4);
        Assert.True(SpeedGauge.Fraction(100) > SpeedGauge.Fraction(10));
    }

    [Fact]
    public void The_history_keeps_the_20_newest_tests_newest_first()
    {
        var old = SpeedHistory.FilePath; var dir = Path.Combine(Path.GetTempPath(), "pulsecheck-sp-" + Guid.NewGuid().ToString("N"));
        SpeedHistory.FilePath = Path.Combine(dir, "speedtests.json");
        try
        {
            for (int i = 0; i < 25; i++) SpeedHistory.Add(new SpeedResult(10 + i, 1, 100 + i, 20, "Cloudflare", new DateTime(2026, 12, 1).AddMinutes(i)));
            var list = SpeedHistory.Load();
            Assert.Equal(20, list.Count);
            Assert.Equal(124, list[0].DownMbps);
            File.WriteAllText(SpeedHistory.FilePath, "garbage");
            Assert.Empty(SpeedHistory.Load());                           // damaged file: empty, no crash
        }
        finally { SpeedHistory.FilePath = old; try { Directory.Delete(dir, true); } catch { } }
    }
}