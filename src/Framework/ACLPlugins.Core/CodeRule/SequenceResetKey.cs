namespace ACLPlugins.Core.CodeRule
{
    /// <summary>
    /// 流水号 ResetKey：永不重置用非空哨兵。
    /// Oracle 把 '' 当 NULL，空串既不能比较也不能进唯一约束。
    /// </summary>
    public static class SequenceResetKey
    {
        public const string Never = "-";

        public static string Normalize(string? resetKey)
            => string.IsNullOrEmpty(resetKey) ? Never : resetKey;
    }
}
