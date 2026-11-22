# NewLife.TDengine — reiner C#-ADO.NET-Treiber für TDengine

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [한국어](README.ko.md) | [العربية](README.ar.md)
<!-- lang:end -->

**NewLife.TDengine** ist ein vollständig in C# implementierter ADO.NET-Treiber für TDengine aus dem NewLife-Team. Das Transportprotokoll wird aus der Server-URI gewählt: `http://` nutzt die REST-API, `ws://` nutzt WebSocket und `tcp://` das klassische native RPC-Protokoll. REST und WebSocket laufen über **taosAdapter** (Port 6041) und benötigen keine native Bibliothek; natives RPC richtet sich an **TDengine 2.x**. Das Paket steht unter MIT-Lizenz, unterstützt `net45` bis `net11.0` und integriert sich über `DbProviderFactory` in die NewLife-Datenplattform.

**Inhalt**: Schnellstart · Verbindungsmodi · Funktionen · Datentypen · Kompatibilität · Dokumentation · Ökosystem · Team · Lizenz

## Schnellstart

### Installation

```bash
dotnet add package NewLife.TDengine
```

### Verbindungsmodi

Der Verbindungsmodus ergibt sich aus dem Präfix der Serveradresse, ohne zusätzliche Konfiguration:

| URI | Modus | Standardport | taosAdapter nötig | Geeignet für |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | Ja | Einfache Abfragen, Verwaltung, versionsübergreifender Zugriff |
| `ws://host` | WebSocket | 6041 | Ja | Empfohlen: SQL und binäre Ergebnisblöcke |
| `tcp://host` | Natives RPC 2.x | 6030 | Nein | Altes TDengine 2.x (nur Handshake und Version) |

Ohne Schema wird `tcp://` angenommen; `https://` und `wss://` verwenden standardmäßig Port 443.

### ADO.NET-Beispiel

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

### TdClient-Beispiel

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## Warum NewLife.TDengine

- **REST und WebSocket vollständig verwaltet**: kein `taos.dll` und kein passender C-Client auf dem Anwendungsserver.
- **Eine API, drei Transporte**: nur das URI-Schema ändern, um zwischen REST, WebSocket und nativem RPC zu wechseln.
- **Automatische Schemaerkennung**: `http://`, `ws://` und `tcp://` werden mit sinnvollen Standardports erkannt.
- **Klare Diagnose**: bei Verbindungsfehlern wird auf taosAdapter und Port 6041 hingewiesen.
- **NewLife-Ökosystem**: implementiert `DbProviderFactory`, damit XCode und andere ADO.NET-Nutzer direkt anbinden können.
- **MIT-Lizenz**: geeignet für kommerzielle Projekte und Beschaffungsumgebungen.

### Leistung und Vergleich

Die folgenden Werte stammen aus einem Benchmark auf derselben Maschine gegen den offiziellen C#-Connector (`TDengine.Connector`, `protocol=WebSocket`) (BenchmarkDotNet ShortRun, TDengine 3.3.6.13, November 2026; Server in einer lokalen Linux-VM). Der Native-Modus des offiziellen Connectors ist nicht Teil dieses Vergleichs. Die Ergebnisse hängen von Hardware, Netzwerk und Datenverteilung ab und dienen nur als Orientierung; Methodik und Rohdaten stehen im [Leistungsbericht](Doc/性能测试报告.md).

| Szenario | NewLife.TDengine | Offizieller C#-Connector |
|----------|------------------|--------------------------|
| Einfügen von 1 / 1.000 Zeilen | 0.56 / 3.84 ms, 3.4 / 247 KB allokiert | 0.61 / 4.35 ms, 10.1 / 321 KB allokiert |
| 1.000 Zeilen im Line-Protocol einfügen | 2.80 ms, 204 KB allokiert | Kein entsprechender ADO.NET-Einstiegspunkt |
| Scan über 1 Mio. Zeilen | 304 ms, 45.2 MB allokiert | 327 ms, 169.7 MB allokiert |
| Alle Spalten von 100.000 Zeilen lesen (Entity-Mapping) | 49.9 ms, 7.65 MB allokiert | 57.8 ms, 41.1 MB allokiert |
| Punktabfrage mit wiederverwendeter Verbindung | 2.04 ms, 4.93 KB allokiert | 1.80 ms, 15.79 KB allokiert |
| Punktabfrage mit Verbindung pro Befehl | 2.32 ms, 12.8 KB allokiert | 4.26 ms, 68.7 KB allokiert |
| Punktabfrage über 8 Verbindungen parallel | 4.5k Vorgänge/s, 4.81 MB allokiert | 5.1k Vorgänge/s, 12.38 MB allokiert |

Insgesamt sind Schreiben, Massenlesen, Entity-Mapping-Lesen und Verbindungen pro Befehl gleich schnell oder schneller und benötigen deutlich weniger Allokationen. Punktabfragen auf einer Verbindung und parallele Punktabfragen sind etwa 11–13% langsamer, verbrauchen aber weiterhin weniger Speicher. Aggregationen und Zeitfensterabfragen werden vom Server bestimmt und sind etwa gleich.

Die Treiber ergänzen sich, statt sich zu ersetzen:

| Aspekt | NewLife.TDengine | Offizieller C#-Connector |
|--------|------------------|--------------------------|
| Verbindung | REST, WebSocket (`/ws`, Rückfall auf `/rest/ws`), Legacy-RPC 2.x; vollständig verwaltet | Native (Standard) und WebSocket; Native erfordert die TDengine-Clientbibliothek |
| Parameter | Benannte/positionelle Parameter auf Clientseite | Serverseitige STMT2-Parameterbindung |
| Datenadapter | `DbDataAdapter.Fill` und `GetSchemaTable()` | Die ADO.NET-Factory stellt keinen `DbDataAdapter` bereit |
| Verbindungspool | WebSocket-Sitzungspool standardmäßig aktiv; unterstützt Failover, automatische Wiederverbindung und Lese-/Schreibzeitlimits | Kein Pool auf ADO.NET-Ebene; jedes Öffnen führt einen neuen Handshake aus |
| Datenabonnement | TMQ nicht implementiert | TMQ unterstützt |

Der offizielle Connector ist die bessere Wahl für direkten Native-Zugriff auf taosd (ohne taosAdapter), STMT2-Bindung oder TMQ-Abonnements. Dieser Treiber ist die bessere Wahl für vollständig verwaltete Bereitstellung, reine HTTP-Umgebungen und ADO.NET/ORM-Integration wie XCode und Cube. Die vollständige Fähigkeitsmatrix steht in der [Wettbewerbsanalyse](Doc/竞品分析.md).

## Funktionen

| Funktion | Beschreibung |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| REST-Transport | `POST /rest/sql[/db]`, Basic- und Bearer-Authentifizierung |
| WebSocket-Transport | Natives `/ws`-Protokoll mit Rückfall auf `/rest/ws`; JSON-Abfragen und binäre Ergebnisblöcke |
| Klassisches natives RPC | TDengine 2.x Handshake und Versionsabfrage |
| Parameter | Clientseitige Ersetzung mit Escaping, Zeit, Boolean und Byte-Arrays |
| Typzuordnung | BOOL, Ganzzahlen, Gleitkomma, BINARY, NCHAR, TIMESTAMP, JSON, VARBINARY, DECIMAL, BLOB, GEOMETRY |
| Asynchron | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| ORM-Integration | `GetSchemaTable()` und `DbDataAdapter.Fill` |
| Verbindungspool | WebSocket-Sitzungspool (`Pooling`, `PoolIdleTimeout`, `ClearPool`) |
| Verbindungsstabilität | Failover über mehrere Adressen, automatische Wiederverbindung, Lese-/Schreibzeitlimits, Befehlszeitlimit/-abbruch und Transportkomprimierung |
| Schemaless-Schreiben | `WriteSchemalessAsync` mit Line Protocol, Telnet und JSON |
| STMT2-Vorbereitung | `TdPreparedStatement.PrepareAsync`; die Ausführung der Bindung wartet auf einen serverseitigen Fix |
| Transaktionen | TDengine unterstützt keine Transaktionen; `BeginTransaction` wirft `NotSupportedException` |
| Mehrsprachige Doku | 11 README-Sprachen und generierte NuGet-README |

## Datentypen

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal` (bei Überlauf als Zeichenkette) |

## Kompatibilität

| Element | Unterstützung |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
| TDengine 3.x | REST und WebSocket über taosAdapter |
| TDengine 2.x | Nativer RPC-Handshake und Versionsabfrage (vollständiges SQL nicht implementiert) |
| taosAdapter | Für REST/WebSocket erforderlich; im TDengine-Serverpaket enthalten |
| Native Abhängigkeiten | Keine für REST/WebSocket |
| Transaktionen | Nicht unterstützt |
| Schemaless-Schreiben | Line Protocol, Telnet und JSON über WebSocket |
| STMT2 | Vorbereitung verfügbar; Ausführung der Bindung wartet auf einen Fix in taosAdapter 3.3.6.13 |
| TMQ | Nicht implementiert |
| AOT / Trimming | Mit NativeAOT für REST und WebSocket per Smoke-Test geprüft |

## Weiterführende Dokumentation

| Dokument | Beschreibung |
|----------|-------------|
| [Anforderungen](Doc/需求文档.md) | Vision, Module, Umfang und Zurückgestelltes |
| [Funktionsliste](Doc/功能清单.md) | Status von Implementierung, Tests und Kommentaren |
| [Architektur](Doc/架构设计.md) | Schichten, Transporte, Diagramme und Entscheidungen |
| [Wettbewerbsanalyse](Doc/竞品分析.md) | Offizielle und Community-Treiber im Vergleich |
| [Protokollanalyse](Doc/协议分析.md) | Formate von RPC 2.x, REST und WebSocket |
| [Leistungsbericht](Doc/性能测试报告.md) | Benchmark auf derselben Maschine gegen den offiziellen C#-Connector |
| [Englische README](README.md) | Englische Dokumentation, im selben Lauf gepflegt |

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