در این پروژه، یک Minimal API با .NET 10 پیاده‌سازی شده است که باید ساختار مناسبی برای مدیریت خطاها (شامل Business Error، System Error و External Service Error) داشته باشد. هدف اصلی، طراحی Global Exception Handling، پیاده‌سازی Custom Exception، Logging مناسب و تولید Error Response استاندارد است.

چالش‌های اصلی
 طراحی Global Exception Handling و مدیریت انواع خطا در Minimal API 
 در این پروژه یک Minimal API با .NET 10 ایجاد شده که باید ساختار مناسبی برای مدیریت انواع خطاها (Business, System, External Service) داشته باشد. هدف، طراحی و پیاده‌سازی Global Exception Handling، تعریف Custom Exceptionها، Logging صحیح و تولید Error Response استاندارد است.

چالش اصلی
پیاده‌سازی Global Exception Handling به‌گونه‌ای که بتواند انواع خطاهای Business، System و External Service را تشخیص داده و پاسخ مناسب (StatusCode و Body) برگرداند.
تعریف و استفاده از Custom Exceptionها برای Business و External Service Error.
پیاده‌سازی Logging مناسب برای هر نوع Exception.
تولید خروجی استاندارد برای خطاها شامل نوع خطا، پیام و TraceId.
راهنمایی (Hint)
برای مدیریت خطاها در سطح Global، معمولاً از Middleware اختصاصی استفاده می‌شود.
برای هر نوع Exception (Business, System, External)، باید StatusCode و ساختار پاسخ مناسب را در نظر بگیرید.
Custom Exceptionها باید به‌درستی تعریف شده و در مسیرهای مرتبط استفاده شوند.
Logging باید به‌صورت مناسب و با توجه به نوع Exception انجام شود.
برای تولید خروجی استاندارد خطا، می‌توانید یک کلاس مدل مناسب طراحی کنید.

  //Program.cs
  var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/business", () =>
{
    throw new InvalidOperationException("Business error occurred");
});

app.MapGet("/system", () =>
{
    throw new NullReferenceException("System error occurred");
});

app.MapGet("/external", async () =>
{
    throw new HttpRequestException("External service error");
});

app.Run();
//ErrorResponse.cs
public class ErrorResponse
{
    public string Type { get; set; }
    public string Message { get; set; }
    public string TraceId { get; set; }
}

//ExceptionHandlingMiddleware.cs
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    public ExceptionHandlingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        await _next(context);
    }
}
//ExternalServiceException.cs
using System;

public class ExternalServiceException : Exception
{
    public ExternalServiceException(string message) : base(message)
    {
    }
}
