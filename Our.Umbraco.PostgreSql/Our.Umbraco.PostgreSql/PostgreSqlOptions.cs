using System;
using System.Collections.Generic;
using System.Text;
using Umbraco.Cms.Core.Configuration.Models;

namespace Our.Umbraco.PostgreSql
{
    [UmbracoOptions(Constants.Configuration)]
    public class PostgreSqlOptions
    {
        [Obsolete("Has no effect: identifiers are always quoted. Scheduled for removal in the next major version.")]
        public bool EscapeTableColumAliasNames { get; set; } = false;
    }
}
