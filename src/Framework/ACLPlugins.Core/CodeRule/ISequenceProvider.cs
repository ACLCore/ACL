namespace ACLPlugins.Core.CodeRule
{
    /// <summary>
    /// 流水号桶。实现可换（库表 / 内存 / 以后 Redis INCR），调用方不感知。
    /// 同一 (ruleCode, resetKey) 在多节点共库时不得返回重复值。
    /// </summary>
    public interface ISequenceProvider
    {
        /// <summary>
        /// 取出该桶的下一个序号（从 1 起）。
        /// resetKey 为 null/空时按 <see cref="SequenceResetKey.Never"/>（禁止存空串，Oracle 会把 '' 当 NULL）。
        /// </summary>
        int GetNext(string ruleCode, string resetKey);

        /// <summary>
        /// 一次占 <paramref name="count"/> 个连续号，返回区间首值（含）。
        /// 区间为 <c>[first, first + count - 1]</c>。count 必须 ≥ 1。
        /// </summary>
        int GetNextRange(string ruleCode, string resetKey, int count);
    }
}
