using Microsoft.AspNetCore.Http.Metadata;

namespace Attendance.Api.Auth;

public sealed record BodySizeLimit(long? MaxRequestBodySize) : IRequestSizeLimitMetadata;
