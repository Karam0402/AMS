using Ams.SharedKernel.Context;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace Ams.Infrastructure.Data.Sql;

public interface ISqlConnectionFactory
{
    /// <summary>
    /// Opens a connection bound to the caller's tenant. TenantId, UserId and CorrelationId are written to
    /// SESSION_CONTEXT as read-only keys, so Row-Level Security filters every query on this connection.
    /// </summary>
    Task<SqlConnection> OpenTenantConnectionAsync(IRequestContext context, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a connection with no tenant. Only system-level procedures (tenant lookup, log writes) may use it;
    /// tenant tables return no rows on it because of Row-Level Security.
    /// </summary>
    Task<SqlConnection> OpenSystemConnectionAsync(CancellationToken cancellationToken);
}

public sealed class SqlConnectionFactory(IOptions<DatabaseOptions> options) : ISqlConnectionFactory
{
    private const string SetContextSql =
        "EXEC sys.sp_set_session_context @key = N'TenantId', @value = @TenantId, @read_only = 1; " +
        "EXEC sys.sp_set_session_context @key = N'UserId', @value = @UserId, @read_only = 1; " +
        "EXEC sys.sp_set_session_context @key = N'CorrelationId', @value = @CorrelationId, @read_only = 1;";

    public async Task<SqlConnection> OpenTenantConnectionAsync(IRequestContext context, CancellationToken cancellationToken)
    {
        if (context.TenantId is not int tenantId)
        {
            throw new InvalidOperationException("A tenant-scoped database call was made without a tenant context.");
        }

        var connection = await OpenSystemConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = SetContextSql;
            command.Parameters.Add(new SqlParameter("@TenantId", System.Data.SqlDbType.Int) { Value = tenantId });
            command.Parameters.Add(new SqlParameter("@UserId", System.Data.SqlDbType.BigInt) { Value = (object?)context.UserId ?? DBNull.Value });
            command.Parameters.Add(new SqlParameter("@CorrelationId", System.Data.SqlDbType.VarChar, 64) { Value = context.CorrelationId });
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<SqlConnection> OpenSystemConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(options.Value.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
