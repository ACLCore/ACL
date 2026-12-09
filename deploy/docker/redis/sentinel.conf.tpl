port 26379
dir /tmp

# 必须在 sentinel monitor 之前开启主机名解析，以支持 Docker 服务名发现与切主宣告
sentinel resolve-hostnames yes
sentinel announce-hostnames yes

# Sentinel 自身及跨 Sentinel 节点认证（与主从密码统一，兼容 StackExchange.Redis 单连接串认证）
requirepass __REDIS_PASSWORD__
sentinel sentinel-pass __REDIS_PASSWORD__

# 监控主节点（法定仲裁数 quorum = 2，3 个哨兵中至少 2 个同意即触发故障转移）
sentinel monitor mymaster redis-master 6379 2
sentinel auth-pass mymaster __REDIS_PASSWORD__
sentinel down-after-milliseconds mymaster 5000
sentinel failover-timeout mymaster 15000
sentinel parallel-syncs mymaster 1
