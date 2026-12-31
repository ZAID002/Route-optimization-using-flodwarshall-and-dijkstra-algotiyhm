using Microsoft.Data.SqlClient;

namespace PakistanRouteOptimization.Core.DataAccess;

/// <summary>
/// Manages MS SQL Server connections for the PakistanDistribution database.
/// Supports configurable server/database (defaulting to local .\SQLEXPRESS01) and temp test DBs.
/// </summary>
public sealed class DatabaseContext
{
    public const string DefaultServerName = @".\SQLEXPRESS01";
    public const string DefaultDatabaseName = "PakistanDistribution";

    public string ServerName { get; }
    public string DatabaseName { get; }
    public string DatabasePath => $@"{ServerName} \ {DatabaseName}";
    public string ConnectionString { get; }
    public string MasterConnectionString { get; }

    public DatabaseContext()
        : this(DefaultServerName, DefaultDatabaseName)
    {
    }

    /// <summary>
    /// Accepts either a full SQL Server connection string, a database name on default server,
    /// or "Server\Instance" / "DatabaseName" via two-arg constructor.
    /// </summary>
    public DatabaseContext(string serverOrConnectionStringOrDbName)
    {
        if (string.IsNullOrWhiteSpace(serverOrConnectionStringOrDbName))
            throw new ArgumentException("Server or database name is required.", nameof(serverOrConnectionStringOrDbName));

        string input = serverOrConnectionStringOrDbName.Trim();
        if (input.Contains("Server=", StringComparison.OrdinalIgnoreCase) ||
            input.Contains("Data Source=", StringComparison.OrdinalIgnoreCase))
        {
            var csb = new SqlConnectionStringBuilder(input);
            ServerName = string.IsNullOrWhiteSpace(csb.DataSource) ? DefaultServerName : csb.DataSource;
            DatabaseName = string.IsNullOrWhiteSpace(csb.InitialCatalog) ? DefaultDatabaseName : csb.InitialCatalog;
            ConnectionString = BuildConnectionString(ServerName, DatabaseName, csb);
            MasterConnectionString = BuildConnectionString(ServerName, "master", csb);
        }
        else
        {
            // Support either a test DB name or legacy path tail by taking clean DB identifier
            string db = input.EndsWith(".db", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(input)
                : input;
            ServerName = DefaultServerName;
            DatabaseName = db;
            ConnectionString = BuildConnectionString(ServerName, DatabaseName);
            MasterConnectionString = BuildConnectionString(ServerName, "master");
        }
    }

    public DatabaseContext(string serverName, string databaseName)
    {
        if (string.IsNullOrWhiteSpace(serverName))
            throw new ArgumentException("Server name is required.", nameof(serverName));
        if (string.IsNullOrWhiteSpace(databaseName))
            throw new ArgumentException("Database name is required.", nameof(databaseName));

        ServerName = serverName.Trim();
        DatabaseName = databaseName.Trim();
        ConnectionString = BuildConnectionString(ServerName, DatabaseName);
        MasterConnectionString = BuildConnectionString(ServerName, "master");
    }

    public SqlConnection CreateOpenConnection(bool enableForeignKeys = true)
    {
        var conn = new SqlConnection(ConnectionString);
        conn.Open();
        return conn;
    }

    public SqlConnection CreateOpenMasterConnection()
    {
        var conn = new SqlConnection(MasterConnectionString);
        conn.Open();
        return conn;
    }

    public bool CanConnect(out string? errorMessage)
    {
        try
        {
            using var conn = CreateOpenMasterConnection();
            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }

    public void DropDatabaseIfExists()
    {
        SqlConnection.ClearAllPools();
        using var conn = CreateOpenMasterConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            IF DB_ID(@db) IS NOT NULL
            BEGIN
                DECLARE @sql NVARCHAR(1000) =
                    N'ALTER DATABASE [' + REPLACE(@db, N']', N']]') + N'] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; ' +
                    N'DROP DATABASE [' + REPLACE(@db, N']', N']]') + N'];';
                EXEC sp_executesql @sql;
            END;
            """;
        cmd.Parameters.AddWithValue("@db", DatabaseName);
        cmd.ExecuteNonQuery();
    }

    private static string BuildConnectionString(string server, string database, SqlConnectionStringBuilder? template = null)
    {
        var builder = template is not null
            ? new SqlConnectionStringBuilder(template.ConnectionString)
            : new SqlConnectionStringBuilder
            {
                IntegratedSecurity = true
            };

        builder.DataSource = server;
        builder.InitialCatalog = database;
        builder.TrustServerCertificate = true;
        builder.Encrypt = SqlConnectionEncryptOption.Optional;
        builder.MultipleActiveResultSets = true;
        return builder.ConnectionString;
    }
}
