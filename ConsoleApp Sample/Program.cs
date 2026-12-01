در این پروژه شما باید یک سیستم ذخیره‌سازی تراکنش پیاده‌سازی کنید که بتواند داده‌های حساس را به‌گونه‌ای مدیریت کند که حتی با دسترسی مستقیم به دیتابیس نیز اطلاعات تراکنش‌ها (مانند نام ارسال‌کننده، دریافت‌کننده و مبلغ) قابل مشاهده نباشد و فقط از طریق اپلیکیشن و کلید صحیح بازیابی شود. رعایت اصول Masking، Encryption و Data Minimization الزامی است.

چالش اصلی
پیاده‌سازی رمزگذاری داده‌های تراکنش به‌گونه‌ای که حتی افراد با دسترسی سطح بالا به دیتابیس نیز نتوانند اطلاعات را مشاهده کنند.
رعایت حداقل‌سازی داده (Data Minimization)؛ یعنی فقط اطلاعات ضروری تراکنش ذخیره شود و داده‌های غیرضروری حذف یا Mask شوند.
نحوه اجرا
پروژه به صورت Console App با .NET 10 طراحی شده است.
برای اجرای پروژه کافی است دستور زیر را در دایرکتوری پروژه اجرا کنید:
dotnet run --project DotnetPrivacyTransaction

مستندات اولیه
پروژه فاقد وابستگی به پکیج‌های جانبی است و فقط از پکیج‌های پایه‌ای .NET استفاده شده است.
اگر نیاز به رمزگذاری دارید می‌توانید از کلاس‌های Aes و System.Security.Cryptography استفاده کنید.
ساختار پروژه به صورت ساده و قابل فهم است و می‌توانید به راحتی بخش‌های مختلف را تغییر دهید.
راهنمایی (Hint)
برای پیاده‌سازی صحیح privacy باید قبل از ذخیره‌سازی تراکنش، داده‌های حساس را رمزگذاری کنید.
دقت کنید که اطلاعات غیرضروری یا حساس که برای عملکرد سیستم لازم نیست، نباید ذخیره شود یا باید Mask شود.
کلید رمزگذاری باید به صورت امن و خارج از دسترس افراد غیرمجاز نگهداری شود.
برای تست، می‌توانید کلید را به صورت ثابت در کد قرار دهید اما در محیط واقعی باید مدیریت امن کلید را در نظر بگیرید.

  using System;
using System.Collections.Generic;

namespace DotnetPrivacyTransaction
{
    public class Transaction
    {
        public Guid Id { get; set; }
        public string Sender { get; set; }
        public string Receiver { get; set; }
        public decimal Amount { get; set; }
        public string Description { get; set; }
    }

    public class TransactionRepository
    {
        private readonly List<Transaction> _transactions = new List<Transaction>();

        public void Save(Transaction transaction)
        {
            _transactions.Add(transaction);
        }

        public IEnumerable<Transaction> GetAll()
        {
            return _transactions;
        }
    }

    public class Program
    {
        public static void Main(string[] args)
        {
            var repo = new TransactionRepository();
            var t1 = new Transaction
            {
                Id = Guid.NewGuid(),
                Sender = "Ali",
                Receiver = "Sara",
                Amount = 1000,
                Description = "Payment for services"
            };
            repo.Save(t1);
            var t2 = new Transaction
            {
                Id = Guid.NewGuid(),
                Sender = "Nima",
                Receiver = "Reza",
                Amount = 500,
                Description = "Refund"
            };
            repo.Save(t2);
            foreach (var t in repo.GetAll())
            {
                Console.WriteLine($"Sender: {t.Sender}, Receiver: {t.Receiver}, Amount: {t.Amount}, Desc: {t.Description}");
            }
        }
    }
}
