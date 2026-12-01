/////////////////////////////////////////////////1. ExceptionHandlingMiddleware.cs
using System.Text.Json;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            int statusCode;
            string type;

            switch (ex)
            {
                case BusinessException:
                    statusCode = 400;
                    type = "Business Error";
                    _logger.LogWarning(ex, ex.Message);
                    break;

                case ExternalServiceException:
                case HttpRequestException:
                    statusCode = 502;
                    type = "External Service Error";
                    _logger.LogError(ex, ex.Message);
                    break;

                default:
                    statusCode = 500;
                    type = "System Error";
                    _logger.LogError(ex, ex.Message);
                    break;
            }

            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json";

            var response = new ErrorResponse
            {
                Type = type,
                Message = statusCode == 500
                    ? "Internal Server Error"
                    : ex.Message,
                TraceId = context.TraceIdentifier
            };

            await context.Response.WriteAsync(
                JsonSerializer.Serialize(response));
        }
    }
}
///////////////////////////////////////////////////////////////////////2. BusinessException.cs
public class BusinessException : Exception
{
    public BusinessException(string message)
        : base(message)
    {
    }
}
///////////////////////////////////////////////////////////////3. ExternalServiceException.cs
public class ExternalServiceException : Exception
{
    public ExternalServiceException(string message)
        : base(message)
    {
    }
}
///////////////////////////////////////////////////////////4. تغییرات Program.cs
var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.MapGet("/business", () =>
{
    throw new BusinessException("Business error occurred");
});

app.MapGet("/system", () =>
{
    throw new NullReferenceException("System error occurred");
});

app.MapGet("/external", () =>
{
    throw new ExternalServiceException("External service error");
});

app.Run();
