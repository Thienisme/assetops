using Microsoft.AspNetCore.Http.HttpResults;

namespace AssetOps.Api.Features;

public static class Problems
{
    public static ProblemHttpResult Conflict(string code, string detail) => TypedResults.Problem(
        detail,
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["code"] = code });

    // Khóa của errors là tên trường trong request, để form hiện lỗi đúng chỗ.
    public static ValidationProblem Invalid(IReadOnlyDictionary<string, string> errors) => TypedResults.ValidationProblem(
        errors.ToDictionary(e => e.Key, e => new[] { e.Value }),
        detail: string.Join(" ", errors.Values),
        extensions: new Dictionary<string, object?> { ["code"] = "VALIDATION_FAILED" });

    public static ValidationProblem Invalid(string field, string message) =>
        Invalid(new Dictionary<string, string> { [field] = message });
}
