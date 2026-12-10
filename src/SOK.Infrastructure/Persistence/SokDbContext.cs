using System.Globalization;
using Microsoft.Data.Sqlite;

namespace SOK.Infrastructure.Persistence;

/// <summary>
/// Contexto de SQLite basado en ADO.NET puro. Abre una conexión por
/// operación, activa las claves foráneas y aplica las migraciones pendientes
/// mediante <c>PRAGMA user_version</c>.
/// </summary>
public sealed class SokDbContext
{
    private const string DdlResourceName = "SOK.Infrastructure.Persistence.SOK_DDL.sql";
    private const int CurrentSchemaVersion = 1;

    /// <summary>
    /// Migraciones incrementales del esquema. La versión 1 es la línea base
    /// del esquema actual; toda migración nueva se agrega al final de la
    /// lista y al DDL.
    /// </summary>
    private static readonly (int Version, string Sql)[] Migrations =
    {
        (1, "PRAGMA user_version = 1;")
    };

    private readonly string _connectionString;

    public SokDbContext(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        DatabasePath = databasePath;

        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            DefaultTimeout = 30
        }.ToString();
    }

    public string DatabasePath { get; }

    public SqliteConnection CreateConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA foreign_keys = ON;
            PRAGMA busy_timeout = 5000;
            """;
        command.ExecuteNonQuery();

        return connection;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = CreateConnection();

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = ReadDdl();
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var version = await GetUserVersionAsync(connection, cancellationToken).ConfigureAwait(false);

        foreach (var (migrationVersion, sql) in Migrations)
        {
            if (migrationVersion <= version)
            {
                continue;
            }

            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Versión del esquema que espera esta compilación. Se expone para las
    /// pruebas y para documentar la línea base.
    /// </summary>
    public static int SchemaVersion => CurrentSchemaVersion;

    private static async Task<int> GetUserVersionAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";

        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    private static string ReadDdl()
    {
        var assembly = typeof(SokDbContext).Assembly;
        using var stream = assembly.GetManifestResourceStream(DdlResourceName)
            ?? throw new InvalidOperationException($"No se encontró el recurso embebido '{DdlResourceName}'.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
