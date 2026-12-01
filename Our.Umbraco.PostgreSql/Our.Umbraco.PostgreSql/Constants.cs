namespace Our.Umbraco.PostgreSql
{
    /// <summary>
    ///     Constants related to PostgreSQL.
    /// </summary>
    public static class Constants
    {
        [Obsolete("Identifiers are always quoted. Scheduled for removal in the next major version.")]
        public const bool EscapeTableColumAliasNames = true;

        /// <summary>
        /// Represents the configuration section name for PostgreSQL options.
        /// </summary>
        public const string Configuration = "PostgreSqlOptions";

        /// <summary>
        ///     PostgreSQL provider name.
        /// </summary>
        public const string ProviderName = "Npgsql2";

        /// <summary>
        ///     The standard Npgsql invariant name, accepted as an alias of <see cref="ProviderName" />.
        /// </summary>
        public const string InvariantProviderName = "Npgsql";

        /// <summary>
        ///     PostgreSQL dbprovider name.
        /// </summary>
        public const string DbProvider = "Npgsql2";
        /// <summary>
        /// PostgreSQL name
        /// </summary>
        public const string Name = "PostgreSql";

        /// <summary>
        /// Connect to default db to create new one.
        /// </summary>
        public const string PostgreSqlDefaultDatabase = "postgres";

        /// <summary>
        /// Time zone assumed by the package SQL fixes.
        /// </summary>
        public const string DefaultTimeZone = "W. Europe Standard Time";

        /// <summary>
        /// Default database name for Umbraco.
        /// </summary>
        public const string UmbracoDefaultDatabaseName = "Umbraco";

        /// <summary>
        /// Specifies the default maximum number of retry attempts for test operations.
        /// </summary>
        [Obsolete("Unused. Scheduled for removal in the next major version.")]
        public const int TestRetryMax = 10;

        /// <summary>
        /// Represents the name of the foreign key constraint linking content version culture variations to content in
        /// the database.
        /// </summary>
        /// <remarks>This constant can be used when referencing the specific foreign key constraint in
        /// database operations, migrations, or for consistency across the codebase.</remarks>
        [Obsolete("Long names are shortened deterministically. Scheduled for removal in the next major version.")]
        public const string FkContentVersionCultureVariationAndContent = "FK_umbracoContentVersionCultureVariation_umbracoContent_955834c7";
    }
}
