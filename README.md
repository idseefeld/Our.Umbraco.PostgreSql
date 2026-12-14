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
1. Download and install PostgreSQL (version 18 or later, **this is a breaking change**) from the [official website](https://www.postgresql.org/download/) or especially for [Windows](https://www.postgresql.org/download/windows/).
1. Create a new database for Umbraco using the PostgreSQL command line or a GUI tool like pgAdmin. Follow my [tutorial video](https://youtu.be/6ruTSbTdzSk).
1. Start debugging this solution [F5]
1. PostgreSQL has another philosophy for SSL connections than SQL Server. The default SSL Mode is `Prefer` which means that the connection will try to use SSL if the server supports it, but will fall back to a non-SSL connection if it doesn't. If you want to enforce SSL connections, you can set the SSL Mode to `Require`, `VerifyCA`, or `VerifyFull`. But you need to configur PostgreSQL server to support SSL connections. You can find more information about SSL Mode in the [Npgsql documentation](https://www.npgsql.org/doc/connection-string-parameters.html#ssl-mode).

1. Currently _Integrated Authentication_ is not supported. You need to create a PostgreSQL user with a password and use that user to connect to the database. You can find more information about creating users in the [PostgreSQL documentation](https://www.postgresql.org/docs/current/user-manag.html). This requires a non trivial setup of the PostgreSQL server and is not recommended for production environments. If you want to use _Integrated Authentication_, you first have to configure your PostgreSQL server to support it. Than it might be just another connection string parameter to enable it.
1. When you have prepared your PostgreSQL database, install the `Our.Umbraco.PostgreSql` package from NuGet and select _PostgreSQL_ in the database step. 

## Breaking Changes

When you have used the PostgreSQL provider for Umbraco before, please note that there are some breaking changes in the new version. The most important change is that the minimum required PostgreSQL version is now 18. If you are using an older version, you will need to upgrade your PostgreSQL server to use the new provider.

## Documentation and Issue Tracker

You can find more details in the [Documentation](https://github.com/idseefeld/PostgreSqlForUmbraco/wiki).
If you find any issues or want to ask for features, please use the [IssueTracker](https://github.com/idseefeld/PostgreSqlForUmbraco/issues)



### Comments and contributions are very welcome!
