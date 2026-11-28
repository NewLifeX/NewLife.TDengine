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

**目次**: クイックスタート · 接続モード · 機能 · データ型 · 互換性 · 関連ドキュメント · エコシステムマップ · 新生命開発チーム · ライセンス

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

## エコシステムマップ

NewLife は、独立したバージョン管理を行うオープンソースプロジェクトの階層型エコシステムです。以下のマップはすべての NewLife リポジトリで逐語的に同一の内容を共有しており、各プロジェクトはコードリポジトリと主要な NuGet パッケージにリンクしています。

| プロジェクト | 概要 | ダウンロード数 |
| --- | --- | --- |
| **基盤** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | ログ、構成、キャッシュ、ネットワーク、シリアライズ、スケジューリング、APM トレーシング。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | データミドルウェア：単一テーブルで数百億件級、自動シャーディング、読み書き分離、10 種類以上のデータベースに対応。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | 高性能ネットワークライブラリ：単一マシンで 177 万 pps、14.5 Gbps（TCP 1KB、2026-10 実測）、400 万 Tcp 長接続。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | CS アプリケーションと IoT デバイス向けのプロトコル通信と RPC フレームワーク。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | .NET アプリケーションを OS デーモンとしてインストール：Windows サービスと Linux systemd。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | コンソール、Web、API、サービス、データ、IoT 向けの `dotnet new` プロジェクトテンプレート。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **データとメッセージング** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | マイクロ秒級の遅延、数百万 ops/s のスループット、メッセージキュー内蔵の Redis クライアント。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Apache RocketMQ と Alibaba Cloud Message Queue に対応した純マネージド RocketMQ クライアント。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | MQTT クライアントとサーバー。Alibaba Cloud IoT への接続を含みます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | C# 製ハイブリッドデータベース：組み込み/ネットワークの両モード、リレーショナル、時系列、メッセージキュー、KV を 1 つに。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | NewLife データスタック上に構築された MySql ドライバーとヘルパー層。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | 純マネージド TDengine ADO.NET ドライバー。REST、WebSocket、ネイティブ RPC の 3 方式に対応し、ネイティブ依存はありません。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | 純粋な C# 製 Presto/Trino ADO.NET ドライバー。サードパーティ依存がなく、XCode ORM と統合できます。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web と分散** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | 高速管理プラットフォームフレームワーク：権限、SSO、OAuth サーバー、CRUD スキャフォールディング。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Cube のフロントエンド分離サンプル。WebAPI バックエンド + Swagger と React/Vue/Blazor クライアント。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | 分散サービスプラットフォーム：ノード管理、APM、構成センター、登録センター、リリースセンター。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | シャーディング、リトライ、バックフィルに対応した分散タスクとリアルタイムデータのスケジューリングプラットフォーム。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI とビジョン** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | 46 社の LLM プロバイダーに統一接続するクライアントと、すぐに使える Web チャットアプリ ChatAI。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | 純マネージド画像基盤ライブラリ。ピクセルモデル、コーデック契約、描画、メタデータを提供し、ネイティブ依存はありません。 | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | 画像認識アルゴリズムライブラリ。OCR、バーコード、物体検出、顔認識を NewLife.Imaging 上に構築します。 | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | .NET 向け表形式の機械学習。データベースのテーブルや Excel を、デプロイ可能な予測・分類モデルに変換します。 | — |
| **産業と IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | プロトコル契約とデバイス抽象を定義する IoT 標準ライブラリ。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | NewLife.IoT 上に実装された Modbus TCP/RTU/ASCII。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | NewLife.IoT 上に実装されたシーメンス PLC プロトコル。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | NewLife.IoT 上に実装されたオムロン PLC プロトコル。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | NewLife.IoT 上に実装された三菱 Melsec PLC プロトコル。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Modbus TCP を基盤とするシュナイダー PLC 通信用ドライバー。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | 産業データアクセス向けの OPC クライアント。 | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet ビル管理プロトコルスタック。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | 超低消費電力の広域 IoT 通信用プロトコル LoRaWAN。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | ゲートウェイとデバイス管理を備えた軽量なオープンソース IoT プラットフォーム。 | — |
| **車載テレマティクス** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 車両位置情報プロトコル：70 以上のメッセージボディ、2011/2013/2019 に対応。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | 運輸管理部門向けの JT/T 809 プラットフォーム間プロトコル。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 車載ビデオ：RTP 解析、FLV/fMP4 リマックス、ライブ配信。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **ドメインコンポーネント** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Excel、Word、PPT、PDF など 15 以上のドキュメント形式を 1 パッケージで。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | クロスプラットフォーム音声：コーデック、デバイス IO、DSP、コンテナ、ストリーミング。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | ビデオコーデック、コンテナ形式、フレーム処理、ストリーミング。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | 百度地図、高徳地図、テンセント地図、天地図を統一インターフェイス化。ジオコーディングと座標変換に対応。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | IPv4 位置情報：オフラインのメモリマップデータベースとオンライン API のフォールバック。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | 中国の祝日と振替休日を判定するライブラリ。年中の祝日データを内蔵し、旧暦の祝日にも対応、完全オフラインで動作します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **ツールと製品** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | 開発者向けツールボックス：ネットワーク、シリアルポート、暗号化、正規表現、Modbus、MQTT。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | 単体テスト拡張ライブラリ。テスト基底クラス、データドリブンテスト、依存性注入の補助を提供します。 | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | セルフホスト型 Git ソースコード管理システム。 | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | 古いホストから起動した際に対応する .NET ランタイムを自動インストールします。 | — |

> バッジは各プロジェクトの主要パッケージを示します。テーマ、拡張、サテライトパッケージは各 NuGet ページを参照してください。ここに記載していない 30 以上のパッケージ（FTP、Office 拡張、各種プロトコルドライバーなど）は [NewLifeX 組織](https://github.com/NewLifeX) と [newlifex.com](https://newlifex.com) で公開しています。

## 新生命開発チーム

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

新生命チームは 2002 年に設立され、20 年以上にわたり .NET と IoT の技術エコシステムに注力し、100 近いオープンソースプロジェクトを維持しながら、電力、物流、医療、産業制御、インターネットなどの業界にソフトウェアとハードウェアを一体化したソリューションを提供しています。「学問に先後なし、達する者が師である」を信条としています。

ウェブサイト：https://newlifex.com · オープンソース組織：https://github.com/NewLifeX

<details>
<summary>WeChat 公式アカウント：智能大石头（スキャンしてフォロー）</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## ライセンス

本プロジェクトは MIT ライセンスです。詳細は [LICENSE](LICENSE) を参照してください。