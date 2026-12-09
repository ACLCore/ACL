using System;
using System.Collections.Generic;
using System.Linq;
using ACL.SharedEntities;
using ACLPlugins.Core.CodeRule;
using ACLPlugins.Data.Dialects;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.CodeRule.Services
{
    /// <summary>
    /// 多节点共库发号：自增 → 没有则插入 → 撞唯一再自增。支持一次占一段连续号。
    /// </summary>
    public class DbSequenceProvider : ISequenceProvider
    {
        private readonly ISqlSugarClient _db;

        public DbSequenceProvider(ISqlSugarClient db)
        {
            _db = db;
        }

        public int GetNext(string ruleCode, string resetKey)
            => GetNextRange(ruleCode, resetKey, 1);

        public int GetNextRange(string ruleCode, string resetKey, int count)
        {
            if (count < 1)
                throw new ArgumentOutOfRangeException(nameof(count), count, "count 必须 ≥ 1");

            resetKey = SequenceResetKey.Normalize(resetKey);

            var end = TryIncrement(ruleCode, resetKey, count);
            if (end.HasValue)
                return end.Value - count + 1;

            try
            {
                _db.Insertable(new SequenceCounter
                {
                    Id = SnowFlakeSingle.Instance.NextId(),
                    RuleCode = ruleCode,
                    ResetKey = resetKey,
                    CurrentValue = count
                }).ExecuteCommand();
                return 1;
            }
            catch (Exception ex) when (SqlUniqueViolation.Matches(ex))
            {
                end = TryIncrement(ruleCode, resetKey, count)
                    ?? throw new InvalidOperationException(
                        $"并发取号失败 RuleCode={ruleCode} ResetKey={resetKey}", ex);
                return end.Value - count + 1;
            }
        }

        private int? TryIncrement(string ruleCode, string resetKey, int count)
        {
            var sql = BuildIncrementSql();
            if (sql.Length > 0)
            {
                var raw = _db.Ado.GetScalar(sql, new List<SugarParameter>
                {
                    new SugarParameter("@ruleCode", ruleCode),
                    new SugarParameter("@resetKey", resetKey),
                    new SugarParameter("@count", count)
                });
                if (raw == null || raw is DBNull)
                    return null;
                var n = Convert.ToInt32(raw);
                return n < 1 ? null : n;
            }

            return IncrementInShortTransaction(ruleCode, resetKey, count);
        }

        private string BuildIncrementSql()
        {
            var dbType = _db.CurrentConnectionConfig.DbType;
            var info = _db.EntityMaintenance.GetEntityInfo<SequenceCounter>();
            var dialect = SqlDialectFactory.For(dbType);
            var table = dialect.Identifier(info.DbTableName);
            var value = dialect.Identifier(Col(info, nameof(SequenceCounter.CurrentValue)));
            var rule = dialect.Identifier(Col(info, nameof(SequenceCounter.RuleCode)));
            var key = dialect.Identifier(Col(info, nameof(SequenceCounter.ResetKey)));

            // Oracle / MySQL：无可靠单语句回传，走 IncrementInShortTransaction。
            return dbType switch
            {
                DbType.SqlServer =>
                    $"UPDATE {table} SET {value} = {value} + @count OUTPUT INSERTED.{value} WHERE {rule} = @ruleCode AND {key} = @resetKey",
                DbType.PostgreSQL or DbType.Sqlite =>
                    $"UPDATE {table} SET {value} = {value} + @count WHERE {rule} = @ruleCode AND {key} = @resetKey RETURNING {value}",
                _ => ""
            };
        }

        /// <summary>
        /// 无 RETURNING 的库：UPDATE + SELECT 必须同一事务。已有外层事务则借用。
        /// </summary>
        private int? IncrementInShortTransaction(string ruleCode, string resetKey, int count)
        {
            var ownsTran = _db.Ado.Transaction == null;
            if (ownsTran)
                _db.Ado.BeginTran();

            try
            {
                var rows = _db.Updateable<SequenceCounter>()
                    .SetColumns(c => c.CurrentValue == c.CurrentValue + count)
                    .Where(c => c.RuleCode == ruleCode && c.ResetKey == resetKey)
                    .ExecuteCommand();
                if (rows == 0)
                {
                    if (ownsTran)
                        _db.Ado.RollbackTran();
                    return null;
                }

                var n = _db.Queryable<SequenceCounter>()
                    .Where(c => c.RuleCode == ruleCode && c.ResetKey == resetKey)
                    .Select(c => c.CurrentValue)
                    .First();
                if (ownsTran)
                    _db.Ado.CommitTran();
                return n < 1 ? null : n;
            }
            catch
            {
                if (ownsTran)
                    _db.Ado.RollbackTran();
                throw;
            }
        }

        private static string Col(EntityInfo info, string property)
            => info.Columns.First(c => c.PropertyName == property).DbColumnName;
    }
}
