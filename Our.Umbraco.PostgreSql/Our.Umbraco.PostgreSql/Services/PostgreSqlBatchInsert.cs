using NPoco;

namespace Our.Umbraco.PostgreSql.Services;

/// <summary>
///     Inserts many rows with multi-row <c>INSERT</c> statements.
/// </summary>
internal static class PostgreSqlBatchInsert
{
    // The wire protocol counts the parameters of a statement in an unsigned 16-bit integer.
    private const int MaxParametersPerStatement = ushort.MaxValue;

    private const int MaxRowsPerStatement = 100;

    // A statement is held in memory as a whole by both the client and the server, so rows with large values are
    // spread over more statements. Counted in characters and bytes of the text and binary values.
    private const int MaxPayloadPerStatement = 4 * 1024 * 1024;

    /// <summary>
    ///     Inserts the rows.
    /// </summary>
    /// <typeparam name="T">The type of the rows.</typeparam>
    /// <param name="database">The database.</param>
    /// <param name="rows">The rows to insert.</param>
    /// <returns>The number of rows that were inserted.</returns>
    public static int Insert<T>(IDatabase database, IEnumerable<T> rows)
    {
        var inserted = 0;
        foreach (List<T> batch in Split(database, rows))
        {
            inserted += database.InsertBatch(batch, CreateOptions(batch));
        }

        return inserted;
    }

    /// <summary>
    ///     Inserts the rows.
    /// </summary>
    /// <typeparam name="T">The type of the rows.</typeparam>
    /// <param name="database">The database.</param>
    /// <param name="rows">The rows to insert.</param>
    /// <param name="cancellationToken">The token to cancel the operation with.</param>
    /// <returns>The number of rows that were inserted.</returns>
    public static async Task<int> InsertAsync<T>(IDatabase database, IEnumerable<T> rows, CancellationToken cancellationToken)
    {
        var inserted = 0;
        foreach (List<T> batch in Split(database, rows))
        {
            inserted += await database.InsertBatchAsync(batch, CreateOptions(batch), cancellationToken).ConfigureAwait(false);
        }

        return inserted;
    }

    private static BatchOptions CreateOptions<T>(List<T> batch) => new() { BatchSize = batch.Count, MultiRowValues = true };

    private static IEnumerable<List<T>> Split<T>(IDatabase database, IEnumerable<T> rows)
    {
        PocoColumn[]? sizedColumns = null;
        var maxRows = MaxRowsPerStatement;
        var batch = new List<T>();
        long payload = 0;

        foreach (T row in rows)
        {
            if (sizedColumns is null)
            {
                PocoData pocoData = database.PocoDataFactory.ForType(row!.GetType());
                sizedColumns = [.. pocoData.Columns.Values.Where(x => x.ResultColumn is false && (x.ColumnType == typeof(string) || x.ColumnType == typeof(byte[])))];
                maxRows = Math.Clamp(MaxParametersPerStatement / Math.Max(1, pocoData.Columns.Count), 1, MaxRowsPerStatement);
            }

            var rowPayload = GetPayload(row!, sizedColumns);
            if (batch.Count > 0 && (batch.Count == maxRows || payload + rowPayload > MaxPayloadPerStatement))
            {
                yield return batch;
                batch = [];
                payload = 0;
            }

            batch.Add(row);
            payload += rowPayload;
        }

        if (batch.Count > 0)
        {
            yield return batch;
        }
    }

    private static long GetPayload(object row, PocoColumn[] sizedColumns)
    {
        long payload = 0;
        foreach (PocoColumn column in sizedColumns)
        {
            payload += column.GetValue(row) switch
            {
                string text => text.Length,
                byte[] bytes => bytes.Length,
                _ => 0,
            };
        }

        return payload;
    }
}
