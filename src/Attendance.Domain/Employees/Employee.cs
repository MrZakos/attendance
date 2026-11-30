using Attendance.Domain.Identity;

namespace Attendance.Domain.Employees;

public sealed class Employee
{
    public Employee(EmployeeId id, TenantId tenantId, string personnelNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(personnelNumber);

        Id = id;
        TenantId = tenantId;
        PersonnelNumber = personnelNumber;
        Status = EmployeeStatus.Active;
    }

    public EmployeeId Id { get; }

    public TenantId TenantId { get; }

    public string PersonnelNumber { get; }

    public EmployeeStatus Status { get; private set; }

    public bool CanClock => Status == EmployeeStatus.Active;

    public void Deactivate() => Status = EmployeeStatus.Inactive;
}
