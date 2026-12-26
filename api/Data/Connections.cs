using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;

namespace Bpm.Api.Data;

/// <summary>
/// 每個請求從頭到尾獨占一條資料庫連線，用完還回來給下一個請求。
/// 不用套件內建的連線池：9.0 版在很多人同時進來時會把同一條連線借給兩個人（dotnet/efcore#39253），輕則 500，重則兩個人的寫入混在一起。
/// </summary>
public sealed class Connections(string path, WriteQueue queue) : IDisposable
{
    private const int Idle = 32; // 閒著的最多留這麼多條，尖峰過後多的就關掉
    private readonly ConcurrentBag<SqliteConnection> _idle = [];
    private readonly string _text = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
    private volatile bool _closed;

    private SqliteConnection Rent()
    {
        if (_idle.TryTake(out var ready)) return ready;
        var connection = new SqliteConnection(_text);
        connection.Open();
        return connection;
    }

    private void Return(SqliteConnection connection)
    {
        queue.Release(connection);
        if (_closed || _idle.Count >= Idle) connection.Dispose(); else _idle.Add(connection);
        if (_closed) Dispose(); // 剛好在關閉的同時放進來的，也要關掉
    }

    public void Dispose()
    {
        _closed = true;
        while (_idle.TryTake(out var c)) c.Dispose();
    }

    /// <summary>跟著請求（DI scope）活，結束時歸還。</summary>
    public sealed class Lease(Connections all) : IDisposable
    {
        private SqliteConnection? _mine;
        public SqliteConnection Connection => _mine ??= all.Rent();

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _mine, null) is { } c) all.Return(c);
        }
    }
}
