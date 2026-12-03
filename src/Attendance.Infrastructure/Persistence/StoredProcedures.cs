using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Persistence;

internal static class StoredProcedures
{
    public static async Task<DbCommand> CommandAsync(DbContext context, string procedure, CancellationToken cancellationToken)
    {
        await context.Database.OpenConnectionAsync(cancellationToken);
        var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = procedure;
        command.CommandType = CommandType.StoredProcedure;
        return command;
    }

    public static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
