using System.Globalization;
using Attendance.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Accounts;

internal static class AccountLocks
{
    public static Task TakeCompanyLockAsync(DbContext db, TenantId company, CancellationToken cancellationToken)
    {
        var resource = string.Create(CultureInfo.InvariantCulture, $"company-accounts:{company.Value:N}");
        return db.Database.ExecuteSqlAsync(
            $"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, 'The company account lock was not granted.', 1;
            """,
            cancellationToken);
    }
}
