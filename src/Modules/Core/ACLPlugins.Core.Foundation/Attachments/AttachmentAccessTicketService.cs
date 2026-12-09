using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace ACLPlugins.Core.Foundation.Attachments
{
    public sealed record AttachmentAccessTicketPayload(
        long AttachmentId,
        bool Inline,
        string IssuedBy);

    public interface IAttachmentAccessTicketService
    {
        string Issue(long attachmentId, bool inline, string issuedBy, TimeSpan ttl);
        bool TryVerify(string ticket, out AttachmentAccessTicketPayload? payload);
    }

    /// <summary>
    /// 基于 ASP.NET Core ITimeLimitedDataProtector 的限时签名访问票据。
    /// 多节点集群通过 Redis 共享 DataProtection 密钥，天然跨节点互通且无硬编码密钥。
    /// </summary>
    public sealed class AttachmentAccessTicketService : IAttachmentAccessTicketService
    {
        public const int DefaultTtlSeconds = 300;
        public const int MaxTtlSeconds = 86400;
        private const string Purpose = "ACL.Attachment.AccessTicket.v1";

        private readonly ITimeLimitedDataProtector _protector;

        public AttachmentAccessTicketService(IDataProtectionProvider? dataProtection = null)
        {
            var provider = dataProtection ?? DataProtectionProvider.Create("ACL.Attachment.AccessTicket.Fallback");
            _protector = provider.CreateProtector(Purpose).ToTimeLimitedDataProtector();
        }

        public string Issue(long attachmentId, bool inline, string issuedBy, TimeSpan ttl)
        {
            var clampedSeconds = Math.Clamp((int)Math.Ceiling(ttl.TotalSeconds), 1, MaxTtlSeconds);
            var payload = new AttachmentAccessTicketPayload(attachmentId, inline, issuedBy ?? string.Empty);
            var json = JsonSerializer.Serialize(payload);
            return _protector.Protect(json, TimeSpan.FromSeconds(clampedSeconds));
        }

        public bool TryVerify(string ticket, out AttachmentAccessTicketPayload? payload)
        {
            payload = null;
            if (string.IsNullOrWhiteSpace(ticket))
                return false;

            try
            {
                var json = _protector.Unprotect(ticket, out _);
                payload = JsonSerializer.Deserialize<AttachmentAccessTicketPayload>(json);
                return payload != null && payload.AttachmentId != 0;
            }
            catch (CryptographicException)
            {
                return false;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}
