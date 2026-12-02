using System.Text;
using Attendance.Application.Idempotency;

namespace Attendance.Api;

public static class StoredAnswers
{
    private const string JsonContent = "application/json";
    private const string ProblemContent = "application/problem+json";

    public static IResult Write(IdempotencyResponse answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        return TypedResults.Text(
            answer.Body,
            answer.StatusCode < StatusCodes.Status300MultipleChoices ? JsonContent : ProblemContent,
            Encoding.UTF8,
            answer.StatusCode);
    }
}
