// 权限缓存、失效窗口、DbFactory.Db、雪花 Id 生成器都是进程级静态状态，用例必须串行。
[assembly: CollectionBehavior(DisableTestParallelization = true)]
