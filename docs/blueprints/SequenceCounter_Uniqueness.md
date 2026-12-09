# 流水号计数与分堆

## 模型

```
单据号 = Σ 编码段（固定文本 + 日期 + 流水 + 校验 …）

ResetKey = 流水段按 ResetPolicy + 业务日期
           Daily → yyyyMMdd / Monthly → yyyyMM / Yearly → yyyy / Never → "-"

计数器 = (RuleCode, ResetKey) → CurrentValue（已发出个数，从 1 起）
```

- 可见前缀、日期段文案不是计数桶；桶键只来自 `ResetPolicy`（或调用方预置的 `ResetKey`）。
- 永不重置用哨兵 `"-"`，禁止空串（Oracle 把 `''` 当 NULL，复合唯一挡不住多行 NULL）。
- 多流水段时后续段的 `RuleCode` 写成 `{code}_2`、`{code}_3` …
- 组织隔离：页面配置按组织绑不同编码规则；计数器不加 `OrgId` / `ScopeByOrg`。
- `PageConfig.OrgId` 只决定「用哪条规则」，不进入 `ResetKey`。

## 计数器实体

表 `FND_SEQ_COUNTER`，继承 `BaseEntity`，`[HardDelete]`。

| 列 | 约束 |
|---|---|
| `RuleCode` | 必填；与 `ResetKey` 同属一组 `[NotDuplicate]` |
| `ResetKey` | 必填；默认 `"-"` |
| `CurrentValue` | 不进唯一组 |

软删会占住唯一键又让热路径看不见行，因此计数器禁止软删。开发库结构不对齐时丢表由 `InitTables` 重建，不另写瘦表 `CREATE TABLE`。

## 取号

`ISequenceProvider`：

- `GetNext(ruleCode, resetKey)` → 下一个号  
- `GetNextRange(ruleCode, resetKey, count)` → 连续区间首值（含），区间 `[first, first + count - 1]`

热路径：单语句自增并返回本线程的值（SQL Server `OUTPUT` / PG·SQLite `RETURNING`；其余短事务 `UPDATE`+`SELECT`）。行不存在则 `INSERT CurrentValue=1`；唯一冲突按驱动错误码识别后再自增一次。INSERT 与冲突重试不得包在同一未提交事务里。

禁止：文案搜 `2627`、空 `catch`、自增后再另查一次当返回值、用分布式锁包发号热路径。

发号引擎按 `ResetPolicy` 解析桶键，格式化流水；批量场景一次 `GetNextRange` 再在内存展开。

## 以后

| 能力 | 做法 |
|---|---|
| 计数进 Redis | `RedisSequenceProvider`，`INCR`，实现同一 `ISequenceProvider` |
| 导入 / 任务互斥 | `IDistributedLock`（默认本机）；**不**用于流水号 |
| 同一规则按组织拆桶 | 另开故事；不能占用流水段的 `paramValue` |
