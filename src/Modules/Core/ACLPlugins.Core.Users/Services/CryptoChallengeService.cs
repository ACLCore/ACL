using System;
using System.Security.Cryptography;
using System.Text;
using ACLPlugins.Abstractions.Security;
using Microsoft.Extensions.Configuration;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>
    /// 登录挑战：RSA 保护密码，AES 封装会话。
    /// 挑战下发与密码回传可能落在不同节点，所以 AES 密钥取自各节点共享的签名密钥而非进程内状态，
    /// 随机 IV 写在密文头部，多实例部署无需粘滞会话。
    /// </summary>
    public class CryptoChallengeService
    {
        private const int IvSize = 16;
        private readonly byte[] _aesKey;

        /// <param name="secretKey">与 JWT 同源的共享密钥，多实例部署下各节点必须一致。</param>
        public CryptoChallengeService(string secretKey)
        {
            _aesKey = SHA256.HashData(Encoding.UTF8.GetBytes(secretKey));
        }

        public CryptoChallengeService(IConfiguration configuration)
            : this(JwtAuthDefaults.ResolveSecretKey(configuration))
        {
        }

        public (string PublicKeySpki, string EncryptedSessionId) GenerateChallenge(string userName)
        {
            using var rsa = RSA.Create(2048);
            var publicKeySpkiBase64 = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo());
            var privateKeyPkcs8Base64 = Convert.ToBase64String(rsa.ExportPkcs8PrivateKey());
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var encryptedSessionId = Protect($"{userName}|{timestamp}|{privateKeyPkcs8Base64}");
            return (publicKeySpkiBase64, encryptedSessionId);
        }

        public (bool Success, string PlainPassword, string ErrorMessage) DecryptPassword(
            string encryptedPassword, string encryptedSessionId, string userName)
            => DecryptPassword(encryptedPassword, encryptedSessionId, userName, out _);

        public (bool Success, string PlainPassword, string ErrorMessage) DecryptPassword(
            string encryptedPassword, string encryptedSessionId, string userName, out Exception? detail)
        {
            detail = null;
            if (string.IsNullOrWhiteSpace(encryptedPassword) || string.IsNullOrWhiteSpace(encryptedSessionId))
            {
                return (false, string.Empty, "登录安全凭证缺失，请刷新重试");
            }

            try
            {
                var payload = Unprotect(encryptedSessionId);
                var parts = payload.Split('|', 3);
                if (parts.Length < 3)
                {
                    return (false, string.Empty, "登录会话无效，请刷新重试");
                }

                if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - long.Parse(parts[1])) > 300)
                {
                    return (false, string.Empty, "登录会话已过期，请刷新重试");
                }

                if (!string.Equals(parts[0], userName, StringComparison.OrdinalIgnoreCase))
                {
                    return (false, string.Empty, "登录会话与当前账号不匹配，请重新登录");
                }

                using var rsa = RSA.Create();
                rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(parts[2]), out _);
                var plainPassword = Encoding.UTF8.GetString(
                    rsa.Decrypt(Convert.FromBase64String(encryptedPassword), RSAEncryptionPadding.OaepSHA256));
                return (true, plainPassword, string.Empty);
            }
            catch (Exception ex)
            {
                detail = ex;
                return (false, string.Empty, "安全验证失败，请刷新登录页后重试。");
            }
        }

        private string Protect(string plainText)
        {
            var iv = RandomNumberGenerator.GetBytes(IvSize);
            using var aes = Aes.Create();
            aes.Key = _aesKey;
            aes.IV = iv;
            var plain = Encoding.UTF8.GetBytes(plainText);
            var cipher = aes.CreateEncryptor().TransformFinalBlock(plain, 0, plain.Length);
            var packed = new byte[IvSize + cipher.Length];
            Buffer.BlockCopy(iv, 0, packed, 0, IvSize);
            Buffer.BlockCopy(cipher, 0, packed, IvSize, cipher.Length);
            return Convert.ToBase64String(packed);
        }

        private string Unprotect(string cipherBase64)
        {
            var packed = Convert.FromBase64String(cipherBase64);
            if (packed.Length <= IvSize)
            {
                throw new CryptographicException("会话密文过短");
            }

            var iv = packed.AsSpan(0, IvSize).ToArray();
            var cipher = packed.AsSpan(IvSize).ToArray();
            using var aes = Aes.Create();
            aes.Key = _aesKey;
            aes.IV = iv;
            var plain = aes.CreateDecryptor().TransformFinalBlock(cipher, 0, cipher.Length);
            return Encoding.UTF8.GetString(plain);
        }
    }
}
