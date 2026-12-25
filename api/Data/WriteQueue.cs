using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Bpm.Api.Data;

/// <summary>
/// SQLite 一次只能有一個人寫入。搶不到的連線會每 150 毫秒重試一次，人多時大半時間都在空等，還可能等到逾時。
/// 所以寫入在這裡排隊，前一個一寫完就換下一個。只管同一個程式裡的寫入，讀取完全不用等。
/// </summary>
public sealed class WriteQueue : IDbTransactionInterceptor
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DbConnection? _holder;

    public async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection, TransactionStartingEventData e, InterceptionResult<DbTransaction> result, CancellationToken ct = default)
    {
        // 上一筆沒存成功就重試的，還握著自己的號碼牌
        if (Volatile.Read(ref _holder) == connection) return result;
        await _gate.WaitAsync(ct);
        Volatile.Write(ref _holder, connection);
        return result;
    }

    public InterceptionResult<DbTransaction> TransactionStarting(DbConnection connection, TransactionStartingEventData e, InterceptionResult<DbTransaction> result)
    {
        if (Volatile.Read(ref _holder) == connection) return result;
        _gate.Wait();
        Volatile.Write(ref _holder, connection);
        return result;
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData e) => Release(e.Context?.Database.GetDbConnection());
    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData e, CancellationToken ct = default) { TransactionCommitted(transaction, e); return Task.CompletedTask; }
    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData e) => Release(e.Context?.Database.GetDbConnection());
    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData e, CancellationToken ct = default) { TransactionRolledBack(transaction, e); return Task.CompletedTask; }

    /// <summary>交易結束，或請求結束歸還連線時（沒有提交就離開的）叫下一個。不是自己的號碼牌就不動。</summary>
    public void Release(DbConnection? connection)
    {
        if (connection is not null && Interlocked.CompareExchange(ref _holder, null, connection) == connection) _gate.Release();
    }
}
