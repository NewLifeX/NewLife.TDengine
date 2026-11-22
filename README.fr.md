# NewLife.TDengine — pilote ADO.NET TDengine en C# pur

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [한국어](README.ko.md) | [العربية](README.ar.md)
<!-- lang:end -->

**NewLife.TDengine** est un pilote ADO.NET TDengine entièrement écrit en C# par l'équipe NewLife. Le transport est choisi à partir de l'URI du serveur : `http://` utilise l'API REST, `ws://` utilise WebSocket et `tcp://` le protocole RPC natif historique. REST et WebSocket passent par **taosAdapter** (port 6041) et ne nécessitent aucune bibliothèque native ; le RPC natif cible **TDengine 2.x**. Le paquet est sous licence MIT, cible `net45` à `net11.0` et s'intègre à l'écosystème de données NewLife via `DbProviderFactory`.

**Sommaire** : Démarrage rapide · Modes de connexion · Fonctionnalités · Types de données · Compatibilité · Documentation · Écosystème · Équipe · Licence

## Démarrage rapide

### Installation

```bash
dotnet add package NewLife.TDengine
```

### Modes de connexion

Le mode de connexion est déduit du préfixe de l'adresse du serveur, sans configuration supplémentaire :

| URI | Mode | Port par défaut | taosAdapter requis | Cas d'usage |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | Oui | Requêtes simples, administration, accès inter-versions |
| `ws://host` | WebSocket | 6041 | Oui | Recommandé : SQL et blocs de résultats binaires |
| `tcp://host` | RPC natif 2.x | 6030 | Non | TDengine 2.x historique (connexion et version) |

Sans schéma, `tcp://` est utilisé ; `https://` et `wss://` utilisent le port 443 par défaut.

### Exemple ADO.NET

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

### Exemple TdClient

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## Pourquoi NewLife.TDengine

- **REST et WebSocket entièrement managés** : pas de `taos.dll` ni de client C à versionner sur le serveur applicatif.
- **Une API, trois transports** : changez seulement le schéma de l'URI pour passer de REST à WebSocket ou au RPC natif.
- **Détection automatique du schéma** : `http://`, `ws://` et `tcp://` sont reconnus avec des ports par défaut pertinents.
- **Diagnostic clair** : en cas d'échec, le message invite à démarrer taosAdapter et à vérifier le port 6041.
- **Intégration NewLife** : implémente `DbProviderFactory`, donc XCode et les autres consommateurs ADO.NET peuvent l'utiliser.
- **Licence MIT** : adapté aux projets commerciaux et aux environnements souverains.

### Performances et comparaison

Les chiffres ci-dessous proviennent d'un test sur la même machine face au connecteur C# officiel (`TDengine.Connector`, `protocol=WebSocket`) (BenchmarkDotNet ShortRun, TDengine 3.3.6.13, novembre 2026 ; serveur dans une VM Linux locale). Le mode Native du connecteur officiel ne fait pas partie de cette comparaison. Les résultats dépendent du matériel, du réseau et de la distribution des données et ne sont donc qu'indicatifs ; la méthode complète et les données brutes figurent dans le [rapport de performance](Doc/性能测试报告.md).

| Scénario | NewLife.TDengine | Connecteur C# officiel |
|----------|------------------|------------------------|
| Insertion de 1 / 1000 lignes | 0.56 / 3.84 ms, 3.4 / 247 Ko alloués | 0.61 / 4.35 ms, 10.1 / 321 Ko alloués |
| Insertion de 1000 lignes en line protocol | 2.80 ms, 204 Ko alloués | Pas d'entrée équivalente au niveau ADO.NET |
| Balayage de 1 million de lignes | 304 ms, 45.2 Mo alloués | 327 ms, 169.7 Mo alloués |
| Lecture de toutes les colonnes de 100 000 lignes (mapping d'entités) | 49.9 ms, 7.65 Mo alloués | 57.8 ms, 41.1 Mo alloués |
| Requête ponctuelle avec connexion réutilisée | 2.04 ms, 4.93 Ko alloués | 1.80 ms, 15.79 Ko alloués |
| Requête ponctuelle avec une connexion par commande | 2.32 ms, 12.8 Ko alloués | 4.26 ms, 68.7 Ko alloués |
| Requête ponctuelle avec 8 connexions en parallèle | 4.5k op/s, 4.81 Mo alloués | 5.1k op/s, 12.38 Mo alloués |

Globalement, l'écriture, la lecture en masse, la lecture avec mapping d'entités et la connexion par commande sont égales ou plus rapides, avec beaucoup moins d'allocations. Les requêtes ponctuelles sur une connexion unique et en parallèle sont environ 11 à 13 % plus lentes, mais consomment toujours moins de mémoire. Les agrégations et les requêtes par fenêtre temporelle sont déterminées par le serveur et sont à peu près équivalentes.

Les deux pilotes sont complémentaires plutôt que concurrents :

| Aspect | NewLife.TDengine | Connecteur C# officiel |
|--------|------------------|------------------------|
| Connexion | REST, WebSocket (`/ws` avec repli sur `/rest/ws`) et RPC 2.x hérité ; entièrement managé | Native (par défaut) et WebSocket ; le mode Native nécessite la bibliothèque cliente TDengine |
| Paramètres | Paramètres nommés/positionnels côté client | Liaison de paramètres STMT2 côté serveur |
| Adaptateur de données | `DbDataAdapter.Fill` et `GetSchemaTable()` | La fabrique ADO.NET ne fournit pas `DbDataAdapter` |
| Pool de connexions | Pool de sessions WebSocket activé par défaut ; prend aussi en charge la bascule, la reconnexion automatique et les délais de lecture/écriture | Pas de pool au niveau ADO.NET ; chaque ouverture effectue une nouvelle poignée de main |
| Abonnement aux données | TMQ non implémenté | TMQ pris en charge |

Le connecteur officiel est le meilleur choix pour un accès Native direct à taosd (sans taosAdapter), une liaison STMT2 ou des abonnements TMQ. Ce pilote est le meilleur choix pour un déploiement entièrement managé, des environnements HTTP uniquement et une intégration ADO.NET/ORM comme XCode et Cube. La matrice complète des capacités se trouve dans l'[analyse concurrentielle](Doc/竞品分析.md).

## Fonctionnalités

| Fonction | Description |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| Transport REST | `POST /rest/sql[/db]`, authentification Basic et Bearer |
| Transport WebSocket | Protocole natif `/ws` avec repli sur `/rest/ws` ; requêtes JSON et blocs de résultats binaires |
| RPC natif historique | Connexion TDengine 2.x et requête de version |
| Paramètres | Substitution côté client avec échappement, dates, booléens et tableaux d'octets |
| Types | BOOL, entiers, flottants, BINARY, NCHAR, TIMESTAMP, JSON, VARBINARY, DECIMAL, BLOB, GEOMETRY |
| Asynchrone | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| Intégration ORM | `GetSchemaTable()` et `DbDataAdapter.Fill` |
| Pool de connexions | Pool de sessions WebSocket (`Pooling`, `PoolIdleTimeout`, `ClearPool`) |
| Résistance des connexions | Bascule multi-adresses, reconnexion automatique, délais de lecture/écriture, délai/annulation des commandes et compression du transport |
| Écriture Schemaless | `WriteSchemalessAsync` avec line protocol, Telnet et JSON |
| Préparation STMT2 | `TdPreparedStatement.PrepareAsync` ; l'exécution de la liaison attend un correctif côté serveur |
| Transactions | Non prises en charge par TDengine ; `BeginTransaction` lève `NotSupportedException` |
| Documentation multilingue | 11 langues de README et README NuGet généré |

## Types de données

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal` (chaîne en cas de dépassement) |

## Compatibilité

| Élément | Prise en charge |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
| TDengine 3.x | REST et WebSocket via taosAdapter |
| TDengine 2.x | Connexion RPC native et requête de version (SQL complet non implémenté) |
| taosAdapter | Requis pour REST/WebSocket ; fourni avec le serveur TDengine |
| Dépendances natives | Aucune pour REST/WebSocket |
| Transactions | Non prises en charge |
| Écriture Schemaless | Line protocol, Telnet et JSON via WebSocket |
| STMT2 | Préparation disponible ; l'exécution de la liaison attend un correctif dans taosAdapter 3.3.6.13 |
| TMQ | Non implémenté |
| AOT / trimming | Testé avec NativeAOT pour REST et WebSocket |

## Documentation associée

| Document | Description |
|----------|-------------|
| [Exigences](Doc/需求文档.md) | Vision, modules, périmètre et reports |
| [Liste des fonctions](Doc/功能清单.md) | État implémentation, tests et commentaires |
| [Architecture](Doc/架构设计.md) | Couches, transports, diagrammes et décisions |
| [Analyse concurrentielle](Doc/竞品分析.md) | Connecteurs officiels et communautaires |
| [Analyse du protocole](Doc/协议分析.md) | Formats RPC 2.x, REST et WebSocket |
| [Rapport de performance](Doc/性能测试报告.md) | Test comparatif sur la même machine face au connecteur C# officiel |
| [README anglais](README.md) | Documentation anglaise maintenue dans le même lot |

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