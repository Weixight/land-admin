using LandAdmin.Application.Common.Models;

namespace LandAdmin.Api.Common;

/// <summary>Turns a use case's outcome into an HTTP response, with errors as RFC 9457 problem details.</summary>
internal static class ResultExtensions
{
    public static IResult ToHttp<T>(this Result<T> result) =>
        result.Error is { } e ? e.ToProblem() : Results.Ok(result.Value);

    public static IResult ToHttp<T>(this Result<T> result, Func<T, IResult> onSuccess) =>
        result.Error is { } e ? e.ToProblem() : onSuccess(result.Value!);

    public static IResult ToHttp(this Result result, IResult onSuccess) =>
        result.Error is { } e ? e.ToProblem() : onSuccess;

    public static IResult ToProblem(this Error e) => e.Kind switch
    {
        ErrorKind.Validation when e.Fields is { } fields => Results.ValidationProblem(fields.ToDictionary(f => f.Key, f => f.Value)),
        _ => Results.Problem(statusCode: StatusFor(e.Kind), title: e.Title, detail: e.Detail),
    };

    private static int StatusFor(ErrorKind kind) => kind switch
    {
        ErrorKind.Validation or ErrorKind.BadRequest => StatusCodes.Status400BadRequest,
        ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
        ErrorKind.NotFound => StatusCodes.Status404NotFound,
        ErrorKind.Conflict => StatusCodes.Status409Conflict,
        ErrorKind.Locked => StatusCodes.Status423Locked,
        ErrorKind.TooManyRequests => StatusCodes.Status429TooManyRequests,
        _ => StatusCodes.Status500InternalServerError,
    };
}
