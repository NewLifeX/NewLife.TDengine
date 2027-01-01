# NewLife.TDengine 版本更新记录

## v1.0.2027.0101 (2027-01-01)

### 兼容性
- **目标框架收敛**：主包目标框架收敛为 net45、net461、netstandard2.0、net6.0、net8.0、net10.0，与生态和目标框架文档保持一致；解决方案纳入 AOT 冒烟工程。

### 测试与质量
- **NativeAOT 离线冒烟**：冒烟用例新增连接串、地址解析、参数、工厂与失败路径等本地验证，无需 TDengine 服务端即可运行；开启 TrimmerSingleWarn=false 逐条报告裁剪告警。
- **CI 强化**：测试工作流在 Ubuntu 与 Windows 上每次构建执行 AOT 发布与冒烟，再运行单元测试。

### 文档与协作
- **文档同步**：README 全语种更新目标框架说明与生态版图，架构设计与功能清单回流目标框架收敛和 AOT 门禁；同步 11 种语言 README 与 NuGet 包说明。

### 依赖更新
- **NewLife.Core 12.2.2027.101**：由 `12.1.2026.1209-beta0232` 预发布版升级为最新正式版，正式包不再引用预发布上游；Microsoft.SourceLink.GitHub 11.0.101、Microsoft.NET.Test.Sdk 18.13.0、xunit.runner.visualstudio 4.0.2、coverlet.collector 10.1.1、BenchmarkDotNet 0.15.8 同步升级至最新正式版，xunit 2.9.3 与 TDengine.Connector 3.2.1 已是最新正式版。

---

## v1.0.2026.1201 (2026-12-01)

### 驱动重建
- **全托管重写**：基于 NewLife.Core 12 重建为纯托管 ADO.NET 驱动，运行时零本机库依赖，目标框架覆盖 net45 至 net11.0，支持 NativeAOT 发布。
- **三种传输按 URI 自动切换**：`http(s)://` 走 REST、`ws(s)://` 走 WebSocket、`tcp://` 走 TDengine 2.x 原生 RPC；裸地址默认 `tcp://` 与 6030 端口。
- **连接串与工厂**：新增 `TDengineConnectionStringBuilder`，完整实现 `DbProviderFactory`、`GetSchemaTable()` 与 `DbDataAdapter.Fill`，可直接接入 XCode 等 ORM。

### 传输协议
- **WebSocket 默认 `/ws` 原生协议**：二进制查询帧与取块帧解析定长、变长、时间戳、DECIMAL、BLOB 列；`WsProtocol=rest` 或服务端不支持时回退 `/rest/ws`。
- **REST 认证与错误映射**：支持 Basic/Bearer 头，`code`/`desc` 与 401/404/503 映射为标准异常，写入返回影响行数。
- **原生 RPC 2.x 握手**：按真实报文实现 SRpcHead 帧、连接应答与 `SERVER_VERSION()` 查询；完整 SQL 协议暂缓。

### 数据访问与写入
- **Schemaless 写入**：新增 `WriteSchemalessAsync`，支持行协议、Telnet、JSON 三种格式。
- **STMT2 预编译**：`TdPreparedStatement.PrepareAsync` 返回参数名与类型，参数块编码完成；绑定执行因 taosAdapter 3.3.6.13 服务端缺陷暂缓。
- **参数与类型映射**：支持 `?`、`?name` 与 `@name` 占位符并跳过字符串字面量；类型映射覆盖 BOOL、整型、浮点、BINARY、NCHAR、TIMESTAMP、JSON、VARBINARY、DECIMAL、BLOB、GEOMETRY。

### 连接韧性与池化
- **WebSocket 会话池**：默认开启，按连接串复用会话，省去每条命令重新握手；支持 `Pooling`、`PoolIdleTimeout` 与 `ClearPool()`。
- **多地址故障转移**：`Server=a,b|c` 按序切换；断线后自动重连，可配置 `AutoReconnect`、`ReconnectRetries`、`ReconnectInterval`。
- **超时与压缩**：新增 `ReadTimeout`/`WriteTimeout` 与 WebSocket permessage-deflate 压缩（net6+）。

### 性能优化
- **字节级报文解析**：REST 与 WebSocket 响应跳过 JSON DOM 解析，减少中间对象分配。
- **结果集按需解码**：新增 `ITdRowSource`/`WsRowSource` 逐块解码，读取 1 万行分配从 1064.7 KB 降至 126.9 KB。
- **池化缓冲**：REST 请求体、Schemaless 报文与查询帧直接编码进池化缓冲；NCHAR 按码点构造字符串；顺序扫描复用上次命中的结果块。
- **并发调度优化**：发送与响应等待并行，省掉每条消息一次线程池调度；结果取完不再重复发送 `free_result`。
- **同机对比**：100 万行扫描 304 ms / 45.2 MB，官方 C# 连接器 327 ms / 169.7 MB；写入、整列读取与逐命令连接均不慢于官方实现。

### Bug 修复
- **[fix]** 按真实 taosAdapter 协议重写 WebSocket 取数，修正多列块偏移与 NCHAR 解码错误。
- **[fix]** 修复 WebSocket 响应续延异步排队导致的同步等待死锁。
- **[fix]** 修复参数集合索引器递归导致的栈溢出。
- **[fix]** 修复 REST 时间戳时区处理与服务端版本解析错误。
- **[fix]** 修复 REST 响应未释放、WebSocket 待处理请求未清理造成的资源泄漏。
- **[fix]** 修复切换数据库后 `Database` 值丢失、WebSocket 请求编号与握手超时、原生 RPC 进程号错误。

### 测试与质量
- **自动化测试**：194 个测试全部通过，覆盖 REST/WS/RPC 端到端、Schemaless、故障转移、池化与按需解码；连接真实 TDengine 3.3.6.13 的用例通过 `TDENGINE_SERVER` 环境变量按需启用。
- **XCode 对齐验证**：13 个用例逐项校验 DDL/DML 影响行数、同时间戳 Upsert、LIMIT 分页、参数写法、`Fill` 与元数据。
- **NativeAOT 冒烟**：发布无裁剪告警，REST/WS 连接、DDL/DML 与 NCHAR/DECIMAL 读取全部通过。

### 文档与协作
- **11 种语言 README** 与 NuGet 包说明，由脚本校验结构。
- **补齐项目文档**：需求文档、功能清单、架构设计、竞品分析、协议分析与性能测试报告。
- **CI**：新增测试、正式发版、测试版发版与 README 校验工作流。

### 依赖更新
- **NewLife.Core 12.1.2026.1201**：由 `12.0.2026.1121-beta0924` 预发布版升级为最新正式版，正式包不再引用预发布上游；net45~net11.0 全部编译通过，194 个测试通过。

---
