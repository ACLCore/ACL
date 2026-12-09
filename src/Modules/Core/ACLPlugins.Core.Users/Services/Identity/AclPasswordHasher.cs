using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ACL.SharedEntities;
using Microsoft.AspNetCore.Identity;

namespace ACLPlugins.Core.Users.Services.Identity
{
    /// <summary>
    /// Identity 密码哈希，并兼容历史 <c>{iterations}.{salt}.{hash}</c> 格式（校验成功后由 UserManager 再哈希升级）。
    /// </summary>
    public sealed class AclPasswordHasher : IPasswordHasher<SysUser>
    {
        private readonly PasswordHasher<SysUser> _identity = new();

        public string HashPassword(SysUser user, string password)
        {
            return _identity.HashPassword(user, password);
        }

        public PasswordVerificationResult VerifyHashedPassword(SysUser user, string hashedPassword, string providedPassword)
        {
            if (string.IsNullOrEmpty(hashedPassword) || string.IsNullOrEmpty(providedPassword))
            {
                return PasswordVerificationResult.Failed;
            }

            PasswordVerificationResult identityResult;
            try
            {
                identityResult = _identity.VerifyHashedPassword(user, hashedPassword, providedPassword);
            }
            catch (Exception)
            {
                identityResult = PasswordVerificationResult.Failed;
            }

            if (identityResult != PasswordVerificationResult.Failed)
            {
                return identityResult;
            }

            if (VerifyLegacyFormat(hashedPassword, providedPassword))
            {
                return PasswordVerificationResult.SuccessRehashNeeded;
            }

            // 历史数据曾把明文写进 PasswordHash；校验成功后由 UserManager 升级为 Identity 哈希。
            if (!IsStoredHashFormat(hashedPassword) && PlaintextEquals(hashedPassword, providedPassword))
            {
                return PasswordVerificationResult.SuccessRehashNeeded;
            }

            return PasswordVerificationResult.Failed;
        }

        private static bool IsStoredHashFormat(string value)
        {
            if (value.StartsWith("AQAAAA", StringComparison.Ordinal) && value.Length >= 60)
                return true;

            var parts = value.Split('.');
            return parts.Length == 3
                && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
                && iterations > 0
                && IsBase64(parts[1])
                && IsBase64(parts[2]);
        }

        private static bool IsBase64(string value)
            => !string.IsNullOrEmpty(value)
               && value.Length % 4 == 0
               && Convert.TryFromBase64String(value, new byte[(value.Length * 3) / 4], out var written)
               && written >= 8;

        private static bool PlaintextEquals(string stored, string provided)
        {
            var a = Encoding.UTF8.GetBytes(stored);
            var b = Encoding.UTF8.GetBytes(provided);
            if (a.Length != b.Length) return false;
            return CryptographicOperations.FixedTimeEquals(a, b);
        }

        internal static bool VerifyLegacyFormat(string hashedPassword, string providedPassword)
        {
            var parts = hashedPassword.Split('.', 3);
            if (parts.Length != 3 || !int.TryParse(parts[0], out var iterations) || iterations <= 0)
            {
                return false;
            }

            try
            {
                var salt = Convert.FromBase64String(parts[1]);
                var expected = Convert.FromBase64String(parts[2]);
                var actual = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(
                    providedPassword,
                    salt,
                    iterations,
                    System.Security.Cryptography.HashAlgorithmName.SHA256,
                    expected.Length);
                return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(actual, expected);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 测试与存量调用的静态入口，内部走 Identity hasher。
    /// </summary>
    public static class PasswordHasher
    {
        private static readonly AclPasswordHasher Hasher = new();

        public static string HashPassword(string password)
        {
            return Hasher.HashPassword(new SysUser(), password);
        }

        public static bool VerifyPassword(string password, string? hashedPassword)
        {
            if (string.IsNullOrEmpty(hashedPassword)) return false;
            return Hasher.VerifyHashedPassword(new SysUser(), hashedPassword, password) != PasswordVerificationResult.Failed;
        }
    }
}
