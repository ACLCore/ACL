using System.Globalization;
using ACLPlugins.Content.Metadata;

namespace ACLPlugins.Content.Handlers
{
    public abstract class ContentContextBase
    {
        protected ContentContextBase(ContentItem contentItem)
        {
            ContentItem = contentItem ?? throw new ArgumentNullException(nameof(contentItem));
        }

        public ContentItem ContentItem { get; }
    }

    /// <summary>New() 时：按类型定义把部件焊到新实例上。</summary>
    public class ActivatingContentContext : ContentContextBase
    {
        public ActivatingContentContext(ContentItem contentItem, ContentTypeDefinition? definition) : base(contentItem)
        {
            Definition = definition;
        }

        public string ContentType => ContentItem.ContentType;
        public ContentTypeDefinition? Definition { get; }
    }

    public class ActivatedContentContext : ContentContextBase
    {
        public ActivatedContentContext(ContentItem contentItem) : base(contentItem) { }
    }

    public class InitializingContentContext : ContentContextBase
    {
        public InitializingContentContext(ContentItem contentItem) : base(contentItem) { }
    }

    public class CreateContentContext : ContentContextBase
    {
        public CreateContentContext(ContentItem contentItem) : base(contentItem) { }
    }

    public class UpdateContentContext : ContentContextBase
    {
        public UpdateContentContext(ContentItem contentItem) : base(contentItem) { }
    }

    /// <summary>Get() 时：类型定义后来加的部件在这里补齐。</summary>
    public class LoadContentContext : ContentContextBase
    {
        public LoadContentContext(ContentItem contentItem) : base(contentItem) { }
    }

    public class RemoveContentContext : ContentContextBase
    {
        public RemoveContentContext(ContentItem contentItem) : base(contentItem) { }
    }

    public class ValidateContentContext : ContentContextBase
    {
        public ValidateContentContext(ContentItem contentItem) : base(contentItem) { }

        public ContentValidateResult ContentValidateResult { get; } = new();
    }

    /// <summary>部件级校验上下文：错误最终汇总到内容项。</summary>
    public class ValidateContentPartContext : ValidateContentContext
    {
        public ValidateContentPartContext(ContentItem contentItem, ContentTypePartDefinition typePartDefinition) : base(contentItem)
        {
            ContentTypePartDefinition = typePartDefinition;
        }

        public ContentTypePartDefinition ContentTypePartDefinition { get; }
    }

    /// <summary>字段级上下文：知道自己挂在哪个部件的哪个字段上。</summary>
    public class ContentFieldContext
    {
        public ContentFieldContext(ContentItem contentItem, ContentPart part, ContentPartFieldDefinition fieldDefinition, string partName)
        {
            ContentItem = contentItem;
            Part = part;
            ContentPartFieldDefinition = fieldDefinition;
            PartName = partName;
        }

        public ContentItem ContentItem { get; }
        public ContentPart Part { get; }
        public ContentPartFieldDefinition ContentPartFieldDefinition { get; }
        public string PartName { get; }
        public ContentValidateResult ContentValidateResult { get; } = new();
    }

    public class ContentValidateResult
    {
        private readonly List<ContentValidateError> _errors = new();

        public bool Succeeded => _errors.Count == 0;
        public IReadOnlyList<ContentValidateError> Errors => _errors;

        /// <summary>校验文案连成一条总提示（异常消息与响应 message 共用）。中文用「；」，英文用「; 」。</summary>
        public string Summary => string.Join(ListSeparator(), _errors.Select(failure => failure.Message));

        private static string ListSeparator()
            => string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase)
                ? "；"
                : "; ";

        public void Fail(ContentValidateError error) => _errors.Add(error);

        public void Fail(string message, params string[] memberNames)
            => _errors.Add(new ContentValidateError(message, memberNames));
    }

    public class ContentValidateError
    {
        public ContentValidateError(string message, IEnumerable<string>? memberNames = null)
        {
            Message = message;
            MemberNames = (memberNames ?? Array.Empty<string>()).ToArray();
        }

        public string Message { get; }

        /// <summary>出错字段，形如 "PartName.Property"；空表示整体错误。</summary>
        public string[] MemberNames { get; }
    }

    public sealed class ContentValidationException : ACLPlugins.Abstractions.Routing.AppException
    {
        public ContentValidationException(ContentValidateResult result)
            : base(result.Summary, ACLPlugins.Abstractions.Routing.KnownErrorCodes.InvalidRequest)
        {
            Result = result;
        }

        public ContentValidateResult Result { get; }
    }
}
