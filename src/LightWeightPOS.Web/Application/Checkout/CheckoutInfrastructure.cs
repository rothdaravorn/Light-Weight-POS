using System.Data;
using LightWeightPOS.Application.Common;
using LightWeightPOS.Infrastructure.Data;
using LightWeightPOS.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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
        // NEXT VALUE FOR is not allowed inside a derived table/subquery, which is how EF wraps
        // SqlQueryRaw results (SELECT TOP(2) ... FROM (...)), so execute it as a scalar command on
        // the current connection/transaction instead.
        const string sequenceSql = "SELECT NEXT VALUE FOR dbo.[ReceiptNumberSequence]";
        var connection = _db.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;
        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sequenceSql;
            command.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
            var scalar = await command.ExecuteScalarAsync(cancellationToken);
            var sequenceValue = Convert.ToInt64(scalar);
            var timeZone = TimeZoneHelper.Resolve(_storeOptions.TimeZoneId);
            var localDate = TimeZoneHelper.ToLocal(utcNow, timeZone);
            var prefix = Settings.StoreSettingsDefaults.NormalizePrefix(receiptPrefix);
            return $"{prefix}-{localDate:yyyyMMdd}-{sequenceValue:000000}";
        }
        finally
        {
            if (shouldClose && connection.State == ConnectionState.Open)
            {
                await connection.CloseAsync();
            }
        }
    }
}
