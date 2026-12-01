using Attendance.Application.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Platform;

public sealed record CompanyAdminAdded(UserId Admin, string SignInName, IssuedActivationCode ActivationCode) : PlatformResult;
