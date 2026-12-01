برای این سؤال، راه‌حل کامل این است که صف و نتیجهٔ پردازش را در PostgreSQL مشترک نگه داریم، پردازش را به یک BackgroundService بسپاریم و Redis را برای کش کردن نتیجهٔ نهایی استفاده کنیم. هر نمونهٔ API می‌تواند درخواست را بپذیرد یا نتیجه را برگرداند و Workerهای همهٔ نمونه‌ها از یک صف مشترک کار می‌گیرند.
۱. جواب کامل با کد
قرارداد این نسخه سه بخش دارد.
- POST /enqueue داده را به‌صورت JSON می‌گیرد. کلاینت یک Idempotency-Key از نوع UUID می‌فرستد و پاسخ 202 Accepted آدرس پیگیری کار را برمی‌گرداند.
- تکرار همان کلید و همان داده، همان کار را برمی‌گرداند. استفاده از همان کلید با دادهٔ متفاوت، پاسخ 409 Conflict می‌گیرد.
- GET /jobs/{id} وضعیت یا نتیجه را می‌خواند. Worker به‌صورت خودکار پردازش را انجام می‌دهد و جایگزین GET /process می‌شود.
در این نسخه، کلید نمایندهٔ یک درخواست منطقی است. بنابراین دو درخواست عمدی با متن یکسان و کلیدهای متفاوت، دو کار مستقل هستند. این تصمیم، رفتار نمونهٔ اولیه را که متن‌های یکسان را در پنجرهٔ ۱۰ دقیقه‌ای یکی می‌گرفت، تغییر می‌دهد.
ساخت جدول PostgreSQL
فایل schema.sql را روی پایگاه دادهٔ مشترک اجرا کن.
CREATE TABLE jobs (
    id           uuid PRIMARY KEY,
    payload      text NOT NULL,
    created_at   timestamptz NOT NULL DEFAULT now(),
    completed_at timestamptz,
    result       text,
    CHECK ((completed_at IS NULL) = (result IS NULL))
);

CREATE INDEX jobs_pending_idx
    ON jobs (created_at, id)
    WHERE completed_at IS NULL;
فایل Program.cs
پروژه از Npgsql و Microsoft.Extensions.Caching.StackExchangeRedis استفاده می‌کند. یک NpgsqlDataSource برای هر نمونه ثبت می‌شود. خود DataSource برای استفادهٔ همزمان طراحی شده و مدیریت pool اتصال‌ها را انجام می‌دهد. مستندات Npgsql
using Microsoft.Extensions.Caching.Distributed;
using Npgsql;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var postgres = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Set ConnectionStrings:Postgres");

var redis = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("Set ConnectionStrings:Redis");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(postgres));

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = redis;
    options.InstanceName = "queue-demo:";
});

builder.Services.AddHostedService<JobWorker>();

var app = builder.Build();

app.MapPost("/enqueue", async (
    EnqueueRequest request,
    HttpRequest http,
    NpgsqlDataSource db,
    CancellationToken ct) =>
{
    if (!Guid.TryParse(http.Headers["Idempotency-Key"].ToString(), out var id)
        || id == Guid.Empty)
    {
        return Results.BadRequest(new { error = "A UUID Idempotency-Key is required." });
    }

    var data = request.Data;
    if (string.IsNullOrWhiteSpace(data) || data.Length > 10_000)
    {
        return Results.BadRequest(new { error = "Data must have 1–10000 characters." });
    }

    await using var insert = db.CreateCommand("""
        INSERT INTO jobs (id, payload)
        VALUES ($1, $2)
        ON CONFLICT (id) DO NOTHING
        """);

    insert.Parameters.AddWithValue(id);
    insert.Parameters.AddWithValue(data);

    if (await insert.ExecuteNonQueryAsync(ct) == 0)
    {
        await using var existing = db.CreateCommand("""
            SELECT payload FROM jobs WHERE id = $1
            """);

        existing.Parameters.AddWithValue(id);
        var original = (string?)await existing.ExecuteScalarAsync(ct);

        if (!string.Equals(original, data, StringComparison.Ordinal))
        {
            return Results.Conflict(new { error = "Key already used for different data." });
        }
    }

    return Results.Accepted($"/jobs/{id}", new { id });
});

app.MapGet("/jobs/{id:guid}", async (
    Guid id,
    NpgsqlDataSource db,
    IDistributedCache cache,
    ILoggerFactory logs,
    CancellationToken ct) =>
{
    var cacheKey = $"result:{id:N}";
    var logger = logs.CreateLogger("JobResultCache");

    try
    {
        var cached = await cache.GetStringAsync(cacheKey, ct);
        if (cached is not null)
        {
            return Results.Ok(new { id, status = "completed", result = cached });
        }
    }
    catch (Exception ex) when (ex is RedisException or TimeoutException)
    {
        logger.LogDebug(ex, "Cache read failed for job {JobId}", id);
    }

    await using var select = db.CreateCommand("""
        SELECT result FROM jobs WHERE id = $1
        """);

    select.Parameters.AddWithValue(id);
    var value = await select.ExecuteScalarAsync(ct);

    if (value is null)
        return Results.NotFound();

    if (value is DBNull)
        return Results.Ok(new { id, status = "pending" });

    var result = (string)value;

    try
    {
        await cache.SetStringAsync(cacheKey, result,
            new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)
            },
            ct);
    }
    catch (Exception ex) when (ex is RedisException or TimeoutException)
    {
        logger.LogDebug(ex, "Cache write failed for job {JobId}", id);
    }

    return Results.Ok(new { id, status = "completed", result });
});

app.Run();

record EnqueueRequest(string? Data);

sealed class JobWorker(
    NpgsqlDataSource db,
    ILogger<JobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await ProcessOneAsync(stoppingToken))
                    continue;

                await Task.Delay(TimeSpan.FromMilliseconds(250), stoppingToken);
            }
            catch (Exception ex) when (
                !stoppingToken.IsCancellationRequested &&
                ex is (NpgsqlException or TimeoutException))
            {
                logger.LogWarning(ex, "Database operation failed in the job worker");
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }
    }

    private async Task<bool> ProcessOneAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        Guid id;
        string data;

        await using (var claim = new NpgsqlCommand("""
            SELECT id, payload
            FROM jobs
            WHERE completed_at IS NULL
            ORDER BY created_at, id
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """, connection, tx))
        {
            await using var reader = await claim.ExecuteReaderAsync(ct);

            if (!await reader.ReadAsync(ct))
                return false;

            id = reader.GetGuid(0);
            data = reader.GetString(1);
        }

        // شبیه‌سازی پردازش کوتاه و بدون اثر جانبی
        await Task.Delay(100, ct);
        var result = $"Processed: {data}";

        await using var complete = new NpgsqlCommand("""
            UPDATE jobs
            SET result = $1, completed_at = now()
            WHERE id = $2
            """, connection, tx);

        complete.Parameters.AddWithValue(result);
        complete.Parameters.AddWithValue(id);

        await complete.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);

        return true;
    }
}
اجرا با دو نمونه
این دستورها برای PowerShell هستند. schema.sql را در پوشهٔ پروژه قرار بده و پس از آماده شدن PostgreSQL آن را اجرا کن.
dotnet new web -n QueueDemo -f net10.0
Set-Location QueueDemo
dotnet add package Npgsql --version 10.0.0
dotnet add package Microsoft.Extensions.Caching.StackExchangeRedis --version 10.0.0

docker run -d --name queue-pg -p 5432:5432 `
  -e POSTGRES_PASSWORD=devpass -e POSTGRES_DB=jobs postgres:18

docker run -d --name queue-redis -p 6379:6379 redis:8

Get-Content -Raw schema.sql |
  docker exec -i queue-pg psql -v ON_ERROR_STOP=1 -U postgres -d jobs
در دو ترمینال، همین تنظیمات مشترک را بگذار. در ترمینال دوم، پورت را به 5002 تغییر بده.
$env:ConnectionStrings__Postgres = 'Host=localhost;Database=jobs;Username=postgres;Password=devpass'
$env:ConnectionStrings__Redis = 'localhost:6379,abortConnect=false,connectTimeout=1000,asyncTimeout=1000'

dotnet run --no-launch-profile --urls http://localhost:5001
برای بررسی رفتار چند نمونه، روی اولی ثبت کن، همان درخواست را روی دومی تکرار کن و از دومی وضعیت را بخوان. پاسخ دو POST باید همان شناسه را برگرداند. GET ابتدا می‌تواند pending باشد و پس از پردازش completed می‌شود.
$headers = @{ 'Idempotency-Key' = [guid]::NewGuid().ToString() }
$body = '{"data":"hello"}'

$first = Invoke-RestMethod http://localhost:5001/enqueue `
  -Method Post -Headers $headers -ContentType 'application/json' -Body $body

$second = Invoke-RestMethod http://localhost:5002/enqueue `
  -Method Post -Headers $headers -ContentType 'application/json' -Body $body

$first.id -eq $second.id
Invoke-RestMethod "http://localhost:5002/jobs/$($first.id)"
تنظیم Load Balancer
این قطعه داخل بخش http تنظیمات Nginx قرار می‌گیرد. آدرس‌های 127.0.0.1 برای حالتی هستند که Nginx و هر دو نمونه روی یک میزبان اجرا شوند. least_conn درخواست بعدی را به نمونه‌ای می‌دهد که اتصال فعال کمتری دارد. مستندات Nginx
upstream queue_api {
    least_conn;
    server 127.0.0.1:5001;
    server 127.0.0.1:5002;
}

server {
    listen 8080;

    location / {
        proxy_pass http://queue_api;
    }
}
