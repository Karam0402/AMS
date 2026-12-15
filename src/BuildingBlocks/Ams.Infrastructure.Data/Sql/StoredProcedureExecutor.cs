using System.Data;
using System.Diagnostics;
using Ams.SharedKernel.Context;
using Ams.SharedKernel.Logging;
using Ams.SharedKernel.Results;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace Ams.Infrastructure.Data.Sql;

/// <summary>A stored procedure call. Only procedure names are accepted: AMS never executes SQL text from callers.</summary>
public sealed record SpCommand(string ProcedureName, object? Parameters = null)
{
    /// <summary>Overrides the default command timeout, in seconds.</summary>
    public int? TimeoutSeconds { get; init; }

    /// <summary>
    /// True for system procedures that run before a tenant is known (for example tenant lookup at login).
    /// They run on their own short-lived connection without tenant context and without the injected parameters.
    /// </summary>
    public bool SystemScope { get; init; }

    /// <summary>
    /// Runs the procedure on its own connection bound to this tenant instead of the caller's, with the caller's user
    /// and correlation id. Only for platform-operator work (provisioning a new tenant, reading a tenant's counts);
    /// the endpoint must already have checked System.Tenants.Manage.
    /// </summary>
    public int? ActAsTenantId { get; init; }
}

/// <summary>
/// The only way application code talks to SQL Server. Every call is parameterised, tenant-scoped,
/// translated into business errors on failure, and recorded in Logging.DbExecutionLog.
/// Tenant-scoped procedures receive @TenantId, @UserId and @CorrelationId automatically.
/// </summary>
public interface IStoredProcedureExecutor
{
    Task<T?> QuerySingleOrDefaultAsync<T>(SpCommand command, CancellationToken cancellationToken);

    Task<IReadOnlyList<T>> QueryAsync<T>(SpCommand command, CancellationToken cancellationToken);

    Task<TResult> QueryMultipleAsync<TResult>(SpCommand command, Func<SqlMapper.GridReader, Task<TResult>> read, CancellationToken cancellationToken);

    Task<int> ExecuteAsync(SpCommand command, CancellationToken cancellationToken);
}

public sealed class StoredProcedureExecutor(
    IDbSession session,
    ISqlConnectionFactory connectionFactory,
    IRequestContext requestContext,
    IExecutionLogSink logSink,
    IOptions<DatabaseOptions> options,
    IApiCallInfo? apiCallInfo = null) : IStoredProcedureExecutor
{
    public Task<T?> QuerySingleOrDefaultAsync<T>(SpCommand command, CancellationToken cancellationToken) =>
        RunAsync(command, cancellationToken, (connection, definition) => connection.QuerySingleOrDefaultAsync<T>(definition), _ => null);

    public Task<IReadOnlyList<T>> QueryAsync<T>(SpCommand command, CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<T>>(
            command,
            cancellationToken,
            async (connection, definition) => (await connection.QueryAsync<T>(definition).ConfigureAwait(false)).AsList(),
            result => result.Count);

    public Task<TResult> QueryMultipleAsync<TResult>(SpCommand command, Func<SqlMapper.GridReader, Task<TResult>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        return RunAsync(
            command,
            cancellationToken,
            async (connection, definition) =>
            {
                await using var grid = await connection.QueryMultipleAsync(definition).ConfigureAwait(false);
                return await read(grid).ConfigureAwait(false);
            },
            _ => null);
    }

    public Task<int> ExecuteAsync(SpCommand command, CancellationToken cancellationToken) =>
        RunAsync(command, cancellationToken, (connection, definition) => connection.ExecuteAsync(definition), rows => rows);

    private async Task<T> RunAsync<T>(
        SpCommand command,
        CancellationToken cancellationToken,
        Func<SqlConnection, CommandDefinition, Task<T>> execute,
        Func<T, int?> rowsAffected)
    {
        ArgumentNullException.ThrowIfNull(command);
        ValidateProcedureName(command.ProcedureName);

        var parameters = new DynamicParameters(command.Parameters);
        if (!command.SystemScope)
        {
            // Injected last so request data can never override them.
            parameters.Add("TenantId", command.ActAsTenantId ?? requestContext.TenantId, DbType.Int32);
            parameters.Add("UserId", requestContext.UserId, DbType.Int64);
            parameters.Add("CorrelationId", requestContext.CorrelationId, DbType.AnsiString, size: 64);
        }

        var startedAt = DateTime.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        SqlConnection? ownedConnection = null;
        try
        {
            SqlConnection connection;
            SqlTransaction? transaction = null;
            if (command.SystemScope)
            {
                ownedConnection = await connectionFactory.OpenSystemConnectionAsync(cancellationToken).ConfigureAwait(false);
                connection = ownedConnection;
            }
            else if (command.ActAsTenantId is int actAs)
            {
                ownedConnection = await connectionFactory.OpenTenantConnectionAsync(new ActingContext(actAs, requestContext), cancellationToken).ConfigureAwait(false);
                connection = ownedConnection;
            }
            else
            {
                connection = await session.GetConnectionAsync(cancellationToken).ConfigureAwait(false);
                transaction = session.Transaction;
            }

            var definition = new CommandDefinition(
                command.ProcedureName,
                parameters,
                transaction,
                command.TimeoutSeconds ?? options.Value.CommandTimeoutSeconds,
                CommandType.StoredProcedure,
                cancellationToken: cancellationToken);

            var result = await execute(connection, definition).ConfigureAwait(false);
            Log(command, startedAt, stopwatch, rowsAffected(result), null);
            return result;
        }
        catch (SqlException ex)
        {
            Log(command, startedAt, stopwatch, null, ex);
            var error = SqlErrorTranslator.Translate(ex.Number, ex.Message);
            if (error is not null)
            {
                throw new AmsException(error, ex);
            }

            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log(command, startedAt, stopwatch, null, ex);
            throw;
        }
        finally
        {
            if (ownedConnection is not null)
            {
                await ownedConnection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private void Log(SpCommand command, DateTime startedAt, Stopwatch stopwatch, int? rows, Exception? exception)
    {
        stopwatch.Stop();
        logSink.Write(new DbExecutionLogEntry
        {
            TenantId = requestContext.TenantId,
            UserId = requestContext.UserId,
            CorrelationId = requestContext.CorrelationId,
            ProcedureName = command.ProcedureName,
            OperationId = Guid.NewGuid(),
            ApiIdentifier = apiCallInfo?.ApiIdentifier,
            Module = apiCallInfo?.Module,
            StartedAt = startedAt,
            EndedAt = startedAt.AddTicks(stopwatch.Elapsed.Ticks),
            DurationMs = (int)stopwatch.ElapsedMilliseconds,
            RowsAffected = rows,
            IsSuccess = exception is null,
            SqlErrorNumber = (exception as SqlException)?.Number,
            ErrorMessage = exception?.Message,
        });
    }

    private static void ValidateProcedureName(string name)
    {
        // Schema-qualified identifier only, e.g. Asset.usp_Asset_Save. Rejects anything that looks like SQL text.
        var parts = name.Split('.');
        if (parts.Length != 2 || parts.Any(p => p.Length == 0 || p.Length > 128 || !p.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')))
        {
            throw new ArgumentException($"'{name}' is not a valid schema-qualified stored procedure name.", nameof(name));
        }
    }

    /// <summary>The caller's identity with another tenant, for <see cref="SpCommand.ActAsTenantId"/>.</summary>
    private sealed class ActingContext(int tenantId, IRequestContext caller) : IRequestContext
    {
        public string CorrelationId => caller.CorrelationId;

        public int? TenantId => tenantId;

        public long? UserId => caller.UserId;

        public string? UserName => caller.UserName;

        public string? ClientIp => caller.ClientIp;
    }
}
