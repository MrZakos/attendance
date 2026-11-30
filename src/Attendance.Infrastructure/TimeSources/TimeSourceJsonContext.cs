using System.Text.Json.Serialization;

namespace Attendance.Infrastructure.TimeSources;

[JsonSerializable(typeof(TimeNowResponse))]
[JsonSerializable(typeof(TimeFooResponse))]
internal sealed partial class TimeSourceJsonContext : JsonSerializerContext;
