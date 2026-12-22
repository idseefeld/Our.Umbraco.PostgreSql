namespace Our.Umbraco.PostgreSql.Extensions;

internal static class DateTimeExtensions
{
    /// <summary>
    ///     Gets the value to send for a <c>timestamp with time zone</c> parameter, which only accepts UTC.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <returns>The same instant in UTC; a value of unspecified kind is taken to be UTC already.</returns>
    public static DateTime ToUtcParameterValue(this DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
}
