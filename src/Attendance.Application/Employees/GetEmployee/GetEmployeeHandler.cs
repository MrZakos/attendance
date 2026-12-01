using Attendance.Application.Messaging;

namespace Attendance.Application.Employees.GetEmployee;

public sealed class GetEmployeeHandler(EmployeeReader reader) : IQueryHandler<GetEmployeeQuery, EmployeeView?>
{
    public Task<EmployeeView?> HandleAsync(GetEmployeeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return reader.FindAsync(query.Company, query.Employee, cancellationToken);
    }
}
