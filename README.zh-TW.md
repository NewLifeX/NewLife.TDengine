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

**目錄**: 快速開始 · 連線模式 · 功能特性 · 資料型別 · 相容性 · 相關文件 · 生態版圖 · 新生命開發團隊 · 授權條款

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

## 生態版圖

NewLife 生態系按相依分層，各專案獨立版本、獨立發行。下面的版圖在所有 NewLife 儲存庫中逐字一致；每個專案連結到程式碼儲存庫與主 NuGet 套件。

| 專案 | 一句話定位 | 下載量 |
| --- | --- | --- |
| **基礎底座** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | 日誌、設定、快取、網路、序列化、排程與 APM 追蹤。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | 資料中介層：單表百億級、自動分表、讀寫分離，支援 10 多種資料庫。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | 高效能網路庫：單機 177 萬 pps、14.5 Gbps（TCP 1KB，2026-10 實測），400 萬 Tcp 長連線。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | 協定通訊與 RPC 框架，面向 CS 應用程式與物聯網裝置。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | 將 .NET 應用程式安裝為作業系統常駐服務：Windows 服務與 Linux systemd。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | `dotnet new` 專案範本：主控台、Web、API、服務、資料與物聯網。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **資料儲存與訊息** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Redis 用戶端：微秒級延遲、百萬級吞吐，內建訊息佇列。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | 純受控 RocketMQ 用戶端，支援 Apache RocketMQ 與阿里雲訊息佇列。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | MQTT 用戶端與服務端，含阿里雲物聯網接入。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | C# 混合式資料庫：內嵌或網路雙模，關係型、時序、訊息佇列與 KV 於一體。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | 建構於 NewLife 資料堆疊之上的 MySql 驅動與輔助層。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | 純託管 TDengine ADO.NET 驅動：REST、WebSocket 與原生 RPC 三種連線方式，零本機相依。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | 純 C# Presto/Trino ADO.NET 驅動，零第三方相依，支援 XCode ORM 整合。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web 與分散式** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | 快速後台開發框架：權限、SSO、OAuth 服務端與 CRUD 樣板。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | 魔方前後端分離範例：WebAPI 後端 + Swagger + React/Vue/Blazor 前端。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | 分散式服務平台：節點管理、APM、設定中心、註冊中心與發佈中心。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | 分散式任務與即時資料排程平台，支援分片、重試與回溯補算。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI 與視覺** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | 統一接入 46 家大模型服務商，附帶開箱即用的 ChatAI Web 對話應用。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | 純託管影像基礎庫：像素模型、編解碼契約、繪製與中繼資料，零原生相依。 | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | 視覺演算法庫：OCR、條碼、目標偵測與人臉辨識，建構於 NewLife.Imaging 之上。 | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | 面向 .NET 的表格機器學習：把資料庫表與 Excel 變成可部署的預測與分類模型。 | — |
| **工業與物聯網** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | 物聯網標準庫，定義通訊協定契約與裝置抽象。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | 建構於 NewLife.IoT 之上的 Modbus TCP/RTU/ASCII 實作。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | 建構於 NewLife.IoT 之上的西門子 PLC 協定。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | 建構於 NewLife.IoT 之上的歐姆龍 PLC 協定。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | 建構於 NewLife.IoT 之上的三菱 Melsec PLC 協定。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | 施耐德 PLC 通訊驅動，基於 Modbus TCP。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | 工業資料存取的 OPC 用戶端。 | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet 樓宇自動化協定堆疊。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | 超低功耗物聯網遠端通訊協定 LoRaWAN。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | 開源輕量級物聯網平台，含閘道與裝置管理。 | — |
| **車聯網** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 車輛定位協定：70+ 訊息體，涵蓋 2011/2013/2019 三個版本。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | JT/T 809 部標平台互聯協定，面向運輸管理部門。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 車載視訊：RTP 解析、FLV/fMP4 轉封裝與直播推送。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **領域元件** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | 一個套件涵蓋 Excel、Word、PPT、PDF 等 15+ 文件格式。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | 跨平台音訊：編解碼、裝置 IO、DSP、容器與串流處理。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | 視訊編解碼、封裝格式、影格處理與串流。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | 百度／高德／騰訊／天地圖統一介面，支援地理編碼與座標轉換。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | IPv4 歸屬地：離線記憶體映射資料庫 + 線上 API 雙來源。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | 中國假期識別庫：內建每年假期與調休資料，支援農曆節日，完全離線。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **工具與產品** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | 開發者工具箱：網路、序列埠、加解密、正規表示式、Modbus 與 MQTT。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | 單元測試擴充庫：測試基類、資料驅動與相依性注入輔助。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | 自架 Git 原始碼管理系統。 | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | 從較舊的宿主啟動時，自動安裝相符的 .NET 執行階段。 | — |

> 徽章取各專案主套件；主題套件、擴充套件與衛星套件見對應 NuGet 頁面。未在表中列出的 30 多個套件（FTP、Office 擴充、各類協定驅動等）見 [NewLifeX 組織](https://github.com/NewLifeX) 與 [newlifex.com](https://newlifex.com)。

## 新生命開發團隊

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

新生命團隊成立於 2002 年，二十餘年專注 .NET 與物聯網技術生態，維護開源專案近百個，為電力、物流、醫療、工控與網際網路等行業提供軟硬體一體化解決方案；以「學無先後，達者為師」為信條。

網站：https://newlifex.com · 開源組織：https://github.com/NewLifeX

<details>
<summary>微信公眾號：智能大石头（掃碼關注）</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## 授權條款

本專案採用 MIT 授權，詳見 [LICENSE](LICENSE)。