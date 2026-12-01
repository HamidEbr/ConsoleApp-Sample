using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var app = builder.Build();
app.UseExceptionHandler();

app.MapGet("/business", IResult () =>
    throw new BusinessException("The order is already closed."));

app.MapGet("/system", IResult () =>
    throw new NullReferenceException("Unexpected null value."));

app.MapGet("/external", IResult () =>
    throw new ExternalServiceException(
        "Payment service call failed.",
        new HttpRequestException("Connection failed.")));

app.Run();

sealed class BusinessException(string message) : Exception(message) { }

sealed class ExternalServiceException(string message, Exception inner)
    : Exception(message, inner) { }

sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken ct)
    {
        var traceId = Activity.Current?.Id ?? context.TraceIdentifier;

        var (status, type, title, detail) = exception switch
        {
            BusinessException ex => (409, "business", "Business conflict", ex.Message),
            ExternalServiceException => (502, "external", "Upstream failure",
                "The external service could not complete the request."),
            _ => (500, "system", "Internal server error",
                "An unexpected error occurred.")
        };

        if (exception is BusinessException)
            logger.LogWarning("Business conflict. TraceId: {TraceId}", traceId);
        else
            logger.LogError(exception, "{ErrorType} failure. TraceId: {TraceId}",
                type, traceId);

        await Results.Problem(
            statusCode: status,
            type: $"urn:problem:{type}",
            title: title,
            detail: detail,
            extensions: new Dictionary<string, object?> { ["traceId"] = traceId }
        ).ExecuteAsync(context);

        return true;
    }
}
