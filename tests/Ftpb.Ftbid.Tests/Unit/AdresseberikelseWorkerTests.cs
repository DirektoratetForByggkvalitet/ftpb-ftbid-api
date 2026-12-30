using Ftpb.Ftbid.Api.BackgroundServices;
using Ftpb.Ftbid.Infrastructure.Matrikkel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Ftpb.Ftbid.Tests.Unit;

public sealed class AdresseberikelseWorkerTests
{
    private readonly AdresseberikelseOptions _options = new() { Enabled = true, IntervalMinutes = 1 };
    private readonly List<long> _start = [];
    private readonly List<double> _pauser = [];

    private sealed class Klokke : TimeProvider
    {
        public DateTimeOffset Tid { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Tid;
    }

    private async Task Kjor(int pauser, Func<int, CancellationToken, long?> batch, Action<int>? vedPause = null)
    {
        using var stopp = new CancellationTokenSource();
        using var services = new ServiceCollection().AddOptions()
            .Configure<MatrikkelOptions>(o => o.Username = o.Password = "test").BuildServiceProvider();
        var settings = services.GetRequiredService<IOptionsMonitor<AdresseberikelseOptions>>();
        var klokke = new Klokke();
        var worker = new AdresseberikelseWorker(services.GetRequiredService<IServiceScopeFactory>(), settings,
            services.GetRequiredService<IOptionsMonitor<MatrikkelOptions>>(), NullLogger<AdresseberikelseWorker>.Instance);

        settings.CurrentValue.Enabled = _options.Enabled;
        settings.CurrentValue.BatchSize = _options.BatchSize;
        settings.CurrentValue.IntervalMinutes = _options.IntervalMinutes;
        await worker.RunAsync((id, _, token) =>
        {
            _start.Add(id);
            if (_start.Count > 10) stopp.Cancel();
            return Task.FromResult(batch(_start.Count, token));
        }, (tid, token) =>
        {
            _pauser.Add(tid.TotalSeconds);
            klokke.Tid += tid;
            vedPause?.Invoke(_pauser.Count);
            settings.CurrentValue.Enabled = _options.Enabled;
            if (_pauser.Count >= pauser) stopp.Cancel();
            return Task.Delay(0, token);
        }, klokke, stopp.Token);
    }

    [Fact]
    public async Task DeaktivertJobbVenterTilAktivering()
    {
        _options.Enabled = false;
        await Kjor(2, (_, _) => null, _ => _options.Enabled = true);
        Assert.Equal([0L], _start);
        Assert.Equal([5d, 5d], _pauser);
    }

    [Fact]
    public async Task FortsetterFraSisteIdOgStarterPaaNyttEtterIntervallet()
    {
        await Kjor(13, (nr, _) => nr == 1 ? 42 : null);
        Assert.Equal([0L, 42L, 0L], _start);
        Assert.All(_pauser, tid => Assert.Equal(5, tid));
    }

    [Fact]
    public async Task FeilGirNyBatchFraSammeIdEtterTrettiSekunder()
    {
        await Kjor(2, (nr, _) => nr switch { 1 => 7, 2 => throw new TimeoutException(), _ => null });
        Assert.Equal([0L, 7L, 7L], _start);
        Assert.Equal([30d, 5d], _pauser);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1001)]
    public async Task UgyldigBatchstorrelseGirFeilpauseOgKanAvbrytes(int verdi)
    {
        _options.BatchSize = verdi;
        await Kjor(1, (_, _) => null);
        Assert.Empty(_start);
        Assert.Equal([30d], _pauser);
    }
}
