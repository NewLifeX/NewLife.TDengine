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

**Inhalt**: Schnellstart · Verbindungsmodi · Funktionen · Datentypen · Kompatibilität · Dokumentation · Ökosystem-Karte · Team · Lizenz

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

## Ökosystem-Karte

NewLife ist ein geschichtetes Ökosystem unabhängig versionierter Open-Source-Projekte. Die folgende Karte wird wortgleich in allen NewLife-Repositories verwendet; jedes Projekt verlinkt auf sein Repository und sein primäres NuGet-Paket.

| Projekt | Funktion | Downloads |
| --- | --- | --- |
| **Grundlage** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Protokollierung, Konfiguration, Caching, Netzwerk, Serialisierung, Zeitplanung und APM-Tracing. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Daten-Middleware: einzelne Tabellen in der Größenordnung von zig Milliarden Zeilen, automatisches Sharding, Lese-/Schreibtrennung, über 10 Datenbanken. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Hochperformante Netzwerkbibliothek: 1,77 Mio. pps / 14,5 Gbps auf einer Maschine (TCP 1KB, 2026-10), 4 Mio. langlebige TCP-Verbindungen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Protokollkommunikation und RPC-Framework für Client/Server-Anwendungen und IoT-Geräte. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Installiert .NET-Anwendungen als Betriebssystem-Dienste: Windows-Dienste und Linux-systemd. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | `dotnet new`-Projektvorlagen für Konsole, Web, API, Dienst, Daten und IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Daten & Messaging** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Redis-Client mit Mikrosekunden-Latenz, Millionen Operationen pro Sekunde und integrierten Nachrichtenwarteschlangen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Vollständig verwalteter RocketMQ-Client für Apache RocketMQ und Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | MQTT-Client und -Server, einschließlich Alibaba Cloud IoT-Anbindung. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Hybriddatenbank in C#: eingebettet oder im Netzwerk, relational, Zeitreihen, Nachrichtenwarteschlange und KV in einem. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | MySql-Treiber und Hilfsschicht auf Basis des NewLife-Datenstacks. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Vollständig verwalteter TDengine-ADO.NET-Treiber mit REST-, WebSocket- und nativem RPC-Transport, ohne native Abhängigkeiten. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Reiner C#-ADO.NET-Treiber für Presto/Trino ohne Drittanbieter-Abhängigkeiten, mit XCode-ORM-Integration. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web & verteilt** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Schnelles Framework für Administrationsplattformen: Berechtigungen, SSO, OAuth-Server und CRUD-Gerüst. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Entkoppeltes Frontend-Beispiel für Cube: WebAPI-Backend mit Swagger sowie React-, Vue- und Blazor-Clients. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Verteilte Dienstplattform: Knotenverwaltung, APM, Konfigurationszentrum, Registry und Release-Center. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Plattform für verteilte Aufgaben und Echtzeit-Datenplanung mit Sharding, Wiederholungen und Backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **KI & Vision** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Einheitlicher Client für 46 LLM-Anbieter plus ChatAI, eine sofort einsatzbereite Web-Chat-Anwendung. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Vollständig verwaltete Imaging-Basis: Pixelmodell, Codec-Verträge, Zeichnen und Metadaten ohne native Abhängigkeiten. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Vision-Algorithmen: OCR, Barcodes, Objekterkennung und Gesichtserkennung auf Basis von NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Tabellarisches Machine Learning für .NET: Datenbanktabellen und Excel-Blätter werden zu einsatzfähigen Prognose- und Klassifikationsmodellen. | — |
| **Industrie & IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | IoT-Standardbibliothek mit Protokollverträgen und Geräteabstraktionen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Modbus-TCP/RTU/ASCII-Implementierung auf Basis von NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Siemens-SPS-Protokoll auf Basis von NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Omron-SPS-Protokoll auf Basis von NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Mitsubishi-Melsec-SPS-Protokoll auf Basis von NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Kommunikationstreiber für Schneider-SPS auf Basis von Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | OPC-Client für industriellen Datenzugriff. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet-Protokollstack für die Gebäudeautomation. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | LoRaWAN-Protokoll mit sehr niedrigem Energiebedarf für IoT-Fernverbindungen. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Leichtgewichtige Open-Source-IoT-Plattform mit Gateway- und Geräteverwaltung. | — |
| **Fahrzeugtelematik** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T-808-Fahrzeugortungsprotokoll: über 70 Nachrichtenkörper, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | JT/T-809-Plattform-zu-Plattform-Protokoll für Verkehrsbehörden. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T-1078-Fahrzeugvideo: RTP-Parsing, FLV/fMP4-Remuxing und Live-Streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Domänenkomponenten** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Ein Paket für Excel, Word, PPT, PDF und über 15 Dokumentformate. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Plattformübergreifendes Audio: Codecs, Geräte-I/O, DSP, Container und Streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Videocodecs, Containerformate, Frame-Verarbeitung und Streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Einheitliche Schnittstelle für Baidu, AMap, Tencent und Tianditu mit Geokodierung und Koordinatenumrechnung. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | IPv4-Geolokalisierung mit einer offline speichergemappten Datenbank und einer Online-API als Fallback. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Bibliothek zur Erkennung chinesischer Feiertage und Ausgleichstage mit integrierten Jahresdaten und Unterstützung für Mondfesttage, vollständig offline. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Werkzeuge & Produkte** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Entwickler-Toolbox: Netzwerk, serielle Schnittstelle, Krypto, Regex, Modbus und MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Erweiterungen für Unit-Tests: Testbasisklassen, datengesteuerte Tests und Hilfen für Dependency Injection. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Selbst gehostetes Git-Quellcode-Verwaltungssystem. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Installiert automatisch die passende .NET-Laufzeit, wenn es von einem älteren Host gestartet wird. | — |

> Die Badges zeigen das primäre Paket jedes Projekts; Theme-, Erweiterungs- und Satellitenpakete sind auf den jeweiligen NuGet-Seiten aufgeführt. Die hier nicht aufgeführten über 30 Pakete (FTP, Office-Erweiterungen, Protokolltreiber und mehr) sind in der [NewLifeX-Organisation](https://github.com/NewLifeX) und auf [newlifex.com](https://newlifex.com) verfügbar.

## Team

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

NewLife wurde 2002 gegründet und widmet sich seit mehr als zwei Jahrzehnten dem .NET- und IoT-Ökosystem, betreut fast 100 Open-Source-Projekte und liefert integrierte Hard- und Softwarelösungen für die Bereiche Energie, Logistik, Gesundheitswesen, Industrieautomation und Internet. Unser Leitspruch lautet „Lernen kennt kein Dienstalter – wer es beherrscht, wird zum Lehrmeister“.

Website: https://newlifex.com · Open-Source-Organisation: https://github.com/NewLifeX

<details>
<summary>WeChat-Offizieller Account: 智能大石头 (zum Folgen scannen)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Lizenz

Dieses Projekt steht unter der MIT-Lizenz. Weitere Informationen findest du in [LICENSE](LICENSE).