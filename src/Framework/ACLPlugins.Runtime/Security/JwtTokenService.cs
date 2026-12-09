using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Text;
using ACLPlugins.Abstractions.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace ACLPlugins.Runtime.Security
{
    /// <summary>
    /// JWT Token 颁发与验证服务。
    /// 为系统用户提供无状态、高安全性的 Access Token。
    /// </summary>
    public class JwtTokenService : IJwtTokenService
    {
        private readonly string _secretKey;
        private readonly string _issuer;
        private readonly string _audience;
        private readonly int _expiryMinutes;

        public const string DefaultIssuer = JwtAuthDefaults.Issuer;
        public const string DefaultAudience = JwtAuthDefaults.Audience;

        /// <param name="secretKey">HS256 签名密钥，多实例部署下各节点必须一致。</param>
        public JwtTokenService(string secretKey, IConfiguration? configuration = null)
        {
            _secretKey = secretKey;
            _issuer = configuration?["Jwt:Issuer"] ?? JwtAuthDefaults.Issuer;
            _audience = configuration?["Jwt:Audience"] ?? JwtAuthDefaults.Audience;
            _expiryMinutes = int.TryParse(configuration?["Jwt:ExpiryMinutes"], out int exp) ? exp : 1440; // 默认 24 小时
        }

        public JwtTokenService(IConfiguration configuration)
            : this(JwtAuthDefaults.ResolveSecretKey(configuration), configuration)
        {
        }

        /// <summary>
        /// 为指定用户生成 JWT Access Token。
        /// </summary>
        public string GenerateToken(IUser user, IEnumerable<string>? roles = null, string? currentOrgId = null, string? currentEnterpriseId = null, string? nodeCode = null, string? nodeType = null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.UserCode),
                new("UserCode", user.UserCode),
                new("UserName", user.UserName ?? user.UserCode),
                new("IsAdmin", user.IsAdmin ? "true" : "false"),
                new("SecurityStamp", user.SecurityStamp ?? string.Empty),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            var orgId = currentOrgId?.Trim();
            if (!string.IsNullOrWhiteSpace(orgId))
            {
                claims.Add(new Claim(JwtAuthDefaults.OrgIdClaim, orgId));
            }

            var enterpriseId = currentEnterpriseId?.Trim();
            if (!string.IsNullOrWhiteSpace(enterpriseId))
            {
                claims.Add(new Claim(JwtAuthDefaults.EnterpriseIdClaim, enterpriseId));
            }

            var node = nodeCode?.Trim();
            if (!string.IsNullOrWhiteSpace(node))
            {
                claims.Add(new Claim(JwtAuthDefaults.NodeCodeClaim, node));
                var type = nodeType?.Trim();
                if (!string.IsNullOrWhiteSpace(type))
                    claims.Add(new Claim(JwtAuthDefaults.NodeTypeClaim, type));
            }

            if (roles != null)
            {
                foreach (var role in roles)
                {
                    if (!string.IsNullOrEmpty(role))
                        claims.Add(new Claim(ClaimTypes.Role, role));
                }
            }

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secretKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _issuer,
                audience: _audience,
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(_expiryMinutes),
                signingCredentials: credentials);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        /// <summary>
        /// 验证并解析 JWT Token 为 ClaimsPrincipal。
        /// </summary>
        public ClaimsPrincipal? ValidateToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return null;

            var tokenHandler = new JwtSecurityTokenHandler();

            try
            {
                var principal = tokenHandler.ValidateToken(token, new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secretKey)),
                    ValidateIssuer = !string.IsNullOrEmpty(_issuer),
                    ValidIssuer = _issuer,
                    ValidateAudience = !string.IsNullOrEmpty(_audience),
                    ValidAudience = _audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                }, out SecurityToken validatedToken);

                return principal;
            }
            catch (SecurityTokenException)
            {
                return null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
