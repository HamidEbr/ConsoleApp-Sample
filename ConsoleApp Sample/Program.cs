بله، در Middleware باید مستقیماً از کلاس ErrorResponse استفاده شود. کد نهایی فایل ExceptionHandlingMiddleware.cs به این صورت است:

ExceptionHandlingMiddleware.cs

csharp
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

            var errorResponse = new ErrorResponse
            {
                Type = type,
                Message = statusCode == 500
                    ? "Internal Server Error"
                    : ex.Message,
                TraceId = context.TraceIdentifier
            };

            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json";

            await context.Response.WriteAsync(
                JsonSerializer.Serialize(errorResponse));
        }
    }
}
سه فایل دیگر:

ErrorResponse.cs: همان کلاس ارسالی خودت، بدون تغییر.

BusinessException.cs: ارث‌بری از Exception و دریافت message.

ExternalServiceException.cs: ارث‌بری از Exception و دریافت message.

در Program.cs هم حتماً Middleware ثبت شود:


csharp
app.UseMiddleware<ExceptionHandlingMiddleware>();
این پیاده‌سازی مطابق خواسته سؤال است و از کلاس ErrorResponse برای ساخت خروجی استاندارد استفاده می‌کند.
