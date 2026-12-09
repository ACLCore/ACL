namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 视图级计算字段（不参与持久化，随 formData 响应式重算）。
    /// </summary>
    public class UiComputedFieldMeta
    {
        public string Name { get; set; } = string.Empty;

        public string Label { get; set; } = string.Empty;

        public UiValueExpression Expression { get; set; } = new();

        /// <summary>参与求值的实体字段名（Build 时自动填充）。</summary>
        public List<string> DependsOn { get; set; } = new();

        public bool Readonly { get; set; } = true;

        public UiConditionRule? VisibleWhen { get; set; }

        public UiComputedFieldMeta Clone()
        {
            return new UiComputedFieldMeta
            {
                Name = Name,
                Label = Label,
                Expression = Expression.Clone(),
                DependsOn = new List<string>(DependsOn),
                Readonly = Readonly,
                VisibleWhen = VisibleWhen?.Clone()
            };
        }
    }
}
