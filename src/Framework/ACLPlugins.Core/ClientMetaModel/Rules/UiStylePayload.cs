namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 条件样式载荷：CssClass / 内联 style / 控件宽度等。
    /// </summary>
    public class UiStylePayload
    {
        public string? CssClass { get; set; }

        public string? InlineStyle { get; set; }

        public string? MaxWidth { get; set; }

        public UiStylePayload Clone()
        {
            return new UiStylePayload
            {
                CssClass = CssClass,
                InlineStyle = InlineStyle,
                MaxWidth = MaxWidth
            };
        }
    }
}
