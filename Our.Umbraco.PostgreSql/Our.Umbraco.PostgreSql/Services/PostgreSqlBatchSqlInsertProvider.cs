using Umbraco.Cms.Infrastructure.Persistence;

namespace Our.Umbraco.PostgreSql.Services
{
    /// <summary>
    ///     Implements <see cref="IBulkSqlInsertProvider" /> for PostgreSQL with multi-row <c>INSERT</c> statements.
    /// </summary>
    public class PostgreSqlBatchSqlInsertProvider : IBulkSqlInsertProvider
    {
        /// <inheritdoc />
        public string ProviderName => Constants.ProviderName;

        /// <inheritdoc />
        public int BulkInsertRecords<T>(IUmbracoDatabase database, IEnumerable<T> records)
        {
            T[] recordsA = [.. records];
            if (recordsA.Length == 0)
            {
                return 0;
            }

            var inTrans = database.InTransaction;
            if (!inTrans)
            {
                database.BeginTransaction();
            }

            try
            {
                var insertedCount = PostgreSqlBatchInsert.Insert(database, recordsA);

                if (!inTrans)
                {
                    database.CompleteTransaction();
                }

                return insertedCount;
            }
            catch
            {
                if (!inTrans)
                {
                    database.AbortTransaction();
                }

                throw;
            }
        }
    }
}
