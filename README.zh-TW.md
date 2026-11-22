# NewLife.TDengine — 純 C# TDengine ADO.NET 驅動

[![test](https://github.com/NewLifeX/NewLife.TDengine/actions/workflows/test.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.TDengine/actions/workflows/test.yml)
![GitHub License](https://img.shields.io/github/license/NewLifeX/NewLife.TDengine?logo=github)
![NuGet Downloads](https://img.shields.io/nuget/dt/NewLife.TDengine?logo=nuget)
![NuGet](https://img.shields.io/nuget/v/NewLife.TDengine?logo=nuget)
![NuGet prerelease](https://img.shields.io/nuget/vpre/NewLife.TDengine?label=dev%20nuget&logo=nuget)
![platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-blue)
![TFM](https://img.shields.io/badge/TFM-8%20%28net45%20%E2%86%92%20net11.0%29-512BD4?logo=dotnet)
![modes](https://img.shields.io/badge/modes-REST%20%7C%20WebSocket%20%7C%20Native%20RPC-orange)
[![contributors](https://img.shields.io/github/contributors/NewLifeX/NewLife.TDengine?logo=github)](https://github.com/NewLifeX/NewLife.TDengine/graphs/contributors)

<!-- lang:start -->
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [한국어](README.ko.md) | [العربية](README.ar.md)
<!-- lang:end -->

**NewLife.TDengine** 是新生命團隊推出的純 C# TDengine ADO.NET 驅動。驅動根據伺服器位址自動選擇傳輸方式：`http://` 使用 REST，`ws://` 使用 WebSocket，`tcp://` 使用傳統原生 RPC。REST 與 WebSocket 經由 **taosAdapter**（6041 連接埠）存取，不需要本機動態函式庫；原生 RPC 面向舊版 **TDengine 2.x**。本專案採用 MIT 授權，目標框架涵蓋 `net45` 到 `net11.0`，並透過 `DbProviderFactory` 接入 NewLife 資料生態。

**目錄**: 快速開始 · 連線模式 · 功能特性 · 資料型別 · 相容性 · 相關文件 · 生態版圖 · 團隊 · 授權

## 快速開始

### 安裝

```bash
dotnet add package NewLife.TDengine
```

### 連線模式

連線模式由伺服器位址前綴決定，不需要額外設定：

| 位址 | 模式 | 預設連接埠 | 需要 taosAdapter | 適用場景 |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | 是 | 簡單查詢、管理、跨版本存取 |
| `ws://host` | WebSocket | 6041 | 是 | 推薦：SQL + 二進位結果區塊 |
| `tcp://host` | 原生 RPC 2.x | 6030 | 否 | 舊版 TDengine 2.x（僅連線握手與版本查詢） |

位址未寫協定時按 `tcp://` 處理；`https://` 與 `wss://` 預設連接埠為 443。

### ADO.NET 範例

```csharp
using NewLife.TDengine.Data;

using var conn = new TDengineConnection("Server=ws://127.0.0.1:6041;Database=test;Username=root;Password=taosdata");
conn.Open();

using var cmd = conn.CreateCommand();
cmd.CommandText = "SELECT ts, current FROM meters LIMIT 10";

using var reader = cmd.ExecuteReader();
while (reader.Read())
{
    Console.WriteLine($"{reader.GetDateTime(0)} {reader.GetFloat(1)}");
}
```

### TdClient 範例

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## 為什麼選擇 NewLife.TDengine

- **REST 與 WebSocket 純託管**：應用伺服器不需要 `taos.dll`，也不用匹配 C 客戶端版本。
- **一套 API 三種傳輸**：只改 URI 前綴，就能在 REST、WebSocket 與傳統原生 RPC 之間切換。
- **自動識別協定**：`http://`、`ws://`、`tcp://` 自動識別，並給出合理預設連接埠。
- **可診斷的錯誤提示**：連線失敗時明確提示啟動 taosAdapter、檢查 6041 連接埠。
- **對接 NewLife 生態**：實作 `DbProviderFactory`，XCode 等 ADO.NET 使用方可直接接入。
- **MIT 授權**：適合商業專案與信創環境。

### 效能與對比

以下數據來自與官方 C# 連接器（`TDengine.Connector`，`protocol=WebSocket`）的同機對比測試，使用 BenchmarkDotNet ShortRun，TDengine 3.3.6.13，2026 年 11 月（伺服器端執行於本機 Linux 虛擬機）；不包含官方連接器的 Native 模式。結果受硬體、網路與資料分布影響，僅供選型參考；完整方法與原始資料見[效能測試報告](Doc/性能测试报告.md)。

| 情境 | NewLife.TDengine | 官方 C# 連接器 |
|------|------------------|----------------|
| 寫入 1 筆 / 1000 筆 | 0.56 / 3.84 ms，配置 3.4 / 247 KB | 0.61 / 4.35 ms，配置 10.1 / 321 KB |
| 1000 筆 Schemaless 寫入 | 2.80 ms，配置 204 KB | ADO.NET 層無對應入口 |
| 掃描 100 萬筆 | 304 ms，配置 45.2 MB | 327 ms，配置 169.7 MB |
| 讀取全欄位 10 萬筆（實體對應） | 49.9 ms，配置 7.65 MB | 57.8 ms，配置 41.1 MB |
| 重複使用連線點查 | 2.04 ms，配置 4.93 KB | 1.80 ms，配置 15.79 KB |
| 每道命令建立連線點查 | 2.32 ms，配置 12.8 KB | 4.26 ms，配置 68.7 KB |
| 8 連線並行點查 | 4.5k 次/秒，配置 4.81 MB | 5.1k 次/秒，配置 12.38 MB |

整體而言，寫入、批次讀取、實體對應讀取與每道命令建立連線等情境持平或更快，配置記憶體明顯更低；單一連線點查與並行點查約慢 11%~13%，但記憶體用量仍較低。聚合與時間視窗查詢主要由伺服器端決定，兩側大致持平。

兩者定位互補，而非替代關係：

| 方面 | NewLife.TDengine | 官方 C# 連接器 |
|------|------------------|----------------|
| 連線方式 | REST、WebSocket（`/ws`，可回退 `/rest/ws`）、舊版 2.x RPC；全託管 | Native（預設）與 WebSocket；Native 模式需要安裝 TDengine 客戶端程式庫 |
| 參數繫結 | 客戶端命名/位置參數 | 伺服器端 STMT2 參數繫結 |
| 資料適配器 | 提供 `DbDataAdapter.Fill` 與 `GetSchemaTable()` | ADO.NET 工廠未提供 `DbDataAdapter` |
| 連線池 | 預設開啟 WebSocket 連線池，並支援故障轉移、自動重連與讀寫逾時 | 無 ADO.NET 層連線池；每次開啟都會重新握手 |
| 資料訂閱 | 未實作 TMQ | 支援 TMQ |

需要 Native 直連 taosd（不經 taosAdapter）、STMT2 繫結或 TMQ 訂閱時，官方連接器更合適；需要純託管部署、僅開放 HTTP 的環境，或 XCode、Cube 等 ADO.NET/ORM 整合時，本專案更合適。完整能力矩陣見[競品分析](Doc/竞品分析.md)。

## 功能特性

| 特性 | 說明 |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| REST 傳輸 | `POST /rest/sql[/db]`，支援 Basic 與 Bearer 認證 |
| WebSocket 傳輸 | `/ws` 原生協定，可回退 `/rest/ws`；JSON 查詢 + 二進位結果區塊 |
| 傳統原生 RPC | TDengine 2.x 連線握手與伺服器版本查詢 |
| 參數 | 客戶端替換，支援跳脫、時間、布林與位元組陣列 |
| 型別對應 | BOOL、整數、浮點、BINARY、NCHAR、TIMESTAMP、JSON、VARBINARY、DECIMAL、BLOB、GEOMETRY |
| 非同步 | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| ORM 整合 | `GetSchemaTable()` 與 `DbDataAdapter.Fill` |
| 連線池 | WebSocket 連線池，支援 `Pooling`、`PoolIdleTimeout` 與 `ClearPool` |
| 連線韌性 | 多地址故障轉移、自動重連、讀寫逾時、命令逾時/取消與傳輸壓縮 |
| Schemaless 寫入 | `WriteSchemalessAsync`，支援行協議、Telnet 與 JSON |
| STMT2 預編譯 | `TdPreparedStatement.PrepareAsync`；繫結執行等待伺服器端修復 |
| 交易 | TDengine 不支援交易；`BeginTransaction` 拋 `NotSupportedException` |
| 多語言文件 | 11 種 README 語言 + 自動產生的 NuGet README |

## 資料型別

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal`（超出範圍時回退字串） |

## 相容性

| 項目 | 支援情況 |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
| TDengine 3.x | 透過 taosAdapter 使用 REST 與 WebSocket |
| TDengine 2.x | 原生 RPC 連線握手與伺服器版本查詢（完整 SQL 未實作） |
| taosAdapter | REST/WebSocket 必需；隨 TDengine 伺服器軟體包提供 |
| 本機依賴 | REST/WebSocket 無本機依賴 |
| 交易 | 不支援 |
| Schemaless 寫入 | 透過 WebSocket 使用行協議、Telnet 與 JSON |
| STMT2 | 預編譯可用；繫結執行等待 taosAdapter 3.3.6.13 修復 |
| TMQ | 未實作 |
| AOT / 裁剪 | 已用 NativeAOT 對 REST 與 WebSocket 做冒煙驗證 |

## 相關文件

| 文件 | 說明 |
|----------|-------------|
| [需求文件](Doc/需求文档.md) | 願景、模組、範圍與暫緩項 |
| [功能清單](Doc/功能清单.md) | 實作、測試、註解三維狀態 |
| [架構設計](Doc/架构设计.md) | 分層、傳輸、時序圖與設計決策 |
| [競品分析](Doc/竞品分析.md) | 官方與社群 TDengine 連接器對比 |
| [協定分析](Doc/协议分析.md) | 原生 RPC 2.x、REST 與 WebSocket 線格式 |
| [效能測試報告](Doc/性能测试报告.md) | 與官方 C# 連接器的同機基準測試 |
| [English README](README.md) | 英文文件，與本檔案同批維護 |

## Ecosystem Map

NewLife is a layered ecosystem of independently versioned open-source projects. The map below is shared by every NewLife repository; each project links to its repository and its primary NuGet package.

| Project | What it does | Downloads |
| --- | --- | --- |
| **Foundation** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Logging, configuration, caching, networking, serialization, scheduling and APM tracing. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Data middleware: single tables at the tens-of-billions scale, automatic sharding, read-write splitting, 10+ databases. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | High-performance network library: 1.77M pps / 14.5 Gbps on a single machine (TCP 1KB, 2026-10), 4M long-lived TCP connections. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Protocol communication and RPC framework for client/server applications and IoT devices. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Installs .NET applications as OS daemons: Windows services and Linux systemd. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | `dotnet new` project templates for console, web, API, service, data and IoT projects. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Data & Messaging** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Redis client with microsecond latency, millions of ops/s and built-in message queues. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Pure managed RocketMQ client for Apache RocketMQ and Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | MQTT client and server, including Alibaba Cloud IoT connectivity. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Hybrid database in C#: embedded or networked, relational, time-series, message queue and KV in one. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Pure C# MySQL ADO.NET driver with pipelined batch execution. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Pure C# TDengine ADO.NET driver with REST, WebSocket and legacy native RPC transports. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| **Web, AI & Distributed** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Rapid admin-platform framework: permissions, SSO, OAuth server and CRUD scaffolding. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Distributed service platform: node management, APM, configuration center, registry and release center. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Distributed task and real-time data scheduling platform with sharding, retries and backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Unified client for 46 LLM providers plus ChatAI, a ready-to-run web chat application. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| **Industrial & IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | IoT standard library defining protocol contracts and device abstractions. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Modbus TCP/RTU/ASCII implementation on top of NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Siemens PLC protocol on top of NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Omron PLC protocol on top of NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Mitsubishi Melsec PLC protocol on top of NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | OPC client for industrial data access. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet building-automation protocol stack. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Lightweight open-source IoT platform with gateway and device management. | — |
| **Vehicle Telematics** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 vehicle positioning protocol: 70+ message bodies, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | JT/T 809 platform-to-platform protocol for transport authorities. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 in-vehicle video: RTP parsing, FLV/fMP4 remuxing and live streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Domain Components** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | One package for Excel, Word, PPT, PDF and 15+ document formats. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Cross-platform audio: codecs, device I/O, DSP, containers and streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Video codecs, container formats, frame processing and streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Unified interface over Baidu, AMap, Tencent and Tianditu with geocoding and coordinate conversion. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | IPv4 geolocation with an offline memory-mapped database and an online API fallback. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| **Tools & Products** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Developer toolbox: network, serial port, crypto, regex, Modbus and MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Self-hosted Git source code management system. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Installs the matching .NET runtime automatically when launched from an older host. | — |

> Badges show the primary package of each project; theme, extension and satellite packages are listed on their NuGet pages. The 30+ packages not listed here (FTP, LoRa, Office extensions, protocol drivers and more) are available under the [NewLifeX organization](https://github.com/NewLifeX) and on [newlifex.com](https://newlifex.com).

## Team

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Founded in 2002, the NewLife team has spent more than two decades on the .NET and IoT ecosystem, maintains nearly 100 open-source projects, and delivers integrated software and hardware solutions for power, logistics, healthcare, industrial control and internet industries. We live by the motto "learning has no seniority — mastery earns respect".

Website: https://newlifex.com · Open source organization: https://github.com/NewLifeX

<details>
<summary>WeChat Official Account: 智能大石头 (scan to follow)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## License

MIT License. See [LICENSE](LICENSE) for details.