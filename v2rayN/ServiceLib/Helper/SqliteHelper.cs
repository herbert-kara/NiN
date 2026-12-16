using System.Diagnostics.CodeAnalysis;

namespace ServiceLib.Helper;

public sealed class SQLiteHelper
{
    private static readonly Lazy<SQLiteHelper> _instance = new(() => new());
    public static SQLiteHelper Instance => _instance.Value;
    private readonly string _connstr;
    private SQLiteConnection _db;
    private SQLiteAsyncConnection _dbAsync;
    private readonly string _configDB = "guiNDB.db";

    public SQLiteHelper()
    {
        _connstr = Utils.GetConfigPath(_configDB);
        _db = new SQLiteConnection(_connstr, false);
        _dbAsync = new SQLiteAsyncConnection(_connstr, false);
    }

    /// <summary>Column names of an existing table, via PRAGMA table_info.</summary>
    public HashSet<string> ColumnNames(string table)
    {
        return _db.Query<TableInfoRow>($"PRAGMA table_info({table})")
            .Select(r => r.name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Synchronous; runs at startup before any async work starts.</summary>
    public void Execute(string sql) => _db.Execute(sql);

    public CreateTableResult CreateTable<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>()
    {
        return _db.CreateTable<T>();
    }

    public async Task<int> InsertAllAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(IEnumerable<T> models)
    {
        var count = 0;
        await _dbAsync.RunInTransactionAsync(connection =>
        {
            foreach (var model in models)
            {
                count += connection.Insert(model, typeof(T));
            }
        }).ConfigureAwait(false);
        return count;
    }

    public async Task<int> ReplaceAllAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(IEnumerable<T> models)
    {
        var count = 0;
        await _dbAsync.RunInTransactionAsync(connection =>
        {
            foreach (var model in models)
            {
                count += connection.InsertOrReplace(model, typeof(T));
            }
        }).ConfigureAwait(false);
        return count;
    }

    public async Task<int> InsertAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(T model)
    {
        return await _dbAsync.InsertAsync(model, typeof(T));
    }

    public async Task<int> ReplaceAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(T model)
    {
        return await _dbAsync.InsertOrReplaceAsync(model, typeof(T));
    }

    public async Task<int> UpdateAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(T model)
    {
        return await _dbAsync.UpdateAsync(model, typeof(T));
    }

    public async Task<int> UpdateAllAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(IEnumerable<T> models)
    {
        var count = 0;
        await _dbAsync.RunInTransactionAsync(connection =>
        {
            foreach (var model in models)
            {
                count += connection.Update(model, typeof(T));
            }
        }).ConfigureAwait(false);
        return count;
    }

    public async Task<int> DeleteAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(T model)
    {
        var mapping = await _dbAsync.GetMappingAsync(typeof(T));
        var primaryKey = mapping.PK ?? throw new NotSupportedException($"Cannot delete {mapping.TableName}: it has no PK");
        return await _dbAsync.DeleteAsync(primaryKey.GetValue(model), mapping);
    }

    public async Task<int> DeleteAllAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>()
    {
        return await _dbAsync.DeleteAllAsync<T>();
    }

    public async Task<int> ExecuteAsync(string sql, params object[] args)
    {
        return await _dbAsync.ExecuteAsync(sql, args);
    }

    public async Task<List<T>> QueryAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(string sql, params object[] args) where T : new()
    {
        return await _dbAsync.QueryAsync<T>(sql, args);
    }

    public AsyncTableQuery<T> TableAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>() where T : new()
    {
        return _dbAsync.Table<T>();
    }

    public async Task DisposeDbConnectionAsync()
    {
        await Task.Run(() =>
        {
            try
            {
                _db?.Close();
                _db?.Dispose();
            }
            finally
            {
                _db = null;
            }

            try
            {
                var conn = _dbAsync?.GetConnection();
                conn?.Close();
                conn?.Dispose();
            }
            finally
            {
                _dbAsync = null;
            }
        });
    }
}
