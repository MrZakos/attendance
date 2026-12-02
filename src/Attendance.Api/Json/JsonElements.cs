using System.Text.Json;

namespace Attendance.Api.Json;

public static class JsonElements
{
    public static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
