در این پروژه، یک سرویس پردازش داده به صورت Minimal API با .NET 10 پیاده‌سازی شده که هدف آن مدیریت درخواست‌های همزمان و افزایش مقیاس‌پذیری است. پیاده‌سازی فعلی از cache و queue استفاده می‌کند اما برخی مشکلات در نحوه مدیریت وضعیت، صف‌بندی درخواست‌ها و استفاده از cache وجود دارد که باعث می‌شود سیستم با افزایش ناگهانی بار، رفتار غیرقابل پیش‌بینی یا ناکارآمدی از خود نشان دهد. لازم است چالش‌های مربوط به Stateless بودن سرویس، مدیریت صحیح cache، queue و load balancing با تحلیل دقیق ساختار فعلی و اصلاح آن‌ها برطرف شود.
چالش‌های اصلی
 چالش مقیاس‌پذیری و مدیریت وضعیت در سرویس‌های مبتنی بر Queue و Cache
 در این پروژه یک Minimal API با .NET 10 پیاده‌سازی شده که داده‌های ارسالی را در یک صف قرار داده و سپس عملیات پردازش را روی آن‌ها انجام می‌دهد. سرویس از cache و queue برای مدیریت درخواست‌ها استفاده می‌کند. اما پیاده‌سازی فعلی دارای مشکلاتی است که باعث می‌شود سیستم در شرایط افزایش بار یا مقیاس‌پذیری دچار مشکل شود:

مدیریت وضعیت صف و cache به صورت کاملاً ایمن انجام نمی‌شود و ممکن است در شرایط همزمانی، داده‌ها دوباره پردازش یا از دست بروند.
سرویس stateless نیست و اگر چند instance اجرا شود، رفتار صحیحی از خود نشان نمی‌دهد (وابستگی به وضعیت حافظه محلی دارد).
استفاده از cache و queue به‌درستی برای مقیاس‌پذیری و load balancing پیاده‌سازی نشده است.
هدف
کد را طوری اصلاح کنید که:

سرویس به صورت stateless قابل اجرا باشد و در صورت اجرای چند instance، رفتار صحیحی داشته باشد.
مدیریت cache و queue به صورت thread-safe و مقیاس‌پذیر انجام شود.
امکان load balancing بین چند instance فراهم باشد.
راهنمایی (Hint)
به نحوه مدیریت وضعیت در سرویس‌های stateless توجه کنید و راهکاری برای هماهنگی بین چند instance ارائه دهید.
بررسی کنید که آیا استفاده از queue و cache به صورت محلی مناسب است یا باید راهکار دیگری انتخاب شود.
به thread-safety صف و cache و احتمال race condition در شرایط بار زیاد توجه کنید.
بررسی کنید که چگونه می‌توان load balancing را بین چند instance فراهم کرد و وضعیت queue و cache را به اشتراک گذاشت.
اصلاحات باید به گونه‌ای باشد که سرویس با افزایش کاربران یا درخواست‌ها همچنان عملکرد صحیح و مقیاس‌پذیر داشته باشد.

  //
  using Microsoft.Extensions.Caching.Memory;
using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMemoryCache();
var app = builder.Build();

ConcurrentQueue<string> processingQueue = new();

app.MapPost("/enqueue", (string data, IMemoryCache cache) =>
{
    if (!cache.TryGetValue(data, out _))
    {
        processingQueue.Enqueue(data);
        cache.Set(data, true, TimeSpan.FromMinutes(10));
    }
    return Results.Ok("Enqueued");
});

app.MapGet("/process", () =>
{
    if (processingQueue.TryDequeue(out var item))
    {
        Task.Delay(100).Wait();
        return Results.Ok($"Processed: {item}");
    }
    return Results.Ok("Queue Empty");
});

app.Run();
  
