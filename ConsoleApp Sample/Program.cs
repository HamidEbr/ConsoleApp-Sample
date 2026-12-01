بریم سراغ نسخهٔ کامل SQL Server + Redis برای ‎.NET 10. در این نسخه، جدول Jobs در SQL Server هم صف پایدار است و هم محل ثبت نتیجه. Redis نتیجهٔ نهایی را کش می‌کند. هر نمونهٔ API می‌تواند کار را ثبت کند یا نتیجه‌اش را بخواند و Workerها از صف مشترک کار می‌گیرند.
۱. جواب کامل
- POST /enqueue بدنهٔ JSON و یک UUID در هدر Idempotency-Key می‌گیرد. بعد از ثبت کار، 202 Accepted و آدرس پیگیری را برمی‌گرداند.
- درخواست مجدد با همان کلید و همان داده همان آدرس پیگیری را می‌گیرد. همان کلید با دادهٔ متفاوت، 409 Conflict می‌گیرد.
- GET /jobs/{id} وضعیت pending یا completed را برمی‌گرداند و برای شناسهٔ ناشناخته 404 می‌دهد. Worker خودش کارها را پردازش می‌کند، بنابراین مسیر /process حذف شده است.
- مهلت ده‌دقیقه‌ای برای کش نتیجه است. هویت هر کار را کلید درخواست تعیین می‌کند. دو کار مستقل می‌توانند متن یکسان و کلیدهای متفاوت داشته باشند.
ساخت پروژه
dotnet new web -n QueueDemo -f net10.0
Set-Location QueueDemo
dotnet add package Microsoft.Data.SqlClient --version 6.1.8
dotnet add package Microsoft.Extensions.Caching.StackExchangeRedis --version 10.0.0
فایل schema.sql
IF DB_ID(N'QueueDemo') IS NULL
    CREATE DATABASE QueueDemo;
GO

USE QueueDemo;
GO

IF OBJECT_ID(N'dbo.Jobs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Jobs (
        Id         uniqueidentifier NOT NULL CONSTRAINT PK_Jobs PRIMARY KEY,
        Payload    nvarchar(max) NOT NULL,
        CreatedAt  datetime2(7) NOT NULL
                   CONSTRAINT DF_Jobs_CreatedAt DEFAULT SYSUTCDATETIME(),
        Result     nvarchar(max) NULL
    );

    CREATE INDEX IX_Jobs_Pending
        ON dbo.Jobs (CreatedAt, Id)
        INCLUDE (Result)
        WHERE Result IS NULL;
END;
GO
فایل Program.cs
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var sqlConnectionString = builder.Configuration.GetConnectionString("SqlServer")
    ?? throw new InvalidOperationException("Set ConnectionStrings:SqlServer.");

var redisConnectionString = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("Set ConnectionStrings:Redis.");

builder.Services.AddSingleton(new JobStore(sqlConnectionString));
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = redisConnectionString;
    options.InstanceName = "queue-demo:";
});
builder.Services.AddHostedService<JobWorker>();

var app = builder.Build();

app.MapPost("/enqueue", async (
    EnqueueRequest request,
    HttpContext context,
    JobStore jobs,
    CancellationToken ct) =>
{
    var keys = context.Request.Headers["Idempotency-Key"];
    if (keys.Count != 1 || !Guid.TryParse(keys[0], out var id) || id == Guid.Empty)
        return Results.BadRequest(new { error = "Provide a UUID in Idempotency-Key." });

    if (string.IsNullOrWhiteSpace(request.Data) || request.Data.Length > 4096)
        return Results.BadRequest(new { error = "Data must have 1–4096 characters." });

    if (!await jobs.TryAcceptAsync(id, request.Data, ct))
        return Results.Conflict(new { error = "Key already used for different data." });

    return Results.Accepted($"/jobs/{id}", new { id });
});

app.MapGet("/jobs/{id:guid}", async (
    Guid id,
    JobStore jobs,
    IDistributedCache cache,
    ILoggerFactory loggerFactory,
    CancellationToken ct) =>
{
    var key = $"job-result:v1:{id:N}";
    var logger = loggerFactory.CreateLogger("JobResultCache");

    try
    {
        var cached = await cache.GetStringAsync(key, ct);
        if (cached is not null)
            return Results.Ok(new { id, status = "completed", result = cached });
    }
    catch (Exception ex) when (ex is RedisException or TimeoutException)
    {
        logger.LogDebug(ex, "Cache read failed for {JobId}", id);
    }

    var job = await jobs.FindAsync(id, ct);
    if (job is null)
        return Results.NotFound();

    if (job.Result is null)
        return Results.Ok(new { id, status = "pending" });

    try
    {
        await cache.SetStringAsync(key, job.Result, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)
        }, ct);
    }
    catch (Exception ex) when (ex is RedisException or TimeoutException)
    {
        logger.LogDebug(ex, "Cache write failed for {JobId}", id);
    }

    return Results.Ok(new { id, status = "completed", result = job.Result });
});

app.Run();

record EnqueueRequest(string? Data);
record JobState(string? Result);

sealed class JobStore(string connectionString)
{
    public async Task<bool> TryAcceptAsync(Guid id, string payload, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        await using var insert = new SqlCommand("""
            INSERT INTO dbo.Jobs (Id, Payload)
            VALUES (@id, @payload);
            """, connection);

        insert.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;
        insert.Parameters.Add("@payload", SqlDbType.NVarChar, -1).Value = payload;

        try
        {
            await insert.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            await using var read = new SqlCommand("""
                SELECT Payload
                FROM dbo.Jobs
                WHERE Id = @id;
                """, connection);

            read.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;
            var stored = (string?)await read.ExecuteScalarAsync(ct);

            return string.Equals(stored, payload, StringComparison.Ordinal);
        }
    }

    public async Task<JobState?> FindAsync(Guid id, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        await using var read = new SqlCommand("""
            SELECT Result
            FROM dbo.Jobs
            WHERE Id = @id;
            """, connection);

        read.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;

        var value = await read.ExecuteScalarAsync(ct);
        return value is null ? null : new JobState(value as string);
    }

    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        await using var transaction = (SqlTransaction)
            await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);

        await using var claim = new SqlCommand("""
            SELECT TOP (1) Id, Payload
            FROM dbo.Jobs WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE Result IS NULL
            ORDER BY CreatedAt, Id;
            """, connection, transaction);

        Guid id;
        string payload;

        await using (var reader = await claim.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct))
                return false;

            id = reader.GetGuid(0);
            payload = reader.GetString(1);
        }

        // Simulate the short, side-effect-free processing step.
        await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        var result = $"Processed: {payload}";

        await using var complete = new SqlCommand("""
            UPDATE dbo.Jobs
            SET Result = @result
            WHERE Id = @id;
            """, connection, transaction);

        complete.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = id;
        complete.Parameters.Add("@result", SqlDbType.NVarChar, -1).Value = result;

        await complete.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);

        return true;
    }
}

sealed class JobWorker(JobStore jobs, ILogger<JobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await jobs.ProcessNextAsync(stoppingToken))
                    await Task.Delay(TimeSpan.FromMilliseconds(250), stoppingToken);
            }
            catch (SqlException ex)
            {
                logger.LogWarning(ex, "SQL operation failed. Retrying.");
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }
    }
}
اجرای SQL Server، Redis و دو نمونهٔ API
این دستورات PowerShell برای محیط محلی‌اند. بعد از اینکه SQL Server آمادهٔ اتصال شد، schema.sql را اجرا کن. راهنمای اجرای کانتینر SQL Server
$devPassword = 'QueueDemo_Local2026!'

docker run -d --name queue-sql `
    -e ACCEPT_EULA=Y -e MSSQL_PID=Developer `
    -e "MSSQL_SA_PASSWORD=$devPassword" `
    -p 127.0.0.1:1433:1433 -v queue-sql-data:/var/opt/mssql `
    mcr.microsoft.com/mssql/server:2022-latest

docker run -d --name queue-redis -p 127.0.0.1:6379:6379 redis:7

Get-Content -Raw .\schema.sql |
    docker exec -i queue-sql /opt/mssql-tools18/bin/sqlcmd `
    -S localhost -U sa -P $devPassword -C -b
در دو ترمینال، از پوشهٔ پروژه این دستورات را اجرا کن. برای فرایند دوم، پورت را 5002 بگذار. sa و TrustServerCertificate=True برای همین اجرای محلی در نظر گرفته شده‌اند.
$env:ConnectionStrings__SqlServer = 'Server=127.0.0.1,1433;Database=QueueDemo;User ID=sa;Password=QueueDemo_Local2026!;Encrypt=True;TrustServerCertificate=True'
$env:ConnectionStrings__Redis = '127.0.0.1:6379,abortConnect=false,connectTimeout=1000,asyncTimeout=1000'

dotnet run --no-launch-profile --urls http://127.0.0.1:5001
Load Balancing با Nginx
اگر Nginx روی همان میزبان اجرا می‌شود، تنظیم زیر را داخل بلوک http بگذار. سقف نرخ ورودی نمونه است و باید بر اساس ظرفیت پردازش تنظیم شود. مستندات Load Balancing در Nginx، مستندات محدودسازی نرخ
limit_req_zone $server_name zone=enqueue_rate:1m rate=10r/s;

upstream queue_api {
    least_conn;
    server 127.0.0.1:5001;
    server 127.0.0.1:5002;
}

server {
    listen 8080;
    server_name localhost;
    client_max_body_size 32k;

    location = /enqueue {
        limit_req zone=enqueue_rate burst=20 nodelay;
        limit_req_status 429;
        proxy_pass http://queue_api;
    }

    location / {
        proxy_pass http://queue_api;
    }
}
