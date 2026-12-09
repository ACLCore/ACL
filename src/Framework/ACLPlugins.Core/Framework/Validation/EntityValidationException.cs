using System;
using System.Collections.Generic;

namespace ACLPlugins.Core.Framework.Validation
{
    /// <summary>
    /// 保存期业务校验未通过。携带按字段分组的错误，供接口层返回 400 并让前端定位到具体控件。
    /// </summary>
    public sealed class EntityValidationException : ACLPlugins.Abstractions.Routing.AppException
    {
        public IReadOnlyDictionary<string, List<string>> FieldErrors { get; }

        public EntityValidationException(string message, IReadOnlyDictionary<string, List<string>> fieldErrors)
            : base(message, ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest)
        {
            FieldErrors = fieldErrors ?? new Dictionary<string, List<string>>();
        }
    }
}
