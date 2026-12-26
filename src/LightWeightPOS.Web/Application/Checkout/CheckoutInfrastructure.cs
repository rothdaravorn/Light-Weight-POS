using System.Data;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Infrastructure.Data;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LightWeightPOS.Application.Checkout;

/// <summary>
/// Small abstraction over database transactions so checkout logic can be tested with a
/// no-op coordinator while production still uses a serializable SQL Server transaction.
/// </summary>
public interface ITransactionCoordinator
{
    Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default);
}

public sealed class SqlServerTransactionCoordinator : ITransactionCoordinator
{
    private readonly ApplicationDbContext _db;

    public SqlServerTransactionCoordinator(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken = default)
    {
        // Serializable prevents two terminals from both reading the same stock row and overselling it.
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var result = await operation();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}

public interface IReceiptNumberGenerator
{
    Task<string> NextAsync(DateTime utcNow, string receiptPrefix, CancellationToken cancellationToken = default);
}

/// <summary>Uses a SQL Server sequence so receipt numbers stay unique under concurrent checkouts.</summary>
public sealed class SqlReceiptNumberGenerator : IReceiptNumberGenerator
{
    private readonly ApplicationDbContext _db;
    private readonly StoreOptions _storeOptions;

    public SqlReceiptNumberGenerator(ApplicationDbContext db, IOptions<StoreOptions> storeOptions)
    {
        _db = db;
        _storeOptions = storeOptions.Value;
    }

    public async Task<string> NextAsync(DateTime utcNow, string receiptPrefix, CancellationToken cancellationToken = default)
    {
        // Sequence names cannot be parameterized, so the SQL text is assembled from a code constant only.
        const string sequenceSql = "SELECT NEXT VALUE FOR dbo.[ReceiptNumberSequence] AS [Value]";
        var sequenceValue = await _db.Database
            .SqlQueryRaw<long>(sequenceSql)
            .SingleAsync(cancellationToken);

        var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
        var localDate = TimeZoneHelper.ToLocal(utcNow, timeZone);
        var prefix = Settings.StoreSettingsDefaults.NormalizePrefix(receiptPrefix);
        return $"{prefix}-{localDate:yyyyMMdd}-{sequenceValue:000000}";
    }
}
