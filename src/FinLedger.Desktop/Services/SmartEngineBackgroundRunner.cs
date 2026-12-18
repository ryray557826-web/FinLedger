using FinLedger.Application.Services;
using FinLedger.Infrastructure.Persistence;

namespace FinLedger.Desktop.Services;

public sealed class SmartEngineBackgroundRunner : IDisposable
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly System.Threading.Timer _timer;
    private int _running;

    public SmartEngineBackgroundRunner(Func<FinLedgerDbContext> dbFactory, TimeSpan? interval = null)
    {
        _dbFactory = dbFactory;
        var period = interval ?? TimeSpan.FromMinutes(15);
        _timer = new System.Threading.Timer(_ => _ = RunCycleAsync(), null, TimeSpan.FromSeconds(5), period);
    }

    private async Task RunCycleAsync()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            await using var db = _dbFactory();
            var smart = new SmartEngineService(db);
            await smart.EvaluateForDateAsync(DateOnly.FromDateTime(DateTime.Today));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    public void Dispose() => _timer.Dispose();
}
