# PostgreSQL Provider for Umbraco


[![Downloads](https://img.shields.io/nuget/dt/Our.Umbraco.PostgreSql?color=cc9900)](https://www.nuget.org/packages/Our.Umbraco.PostgreSql/)
[![NuGet](https://img.shields.io/nuget/vpre/Our.Umbraco.PostgreSql?color=0273B3)](https://www.nuget.org/packages/Our.Umbraco.PostgreSql)
[![GitHub license](https://img.shields.io/github/license/idseefeld/PostgreSqlForUmbraco?color=8AB803)](../LICENSE)


```
ATTENTION: This is a community driven project and is not officially supported by Umbraco HQ.

All Umbraco Unit and Integration test are passing successfully.

I did my best to implement a PostgreSQL provider for Umbraco, but there might be some edge 
cases that I haven't covered yet. If you find any issues or have suggestions for 
improvements, please don't hesitate to reach out.

```


## Install PostgreSQL Database
1. Download and install PostgreSQL (version 18 or later) from the [official website](https://www.postgresql.org/download/) or especially for [Windows](https://www.postgresql.org/download/windows/).
1. Create a new database for Umbraco using the PostgreSQL command line or a GUI tool like pgAdmin. Follow my [tutorial video](https://youtu.be/6ruTSbTdzSk).
1. Start debugging this solution [F5]
1. The installer sets "SSL Mode" to `Require` when you trust the server certificate, and to `Prefer` otherwise. But you can change this later on in the connection string in `appsettings.json` or other locations for secure settings file. Read details: https://www.npgsql.org/doc/security.html?tabs=tabid-1 When you install PostgreSQL with the default settings on Windows no SSL connection is configured and you _**must**_ not trust the server certificate. _So you leave the checkbox unchecked_.
  An excerpt from the Npgsql documentation about SSL Mode is shown below:
    ```
    /// <summary>
    /// Specifies how to manage SSL.
    /// </summary>
    public enum SslMode
    {
        /// <summary>
        /// SSL is disabled. If the server requires SSL, the connection will fail.
        /// </summary>
        Disable,
        /// <summary>
        /// Prefer non-SSL connections if the server allows them, but allow SSL connections.
        /// </summary>
        Allow,
        /// <summary>
        /// Prefer SSL connections if the server allows them, but allow connections without SSL.
        /// </summary>
        Prefer,
        /// <summary>
        /// Fail the connection if the server doesn't support SSL.
        /// </summary>
        Require,
        /// <summary>
        /// Fail the connection if the server doesn't support SSL. Also verifies server certificate.
        /// </summary>
        VerifyCA,
        /// <summary>
        /// Fail the connection if the server doesn't support SSL. Also verifies server certificate with host's name.
        /// </summary>
        VerifyFull
    }
    ```
    When you get the following error message in the install dialog, try to uncheck the "Trust Server Certificate" checkbox and try again. If you still get the error, check your connection string in `appsettings.json` or other locations for secure settings file. You can also try to change the SSL Mode to `Allow` or `Prefer`.
    ```
    The server could not validate the database connection. Details: Could not connect to the database.
    ```
    When your PostgreSQL server is configured with SSL, you will find a log information message indicating that the connection to the PostgreSQL server succeeded with SSL enabled: _Connection to PostgreSQL server succeeded with SSL enabled._

5. When you have prepared your PostgreSQL database, install the `Our.Umbraco.PostgreSql` package from NuGet and select _PostgreSQL_ in the database step. 

## Documentation and Issue Tracker

You can find more details in the [Documentation](https://github.com/idseefeld/PostgreSqlForUmbraco/wiki).
If you find any issues or want to ask for features, please use the [IssueTracker](https://github.com/idseefeld/PostgreSqlForUmbraco/issues)



### Comments and contributions are very welcome!
