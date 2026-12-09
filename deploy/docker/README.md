# ACL Docker 多副本集群部署指南

本目录提供 ACL（前后端一体化宿主 `ACLPlugins.Host` + 运行时业务插件）的完整容器化高可用编排方案。

## 1. 架构拓扑与目录结构

```text
客户端浏览器 (HTTP / Blazor WebSocket)
            │
            ▼
   [ acl-nginx :8899 ]  ── ip_hash 会话粘滞 + WebSocket 透传
       ├──► [ acl-host-1 :5252 ] (WorkerId = 1)
       └──► [ acl-host-2 :5252 ] (WorkerId = 2)
                │
       ┌────────┼───────────────────────┐
       ▼        ▼                       ▼
[ PostgreSQL ]  [ RabbitMQ :5672 ]  [ Redis Sentinel x3 (:26379) ]
  主业务数据库     跨节点事件总线         └── Redis 1主2从 (:6379)
                                        缓存 / 分布式锁 / DataProtection 密钥共享
```

### 目录文件说明

| 文件 | 用途 |
| :--- | :--- |
| `Dockerfile` | `.NET 10` 多阶段构建镜像，自动剔除测试工程、编译全部业务模块并归集 `plugins/` |
| `Dockerfile.dockerignore` | BuildKit 构建上下文忽略规则（跟随 `Dockerfile` 自动生效，无需污染仓库根目录） |
| `docker-compose.yml` | 完整编排定义（PostgreSQL + Redis 1主2从3哨兵 + RabbitMQ + 双宿主副本 + Nginx） |
| `.env.example` | 环境变量模板（端口、JWT 密钥、数据库/Redis/RabbitMQ 密码等） |
| `nginx/nginx.conf` | Nginx 反向代理配置（`upstream acl_host`、`ip_hash` 粘滞会话、WebSocket 长连接） |
| `redis/sentinel.conf.tpl` | Redis 哨兵配置模板（启动时自动注入密码并开启容器主机名解析与宣告） |

---

## 2. 快捷启动

### 方式一：进入 `deploy/docker` 目录启动（推荐）

**Windows PowerShell：**
```powershell
cd deploy/docker

# 首次启动：复制环境变量文件（生产环境请修改其中的密码与 JWT_SECRET_KEY）
if (-not (Test-Path .env)) { Copy-Item .env.example .env }

# 构建镜像并后台拉起整套集群
docker compose up -d --build
```

**Linux / macOS：**
```bash
cd deploy/docker
[ -f .env ] || cp .env.example .env
docker compose up -d --build
```

### 方式二：在仓库根目录一键执行

```powershell
docker compose --env-file deploy/docker/.env.example -f deploy/docker/docker-compose.yml up -d --build
```
> 若已创建 `deploy/docker/.env`，直接运行 `docker compose -f deploy/docker/docker-compose.yml up -d --build` 即可自动读取同目录下的 `.env`。

---

## 3. 访问地址与默认账号

启动完成且容器状态变为 `healthy` 后：

| 服务 | 默认访问地址 | 默认凭据（以 `.env` 为准） |
| :--- | :--- | :--- |
| **ACL 系统入口（Nginx）** | http://localhost:8899 | `acl` / `Acl@2027`（仅空库首次启动初始化） |
| **Nginx 网关健康探针** | http://localhost:8899/nginx-health | 无需登录，返回 `ok` |
| **ACL 宿主健康探针** | http://localhost:8899/healthz | 无需登录，校验插件 `Shell` 已就绪，返回 `{"status":"ok"}` |
| **RabbitMQ 管理后台** | http://localhost:15672 | `acl` / `AclRabbit@2026Strong` |

---

## 4. 关键配置说明（`.env`）

| 变量名 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `HTTP_PORT` | `8899` | Nginx 对外监听端口（生产环境可改为 `80`） |
| `RABBITMQ_MGMT_PORT` | `15672` | RabbitMQ Web 管理端映射端口 |
| `JWT_SECRET_KEY` | 示例值 | **生产必改**（至少 32 字符），所有 `acl-host-*` 副本必须完全一致 |
| `POSTGRES_PASSWORD` | `AclPg@2026Strong` | PostgreSQL 数据库密码 |
| `REDIS_PASSWORD` | `AclRedis@2026Strong` | Redis 主从节点与 Sentinel 节点统一认证密码 |
| `REDIS_PREFIX` | `acl:` | Redis 键名前缀，同时用于统一跨容器 `DataProtection` 的 `ApplicationDiscriminator` |
| `RABBITMQ_PASSWORD` | `AclRabbit@2026Strong` | RabbitMQ 连接密码 |

### 多副本扩展注意事项

1. **雪花 ID `WorkerId` 唯一性**：每个宿主容器必须配置互不相同的 `IdGenerator__WorkerId`（范围 `0..1023`，如当前 `acl-host-1` 为 `1`、`acl-host-2` 为 `2`）。若同库冲突，宿主会在启动阶段直接拦截退出以防主键重复。
2. **首次建表顺序**：`acl-host-2` 配置了 `depends_on: acl-host-1 (service_healthy)`，确保空库首次部署时由 1 号节点完成表结构与种子数据初始化后再拉起其余副本。新增 `acl-host-3` 时同样建议依赖 `acl-host-1`，并同步加入 `nginx/nginx.conf` 的 `upstream acl_host`。
3. **附件共享**：双副本共同挂载命名卷 `acl-attachments:/app/App_Data/attachments`；跨机器部署时请改为 NFS 共享存储或在配置中切换 `FileStorage:Provider` 为 `MinIO` / `S3` / `Azure` / `FTP`。
4. **Blazor 会话粘滞**：Blazor Server 电路状态驻留在对应宿主实例内存中，前置网关必须保留会话粘滞（当前 Nginx 使用 `ip_hash`）。

---

## 5. 常用运维与排障命令

在 `deploy/docker` 目录下执行：

```powershell
# 查看所有容器运行及健康检查状态
docker compose ps

# 实时查看两个宿主节点的日志
docker compose logs -f acl-host-1 acl-host-2

# 代码更新后重新构建宿主镜像并滚动更新
docker compose up -d --build acl-host-1 acl-host-2

# 验证 Redis 哨兵当前主节点与从节点状态
docker exec acl-redis-sentinel-1 redis-cli -p 26379 -a AclRedis@2026Strong SENTINEL get-master-addr-by-name mymaster
docker exec acl-redis-sentinel-1 redis-cli -p 26379 -a AclRedis@2026Strong SENTINEL replicas mymaster

# 停止集群（保留数据库、Redis、RabbitMQ 与附件数据卷）
docker compose down

# 彻底清理集群并删除全部持久化数据卷（谨慎操作！）
docker compose down -v
```
