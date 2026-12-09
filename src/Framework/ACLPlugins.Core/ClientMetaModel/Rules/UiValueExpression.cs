using System.Collections.Generic;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 可在前端对 formData 求值的数值/字段表达式 AST。
    /// Kind：FIELD | CONST | ADD | SUB | MUL | DIV
    /// </summary>
    public class UiValueExpression
    {
        public string? Kind { get; set; }

        public string? Field { get; set; }

        public object? Value { get; set; }

        public List<UiValueExpression>? Args { get; set; }

        public UiValueExpression Clone()
        {
            var clone = new UiValueExpression
            {
                Kind = Kind,
                Field = Field,
                Value = Value
            };

            if (Args != null)
            {
                clone.Args = new List<UiValueExpression>(Args.Count);
                foreach (var arg in Args)
                    clone.Args.Add(arg.Clone());
            }

            return clone;
        }
    }
}
