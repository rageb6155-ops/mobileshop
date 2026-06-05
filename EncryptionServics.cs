using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace MobileShopSystem.Services
{
    public class EncryptionService
    {
        private static string _key;
        private static string _issuer;
        private static readonly object _lock = new object();

        static EncryptionService()
        {
            _key = "MobileShop2024!@#$%^&*()_+QrSecureKey32";
            _issuer = "MobileShop";
        }

        public static void Initialize(IConfiguration config)
        {
            lock (_lock)
            {
                var qrConfig = config.GetSection("QrEncryption");

                var customKey = qrConfig["Key"];
                if (!string.IsNullOrEmpty(customKey) && customKey.Length >= 32)
                {
                    _key = customKey;
                }

                var customIssuer = qrConfig["Issuer"];
                if (!string.IsNullOrEmpty(customIssuer))
                {
                    _issuer = customIssuer;
                }
            }
        }

        private static byte[] GetKeyBytes()
        {
            lock (_lock)
            {
                return Encoding.UTF8.GetBytes(_key.PadRight(32).Substring(0, 32));
            }
        }

        private class QrPayload
        {
            public string u { get; set; } = null!;      // username
            public string p { get; set; } = null!;      // password
            public string t { get; set; } = null!;      // qrToken
            public string s { get; set; } = null!;      // scheduleToken (جديد)
            public string iss { get; set; } = null!;
            public string sig { get; set; } = null!;
        }
        // توليد باركود ثابت مع ScheduleToken
        public static string GenerateStaticQRData(string username, string password, string qrToken, string? scheduleToken = null)
        {
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(qrToken))
                return string.Empty;

            var payload = new QrPayload
            {
                u = username,
                p = password,
                t = qrToken,
                s = scheduleToken ?? "",
                iss = _issuer,
                sig = ""
            };

            string json = JsonSerializer.Serialize(payload);
            payload.sig = ComputeHmac(json);
            string finalJson = JsonSerializer.Serialize(payload);
            string encrypted = EncryptAes(finalJson);

            return "MSQR:STATIC:" + encrypted;
        }
        // فك تشفير الباركود والتحقق منه
        public static (bool success, string username, string password, string qrToken, string scheduleToken, string error) DecryptStaticQRData(string encryptedData)
        {
            try
            {
                if (string.IsNullOrEmpty(encryptedData) || !encryptedData.StartsWith("MSQR:STATIC:"))
                    return (false, null, null, null, null, "بيانات غير صالحة أو باركود قديم");

                string cipherText = encryptedData.Substring("MSQR:STATIC:".Length);
                string decrypted = DecryptAes(cipherText);

                if (string.IsNullOrEmpty(decrypted))
                    return (false, null, null, null, null, "فشل فك التشفير");

                var payload = JsonSerializer.Deserialize<QrPayload>(decrypted);
                if (payload == null)
                    return (false, null, null, null, null, "بيانات تالفة");

                if (payload.iss != _issuer)
                    return (false, null, null, null, null, "مصدر الباركود غير موثوق");

                string originalJsonWithoutSig = JsonSerializer.Serialize(new QrPayload
                {
                    u = payload.u,
                    p = payload.p,
                    t = payload.t,
                    s = payload.s,
                    iss = payload.iss,
                    sig = ""
                });

                string expectedSig = ComputeHmac(originalJsonWithoutSig);
                if (payload.sig != expectedSig)
                    return (false, null, null, null, null, "تم التلاعب بالبيانات");

                return (true, payload.u, payload.p, payload.t, payload.s, null);
            }
            catch (Exception ex)
            {
                return (false, null, null, null, null, $"خطأ: {ex.Message}");
            }
        }
        // توليد رمز ثابت فريد للمستخدم
        public static string GenerateQrToken(string username, string password, string salt = "MobileShopQrSalt2024")
        {
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
                return string.Empty;

            string combined = $"{username}|{password}|{salt}|{_issuer}";
            using (var sha256 = SHA256.Create())
            {
                byte[] hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(combined));
                return Convert.ToBase64String(hashBytes);
            }
        }

        // تشفير AES مع IV عشوائي
        private static string EncryptAes(string plainText)
        {
            if (string.IsNullOrEmpty(plainText)) return string.Empty;
            using (Aes aes = Aes.Create())
            {
                aes.Key = GetKeyBytes();
                aes.GenerateIV();

                using (var encryptor = aes.CreateEncryptor())
                {
                    byte[] plainBytes = Encoding.UTF8.GetBytes(plainText);
                    byte[] cipherBytes = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);

                    byte[] result = new byte[aes.IV.Length + cipherBytes.Length];
                    Buffer.BlockCopy(aes.IV, 0, result, 0, aes.IV.Length);
                    Buffer.BlockCopy(cipherBytes, 0, result, aes.IV.Length, cipherBytes.Length);

                    return Convert.ToBase64String(result);
                }
            }
        }

        // فك التشفير مع استخراج IV
        private static string DecryptAes(string cipherText)
        {
            if (string.IsNullOrEmpty(cipherText)) return string.Empty;

            try
            {
                byte[] fullCipher = Convert.FromBase64String(cipherText);

                using (Aes aes = Aes.Create())
                {
                    aes.Key = GetKeyBytes();

                    byte[] iv = new byte[16];
                    byte[] cipherBytes = new byte[fullCipher.Length - 16];
                    Buffer.BlockCopy(fullCipher, 0, iv, 0, 16);
                    Buffer.BlockCopy(fullCipher, 16, cipherBytes, 0, cipherBytes.Length);

                    aes.IV = iv;

                    using (var decryptor = aes.CreateDecryptor())
                    {
                        byte[] plainBytes = decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
                        return Encoding.UTF8.GetString(plainBytes);
                    }
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        // إنشاء توقيع HMAC
        private static string ComputeHmac(string data)
        {
            using (var hmac = new HMACSHA256(GetKeyBytes()))
            {
                byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
                return Convert.ToBase64String(hash);
            }
        }
    }
}