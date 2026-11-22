# NewLife.TDengine — 純粋な C# 製 TDengine ADO.NET ドライバー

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [한국어](README.ko.md) | [العربية](README.ar.md)
<!-- lang:end -->

**NewLife.TDengine** は NewLife チームによる純粋な C# 実装の TDengine ADO.NET ドライバーです。サーバー URI に応じてトランスポートを自動選択します。`http://` は REST、`ws://` は WebSocket、`tcp://` は従来のネイティブ RPC を使用します。REST と WebSocket は **taosAdapter**（ポート 6041）を経由し、ネイティブライブラリは不要です。ネイティブ RPC は旧版 **TDengine 2.x** 向けです。MIT ライセンスで、`net45` から `net11.0` まで対応し、`DbProviderFactory` により NewLife のデータ基盤と統合できます。

**目次**: クイックスタート · 接続モード · 機能 · データ型 · 互換性 · 関連ドキュメント · エコシステム · チーム · ライセンス

## クイックスタート

### インストール

```bash
dotnet add package NewLife.TDengine
```

### 接続モード

接続モードはサーバーアドレスのプレフィックスから決まります。追加設定は不要です。

| URI | モード | 既定ポート | taosAdapter 要否 | 用途 |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | 必要 | 単純な照会、管理、バージョン間のアクセス |
| `ws://host` | WebSocket | 6041 | 必要 | 推奨：SQL とバイナリ結果ブロック |
| `tcp://host` | ネイティブ RPC 2.x | 6030 | 不要 | 旧版 TDengine 2.x（接続とバージョンのみ） |

スキーム未指定の場合は `tcp://` とみなします。`https://` と `wss://` の既定ポートは 443 です。

### ADO.NET の例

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

### TdClient の例

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## NewLife.TDengine を選ぶ理由

- **REST と WebSocket は完全マネージド**：アプリサーバーに `taos.dll` も C クライアントのバージョン一致も不要です。
- **1 つの API で 3 つのトランスポート**：URI スキームを変えるだけで REST、WebSocket、ネイティブ RPC を切り替えられます。
- **スキーム自動判別**：`http://`、`ws://`、`tcp://` を判別し、適切な既定ポートを適用します。
- **診断しやすいエラー**：接続失敗時は taosAdapter の起動と 6041 ポートの確認を促します。
- **NewLife エコシステム連携**：`DbProviderFactory` を実装し、XCode などの ADO.NET 利用者から直接使えます。
- **MIT ライセンス**：商用プロジェクトや国産環境に適しています。

### パフォーマンスと比較

以下の数値は、公式 C# コネクター（`TDengine.Connector`、`protocol=WebSocket`）との同一マシン比較によるものです。BenchmarkDotNet ShortRun、TDengine 3.3.6.13、2026 年 11 月（サーバーはローカル Linux VM 上で実行）。公式コネクターの Native モードはこの比較に含まれません。結果はハードウェア、ネットワーク、データ分布の影響を受けるため、選定の参考値として扱ってください。手法と生データの詳細は[パフォーマンスレポート](Doc/性能测试报告.md)を参照してください。

| シナリオ | NewLife.TDengine | 公式 C# コネクター |
|----------|------------------|--------------------|
| 1 行 / 1000 行の書き込み | 0.56 / 3.84 ms、割り当て 3.4 / 247 KB | 0.61 / 4.35 ms、割り当て 10.1 / 321 KB |
| 1000 行の行プロトコル書き込み | 2.80 ms、割り当て 204 KB | ADO.NET 層に対応する入口なし |
| 100 万行のスキャン | 304 ms、割り当て 45.2 MB | 327 ms、割り当て 169.7 MB |
| 10 万行の全列読み取り（エンティティマッピング） | 49.9 ms、割り当て 7.65 MB | 57.8 ms、割り当て 41.1 MB |
| 接続再利用時のポイント検索 | 2.04 ms、割り当て 4.93 KB | 1.80 ms、割り当て 15.79 KB |
| コマンドごとに接続するポイント検索 | 2.32 ms、割り当て 12.8 KB | 4.26 ms、割り当て 68.7 KB |
| 8 接続の並行ポイント検索 | 4.5k 回/秒、割り当て 4.81 MB | 5.1k 回/秒、割り当て 12.38 MB |

全体として、書き込み、バルク読み取り、エンティティマッピング読み取り、コマンドごとの接続では同等以上に速く、割り当てメモリは大幅に少なくなります。単一接続のポイント検索と並行ポイント検索は約 11%~13% 遅くなりますが、メモリ使用量は依然として少なくなります。集計と時間枠クエリはサーバー側の処理が支配的で、ほぼ同等です。

両者は代替ではなく補完の関係です：

| 項目 | NewLife.TDengine | 公式 C# コネクター |
|------|------------------|--------------------|
| 接続方式 | REST、WebSocket（`/ws`、`/rest/ws` にフォールバック）、旧 2.x RPC。完全マネージド | Native（既定）と WebSocket。Native モードは TDengine クライアントライブラリが必要 |
| パラメーター | クライアント側の名前付き/位置パラメーター | サーバー側 STMT2 パラメーターバインディング |
| データアダプター | `DbDataAdapter.Fill` と `GetSchemaTable()` を提供 | ADO.NET ファクトリは `DbDataAdapter` を提供しない |
| 接続プール | WebSocket セッションプールが既定で有効。フェイルオーバー、自動再接続、読み書きタイムアウトにも対応 | ADO.NET レベルの接続プールなし。開くたびに再ハンドシェイク |
| データ購読 | TMQ は未実装 | TMQ をサポート |

Native 直結（taosAdapter を経由しない）、STMT2 バインディング、TMQ 購読が必要な場合は公式コネクターが適しています。完全マネージド配置、HTTP のみの環境、XCode/Cube などの ADO.NET/ORM 統合が必要な場合は本プロジェクトが適しています。完全な機能マトリックスは[競合分析](Doc/竞品分析.md)を参照してください。

## 機能

| 機能 | 説明 |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| REST トランスポート | `POST /rest/sql[/db]`、Basic と Bearer 認証 |
| WebSocket トランスポート | `/ws` ネイティブプロトコル、`/rest/ws` へフォールバック可能。JSON 照会 + バイナリ結果ブロック |
| 従来のネイティブ RPC | TDengine 2.x の接続ハンドシェイクとバージョン照会 |
| パラメーター | クライアント側置換。エスケープ、日時、真偽値、バイト配列に対応 |
| 型マッピング | BOOL、整数、浮動小数点、BINARY、NCHAR、TIMESTAMP、JSON、VARBINARY、DECIMAL、BLOB、GEOMETRY |
| 非同期 | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| ORM 統合 | `GetSchemaTable()` と `DbDataAdapter.Fill` |
| 接続プール | WebSocket セッションプール（`Pooling`、`PoolIdleTimeout`、`ClearPool`） |
| 接続の耐障害性 | 複数アドレスのフェイルオーバー、自動再接続、読み書きタイムアウト、コマンドタイムアウト/キャンセル、伝送圧縮 |
| Schemaless 書き込み | `WriteSchemalessAsync`。行プロトコル、Telnet、JSON に対応 |
| STMT2 プリペア | `TdPreparedStatement.PrepareAsync`。バインディング実行はサーバー側修正待ち |
| トランザクション | TDengine は非対応。`BeginTransaction` は `NotSupportedException` を送出 |
| 多言語ドキュメント | 11 言語の README と生成された NuGet README |

## データ型

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal`（範囲外は文字列） |

## 互換性

| 項目 | 対応 |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
| TDengine 3.x | taosAdapter 経由の REST と WebSocket |
| TDengine 2.x | ネイティブ RPC の接続とバージョン照会（完全な SQL は未実装） |
| taosAdapter | REST/WebSocket に必須。TDengine サーバーパッケージに同梱 |
| ネイティブ依存 | REST/WebSocket では不要 |
| トランザクション | 非対応 |
| Schemaless 書き込み | WebSocket 経由で行プロトコル、Telnet、JSON |
| STMT2 | プリペアは利用可能。バインディング実行は taosAdapter 3.3.6.13 の修正待ち |
| TMQ | 未実装 |
| AOT / トリミング | REST と WebSocket を NativeAOT でスモークテスト済み |

## 関連ドキュメント

| ドキュメント | 説明 |
|----------|-------------|
| [要件](Doc/需求文档.md) | ビジョン、モジュール、範囲、保留項目 |
| [機能一覧](Doc/功能清单.md) | 実装・テスト・コメントの 3 軸状態 |
| [アーキテクチャ](Doc/架构设计.md) | レイヤー、トランスポート、シーケンス、設計判断 |
| [競合分析](Doc/竞品分析.md) | 公式・コミュニティ製コネクターの比較 |
| [プロトコル分析](Doc/协议分析.md) | RPC 2.x、REST、WebSocket のワイヤー形式 |
| [パフォーマンスレポート](Doc/性能测试报告.md) | 公式 C# コネクターとの同一マシン基準テスト |
| [English README](README.md) | 英語版。同一バッチで保守 |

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