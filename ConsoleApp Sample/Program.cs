//ساخت پروژه
dotnet new web -n QueueDemo -f net10.0
Set-Location QueueDemo
dotnet add package Microsoft.Data.SqlClient --version 6.1.8
dotnet add package Microsoft.Extensions.Caching.StackExchangeRedis --version 10.0.0


//این فایل Program.cs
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
 // فایل schema.sql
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


                                                  //
                                                  
