using ACLPlugins.Content;
using ACLPlugins.Content.Handlers;
using ACLPlugins.Content.Metadata;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Core.Content.Handlers
{
    /// <summary>
    /// 把内容项级事件分发到各部件 / 字段的处理器。New 与 Get 时按类型定义补齐缺失的部件和字段：
    /// 类型定义后来加的部件，旧内容项读出来就自动有了。
    /// </summary>
    public sealed class ContentPartHandlerCoordinator : ContentHandlerBase
    {
        private readonly IContentDefinitionManager _definitions;
        private readonly ContentTypeActivators _activators;
        private readonly ContentHandlerResolver _resolver;
        private readonly ILogger<ContentPartHandlerCoordinator> _logger;

        public ContentPartHandlerCoordinator(
            IContentDefinitionManager definitions,
            ContentTypeActivators activators,
            ContentHandlerResolver resolver,
            ILogger<ContentPartHandlerCoordinator> logger)
        {
            _definitions = definitions;
            _activators = activators;
            _resolver = resolver;
            _logger = logger;
        }

        public override Task ActivatingAsync(ActivatingContentContext context)
            => InvokeAsync(context.ContentItem,
                (h, part) => h.ActivatingAsync(context, part),
                (h, ctx, field) => h.ActivatingAsync(ctx, field),
                createIfMissing: true);

        public override Task ActivatedAsync(ActivatedContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.ActivatedAsync(context, part), null);

        public override Task InitializingAsync(InitializingContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.InitializingAsync(context, part), null);

        public override Task InitializedAsync(InitializingContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.InitializedAsync(context, part), null);

        public override Task CreatingAsync(CreateContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.CreatingAsync(context, part), null);

        public override Task CreatedAsync(CreateContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.CreatedAsync(context, part), null);

        public override Task UpdatingAsync(UpdateContentContext context)
            => InvokeAsync(context.ContentItem,
                (h, part) => h.UpdatingAsync(context, part),
                (h, ctx, field) => h.UpdatingAsync(ctx, field));

        public override Task UpdatedAsync(UpdateContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.UpdatedAsync(context, part), null);

        public override Task LoadingAsync(LoadContentContext context)
            => InvokeAsync(context.ContentItem,
                (h, part) => h.LoadingAsync(context, part),
                (h, ctx, field) => h.LoadingAsync(ctx, field),
                createIfMissing: true);

        public override Task LoadedAsync(LoadContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.LoadedAsync(context, part), null);

        public override Task RemovingAsync(RemoveContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.RemovingAsync(context, part), null);

        public override Task RemovedAsync(RemoveContentContext context)
            => InvokeAsync(context.ContentItem, (h, part) => h.RemovedAsync(context, part), null);

        public override async Task ValidatingAsync(ValidateContentContext context)
        {
            var type = await _definitions.GetTypeDefinitionAsync(context.ContentItem.ContentType);
            if (type == null) return;

            foreach (var typePart in type.Parts)
            {
                var partName = typePart.PartDefinition.Name;
                if (context.ContentItem.Get(_activators.GetPartType(partName), typePart.Name) is not ContentPart part)
                    continue;

                var partContext = new ValidateContentPartContext(context.ContentItem, typePart);
                foreach (var handler in _resolver.GetPartHandlers(partName))
                    await SafeInvokeAsync(() => handler.ValidatingAsync(partContext, part), handler);

                foreach (var error in partContext.ContentValidateResult.Errors)
                    context.ContentValidateResult.Fail(error);

                foreach (var fieldDef in typePart.PartDefinition.Fields)
                {
                    var fieldTypeName = fieldDef.FieldDefinition.Name;
                    if (part.Get(_activators.GetFieldType(fieldTypeName), fieldDef.Name) is not ContentField field)
                        continue;

                    var fieldContext = new ContentFieldContext(context.ContentItem, part, fieldDef, typePart.Name);
                    foreach (var handler in _resolver.GetFieldHandlers(fieldTypeName))
                        await SafeInvokeAsync(() => handler.ValidatingAsync(fieldContext, field), handler);

                    foreach (var error in fieldContext.ContentValidateResult.Errors)
                        context.ContentValidateResult.Fail(error);
                }
            }
        }

        private async Task InvokeAsync(
            ContentItem contentItem,
            Func<IContentPartHandler, ContentPart, Task> partAction,
            Func<IContentFieldHandler, ContentFieldContext, ContentField, Task>? fieldAction,
            bool createIfMissing = false)
        {
            var type = await _definitions.GetTypeDefinitionAsync(contentItem.ContentType);
            if (type == null) return;

            foreach (var typePart in type.Parts)
            {
                var partName = typePart.PartDefinition.Name;
                var partType = _activators.GetPartType(partName);

                var part = createIfMissing
                    ? contentItem.GetOrCreate(partType, typePart.Name) as ContentPart
                    : contentItem.Get(partType, typePart.Name) as ContentPart;
                if (part == null) continue;

                foreach (var handler in _resolver.GetPartHandlers(partName))
                    await SafeInvokeAsync(() => partAction(handler, part), handler);

                foreach (var fieldDef in typePart.PartDefinition.Fields)
                {
                    var fieldTypeName = fieldDef.FieldDefinition.Name;
                    var fieldType = _activators.GetFieldType(fieldTypeName);

                    var field = createIfMissing
                        ? part.GetOrCreate(fieldType, fieldDef.Name) as ContentField
                        : part.Get(fieldType, fieldDef.Name) as ContentField;
                    if (field == null || fieldAction == null) continue;

                    var fieldContext = new ContentFieldContext(contentItem, part, fieldDef, typePart.Name);
                    foreach (var handler in _resolver.GetFieldHandlers(fieldTypeName))
                        await SafeInvokeAsync(() => fieldAction(handler, fieldContext, field), handler);
                }
            }
        }

        private async Task SafeInvokeAsync(Func<Task> action, object handler)
        {
            try
            {
                await action();
            }
            catch (ContentValidationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "内容处理器 {Handler} 执行失败", handler.GetType().FullName);
                throw;
            }
        }
    }
}
