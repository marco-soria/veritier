using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace VeriTier.Adapters.Persistence;

/// <summary>
/// Writes a refused statement, instead of EF Core: its own lines have the address of the server or the text of the exception, and there are
/// up to three for one failure. An outage gets no line here, because the Api writes one for the request.
/// </summary>
internal sealed partial class FailureInterceptor(ILogger<FailureInterceptor> logger) : IDbConnectionInterceptor, IDbCommandInterceptor
{
    public void ConnectionFailed(DbConnection connection, ConnectionErrorEventData eventData) =>
        eventData.Exception.Data[DatabaseOutage.WhileConnecting] = true;

    public Task ConnectionFailedAsync(
        DbConnection connection, ConnectionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        ConnectionFailed(connection, eventData);
        return Task.CompletedTask;
    }

    public void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        if (DatabaseOutage.Find(eventData.Exception) is null)
        {
            // Its values are parameters, so they are not in the text.
            LogRefused(logger, (eventData.Exception as DbException)?.SqlState ?? eventData.Exception.GetType().Name, command.CommandText);
        }
    }

    public Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        CommandFailed(command, eventData);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed executing DbCommand ({Reason}): {CommandText}")]
    private static partial void LogRefused(ILogger logger, string reason, string commandText);
}
