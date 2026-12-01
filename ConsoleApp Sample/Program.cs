مرحله اول: تعریف مدل Transaction
به‌جای ذخیره اطلاعات خام، اطلاعات رمزگذاری‌شده را نگهداری می‌کنیم.
public class Transaction
{
    public Guid Id { get; set; }

    public string EncryptedData { get; set; }
}


چرا؟

چون دیگر فیلدهایی مثل نام فرستنده، نام گیرنده و مبلغ به‌صورت مستقیم در دیتابیس ذخیره نمی‌شوند.
مرحله دوم: پیاده‌سازی Encryption
using System.Security.Cryptography;
using System.Text;

public class EncryptionService
{
    private readonly byte[] _key;

    public EncryptionService(byte[] key)
    {
        _key = key;
    }

    public string Encrypt(string plainText)
    {
        byte[] nonce = RandomNumberGenerator.GetBytes(12);
        byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);

        byte[] cipherText = new byte[plainBytes.Length];
        byte[] tag = new byte[16];

        using var aes = new AesGcm(_key, 16);

        aes.Encrypt(nonce, plainBytes, cipherText, tag);

        byte[] result = nonce.Concat(tag).Concat(cipherText).ToArray();

        return Convert.ToBase64String(result);
    }

    public string Decrypt(string encryptedText)
    {
        byte[] data = Convert.FromBase64String(encryptedText);

        byte[] nonce = data[..12];
        byte[] tag = data[12..28];
        byte[] cipherText = data[28..];

        byte[] plainBytes = new byte[cipherText.Length];

        using var aes = new AesGcm(_key, 16);

        aes.Decrypt(nonce, cipherText, tag, plainBytes);

        return Encoding.UTF8.GetString(plainBytes);
    }
}


مرحله سوم: پیاده‌سازی Repository
public class TransactionRepository
{
    private readonly List<Transaction> _transactions = new();

    private readonly EncryptionService _encryption;

    public TransactionRepository(EncryptionService encryption)
    {
        _encryption = encryption;
    }

    public void Save(Transaction transaction)
    {
        string json = System.Text.Json.JsonSerializer
            .Serialize(new
            {
                transaction.Sender,
                transaction.Receiver,
                transaction.Amount
            });

        var encrypted = new Transaction
        {
            Id = transaction.Id,
            EncryptedData = _encryption.Encrypt(json)
        };

        _transactions.Add(encrypted);
    }

    public IEnumerable<string> GetAll()
    {
        foreach (var transaction in _transactions)
        {
            yield return _encryption.Decrypt(transaction.EncryptedData);
        }
    }
}


مرحله چهارم: اجرای برنامه
using System;
using System.Collections.Generic;
using System.Linq;

class Program
{
    static void Main()
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);

        var encryption = new EncryptionService(key);

        var repo = new TransactionRepository(encryption);

        var t1 = new
        {
            Id = Guid.NewGuid(),
            Sender = "Ali",
            Receiver = "Sara",
            Amount = 1000m
        };

        repo.Save(new Transaction
        {
            Id = t1.Id,
            Sender = t1.Sender,
            Receiver = t1.Receiver,
            Amount = t1.Amount
        });

        foreach (var data in repo.GetAll())
        {
            Console.WriteLine(data);
        }
    }
}


نکته: برای کامل شدن این نمونه، در کلاس Transaction باید سه property مربوط به Sender، Receiver و Amount را نیز تعریف کنی؛ چون Repository هنگام ذخیره‌سازی به آن‌ها دسترسی دارد. همچنین در پروژه واقعی، کلید باید از یک منبع امن و پایدار دریافت شود، نه اینکه در هر اجرای برنامه دوباره تولید شود.
