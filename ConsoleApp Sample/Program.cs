در این پروژه Console App که با .NET 10 پیاده‌سازی شده، یک ساختار ساده برای مدیریت وظایف (Task) و ثبت رویدادهای مرتبط با آن وجود دارد. برنامه به‌صورت تدریجی مصرف حافظه را افزایش می‌دهد و پس از اجرای طولانی مدت، حافظه آزاد نمی‌شود. علت این رفتار به‌طور مستقیم از روی یک بخش از کد مشخص نیست و نیازمند تحلیل ارتباط بین بخش‌های مختلف (Object Lifetime، Event Subscription، Cache و Static Reference) است. شما باید علت اصلی Memory Leak را شناسایی و اصلاح کنید.

  در این پروژه یک برنامه Console ساده با .NET 10 پیاده‌سازی شده است که در آن وظیفه مدیریت و حذف Taskها و ثبت رویداد تکمیل آن‌ها وجود دارد. با اجرای برنامه و بررسی مصرف حافظه، متوجه خواهید شد که مصرف حافظه به‌صورت تدریجی افزایش می‌یابد و پس از حذف Taskها، حافظه آزاد نمی‌شود. این رفتار به‌طور مستقیم از کد قابل مشاهده نیست و نیازمند تحلیل عمیق‌تر در خصوص مدیریت رویدادها و Cache است.

چالش اصلی
برنامه دچار Memory Leak است و پس از حذف Taskها، حافظه مرتبط با آن‌ها آزاد نمی‌شود. علت این مشکل می‌تواند به یکی از عوامل زیر مرتبط باشد:

مدیریت نادرست رویدادها (Event Subscription)
رفرنس‌های Static و Cache
مدیریت نادرست منابع و Object Lifetime
شما باید با تحلیل کد، علت اصلی Memory Leak را شناسایی و آن را به‌گونه‌ای اصلاح کنید که پس از حذف Taskها و اجرای GC، حافظه به‌درستی آزاد شود.

راهنمایی (Hint)
بررسی کنید که آیا Event Subscriptionها به‌درستی مدیریت و حذف می‌شوند یا خیر.
توجه کنید که رفرنس‌های Static یا Cache ممکن است باعث نگهداری غیرضروری Objectها شوند.
به چرخه عمر Taskها و منابع مرتبط با آن‌ها دقت کنید.
بررسی کنید که آیا پس از حذف Taskها، هنوز رفرنسی به آن‌ها باقی مانده است یا نه.
ساختار پروژه
پروژه به‌صورت Console App و با .NET 10 ایجاد شده است.
هیچ وابستگی خاصی به پکیج‌های NuGet ندارد و فقط از امکانات پایه .NET استفاده شده است.
برای اجرای پروژه کافی است Solution را Build و اجرا کنید.
فایل‌ها
DotnetMemoryLeakConsoleApp.sln
DotnetMemoryLeakConsoleApp/DotnetMemoryLeakConsoleApp.csproj
DotnetMemoryLeakConsoleApp/Program.cs
نحوه اجرا
پروژه را با دستور dotnet build بسازید.
با دستور dotnet run --project DotnetMemoryLeakConsoleApp/DotnetMemoryLeakConsoleApp.csproj اجرا کنید.
رفتار مصرف حافظه را حین اجرا مشاهده کنید.

  //
  using System;
using System.Collections.Generic;
using System.Threading;

namespace DotnetMemoryLeakConsoleApp
{
    public class TaskManager
    {
        public static Dictionary<int, TaskItem> TaskCache = new Dictionary<int, TaskItem>();
        public void AddTask(int id)
        {
            var task = new TaskItem(id);
            TaskCache[id] = task;
            task.OnCompleted += (sender, args) =>
            {
                Console.WriteLine($"Task {id} completed");
            };
        }
        public void RemoveTask(int id)
        {
            if (TaskCache.ContainsKey(id))
                TaskCache.Remove(id);
        }
        public void CompleteTask(int id)
        {
            if (TaskCache.ContainsKey(id))
                TaskCache[id].Complete();
        }
    }

    public class TaskItem
    {
        public int Id { get; }
        public event EventHandler? OnCompleted;
        public TaskItem(int id)
        {
            Id = id;
        }
        public void Complete()
        {
            OnCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    class Program
    {
        static void Main(string[] args)
        {
            var manager = new TaskManager();
            for (int i = 0; i < 10000; i++)
            {
                manager.AddTask(i);
                if (i % 2 == 0)
                    manager.CompleteTask(i);
                manager.RemoveTask(i);
                if (i % 1000 == 0)
                    GC.Collect();
            }
            Console.WriteLine("Finished. Press any key to exit.");
            Console.ReadKey();
        }
    }
}
