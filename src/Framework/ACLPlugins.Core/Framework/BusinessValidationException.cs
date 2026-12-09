using System;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.Core.Framework
{
    public sealed class BusinessValidationException : ACLPlugins.Abstractions.Routing.AppException
    {
        public IReadOnlyList<string> Errors { get; }

        public BusinessValidationException(IEnumerable<string> errors)
            : this(errors.ToList())
        {
        }

        private BusinessValidationException(List<string> errors)
            : base(string.Join("; ", errors), ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest)
        {
            Errors = errors.ToList();
        }

        public BusinessValidationException(string message)
            : base(message, ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest)
        {
            Errors = new[] { message };
        }
    }
}
