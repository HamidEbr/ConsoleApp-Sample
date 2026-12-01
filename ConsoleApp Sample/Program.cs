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

    //==========================================================================
در دو ترمینال، از پوشهٔ پروژه این دستورات را اجرا کن. برای فرایند دوم، پورت را 5002 بگذار. sa و TrustServerCertificate=True برای همین اجرای محلی در نظر گرفته شده‌اند.

  
    $env:ConnectionStrings__SqlServer = 'Server=127.0.0.1,1433;Database=QueueDemo;User ID=sa;Password=QueueDemo_Local2026!;Encrypt=True;TrustServerCertificate=True'
$env:ConnectionStrings__Redis = '127.0.0.1:6379,abortConnect=false,connectTimeout=1000,asyncTimeout=1000'

dotnet run --no-launch-profile --urls http://127.0.0.1:5001

//==================================================================================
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
