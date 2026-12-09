namespace ACLPlugins.Content.Handlers
{
    /// <summary>内容项级生命周期钩子。注册为 IContentHandler 即对所有类型生效。</summary>
    public interface IContentHandler
    {
        Task ActivatingAsync(ActivatingContentContext context);
        Task ActivatedAsync(ActivatedContentContext context);
        Task InitializingAsync(InitializingContentContext context);
        Task InitializedAsync(InitializingContentContext context);
        Task CreatingAsync(CreateContentContext context);
        Task CreatedAsync(CreateContentContext context);
        Task UpdatingAsync(UpdateContentContext context);
        Task UpdatedAsync(UpdateContentContext context);
        Task ValidatingAsync(ValidateContentContext context);
        Task ValidatedAsync(ValidateContentContext context);
        Task LoadingAsync(LoadContentContext context);
        Task LoadedAsync(LoadContentContext context);
        Task RemovingAsync(RemoveContentContext context);
        Task RemovedAsync(RemoveContentContext context);
    }

    /// <summary>全部空实现，按需重写。</summary>
    public abstract class ContentHandlerBase : IContentHandler
    {
        public virtual Task ActivatingAsync(ActivatingContentContext context) => Task.CompletedTask;
        public virtual Task ActivatedAsync(ActivatedContentContext context) => Task.CompletedTask;
        public virtual Task InitializingAsync(InitializingContentContext context) => Task.CompletedTask;
        public virtual Task InitializedAsync(InitializingContentContext context) => Task.CompletedTask;
        public virtual Task CreatingAsync(CreateContentContext context) => Task.CompletedTask;
        public virtual Task CreatedAsync(CreateContentContext context) => Task.CompletedTask;
        public virtual Task UpdatingAsync(UpdateContentContext context) => Task.CompletedTask;
        public virtual Task UpdatedAsync(UpdateContentContext context) => Task.CompletedTask;
        public virtual Task ValidatingAsync(ValidateContentContext context) => Task.CompletedTask;
        public virtual Task ValidatedAsync(ValidateContentContext context) => Task.CompletedTask;
        public virtual Task LoadingAsync(LoadContentContext context) => Task.CompletedTask;
        public virtual Task LoadedAsync(LoadContentContext context) => Task.CompletedTask;
        public virtual Task RemovingAsync(RemoveContentContext context) => Task.CompletedTask;
        public virtual Task RemovedAsync(RemoveContentContext context) => Task.CompletedTask;
    }

    /// <summary>部件级钩子：只在内容项挂了该部件时被调用，part 参数就是那个部件实例。</summary>
    public interface IContentPartHandler
    {
        Task ActivatingAsync(ActivatingContentContext context, ContentPart part);
        Task ActivatedAsync(ActivatedContentContext context, ContentPart part);
        Task InitializingAsync(InitializingContentContext context, ContentPart part);
        Task InitializedAsync(InitializingContentContext context, ContentPart part);
        Task CreatingAsync(CreateContentContext context, ContentPart part);
        Task CreatedAsync(CreateContentContext context, ContentPart part);
        Task UpdatingAsync(UpdateContentContext context, ContentPart part);
        Task UpdatedAsync(UpdateContentContext context, ContentPart part);
        Task ValidatingAsync(ValidateContentPartContext context, ContentPart part);
        Task LoadingAsync(LoadContentContext context, ContentPart part);
        Task LoadedAsync(LoadContentContext context, ContentPart part);
        Task RemovingAsync(RemoveContentContext context, ContentPart part);
        Task RemovedAsync(RemoveContentContext context, ContentPart part);
    }

    /// <summary>强类型部件钩子：部件不是 TPart 时直接跳过。</summary>
    public abstract class ContentPartHandler<TPart> : IContentPartHandler where TPart : ContentPart, new()
    {
        Task IContentPartHandler.ActivatingAsync(ActivatingContentContext context, ContentPart part) => part is TPart p ? ActivatingAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.ActivatedAsync(ActivatedContentContext context, ContentPart part) => part is TPart p ? ActivatedAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.InitializingAsync(InitializingContentContext context, ContentPart part) => part is TPart p ? InitializingAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.InitializedAsync(InitializingContentContext context, ContentPart part) => part is TPart p ? InitializedAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.CreatingAsync(CreateContentContext context, ContentPart part) => part is TPart p ? CreatingAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.CreatedAsync(CreateContentContext context, ContentPart part) => part is TPart p ? CreatedAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.UpdatingAsync(UpdateContentContext context, ContentPart part) => part is TPart p ? UpdatingAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.UpdatedAsync(UpdateContentContext context, ContentPart part) => part is TPart p ? UpdatedAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.ValidatingAsync(ValidateContentPartContext context, ContentPart part) => part is TPart p ? ValidatingAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.LoadingAsync(LoadContentContext context, ContentPart part) => part is TPart p ? LoadingAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.LoadedAsync(LoadContentContext context, ContentPart part) => part is TPart p ? LoadedAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.RemovingAsync(RemoveContentContext context, ContentPart part) => part is TPart p ? RemovingAsync(context, p) : Task.CompletedTask;
        Task IContentPartHandler.RemovedAsync(RemoveContentContext context, ContentPart part) => part is TPart p ? RemovedAsync(context, p) : Task.CompletedTask;

        public virtual Task ActivatingAsync(ActivatingContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task ActivatedAsync(ActivatedContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task InitializingAsync(InitializingContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task InitializedAsync(InitializingContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task CreatingAsync(CreateContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task CreatedAsync(CreateContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task UpdatingAsync(UpdateContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task UpdatedAsync(UpdateContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task ValidatingAsync(ValidateContentPartContext context, TPart part) => Task.CompletedTask;
        public virtual Task LoadingAsync(LoadContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task LoadedAsync(LoadContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task RemovingAsync(RemoveContentContext context, TPart part) => Task.CompletedTask;
        public virtual Task RemovedAsync(RemoveContentContext context, TPart part) => Task.CompletedTask;
    }

    /// <summary>字段级钩子。</summary>
    public interface IContentFieldHandler
    {
        Task ActivatingAsync(ContentFieldContext context, ContentField field);
        Task LoadingAsync(ContentFieldContext context, ContentField field);
        Task UpdatingAsync(ContentFieldContext context, ContentField field);
        Task ValidatingAsync(ContentFieldContext context, ContentField field);
    }

    public abstract class ContentFieldHandler<TField> : IContentFieldHandler where TField : ContentField, new()
    {
        Task IContentFieldHandler.ActivatingAsync(ContentFieldContext context, ContentField field) => field is TField f ? ActivatingAsync(context, f) : Task.CompletedTask;
        Task IContentFieldHandler.LoadingAsync(ContentFieldContext context, ContentField field) => field is TField f ? LoadingAsync(context, f) : Task.CompletedTask;
        Task IContentFieldHandler.UpdatingAsync(ContentFieldContext context, ContentField field) => field is TField f ? UpdatingAsync(context, f) : Task.CompletedTask;
        Task IContentFieldHandler.ValidatingAsync(ContentFieldContext context, ContentField field) => field is TField f ? ValidatingAsync(context, f) : Task.CompletedTask;

        public virtual Task ActivatingAsync(ContentFieldContext context, TField field) => Task.CompletedTask;
        public virtual Task LoadingAsync(ContentFieldContext context, TField field) => Task.CompletedTask;
        public virtual Task UpdatingAsync(ContentFieldContext context, TField field) => Task.CompletedTask;
        public virtual Task ValidatingAsync(ContentFieldContext context, TField field) => Task.CompletedTask;
    }
}
