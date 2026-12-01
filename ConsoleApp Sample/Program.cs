راستی از ErrorResponse هم استفاده نکرده

مرضیه این پروژه چنتا فایل جدا داره که من واست با کامنت اسماشون رو نوشتم
تو صورت سوال خواسته با میدلور حل بشه خودشم یه فایل به همین اسم قرار داده ولی راه حل تو میدلور نیست اسم فایل رو تغییر داده به GlobalExceptionHandler
ولی باید این باشه ExceptionHandlingMiddleware
بگو این رو تغییر بده 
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

در ضمن فایل های BusinessException و ExternalServiceException رو هم هیچ تغییری نداده خالیه
بگو یه پیاده سازی حداقلی داشته باشه
