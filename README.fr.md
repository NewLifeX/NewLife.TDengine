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

**Sommaire** : Démarrage rapide · Modes de connexion · Fonctionnalités · Types de données · Compatibilité · Documentation · Carte de l'écosystème · Équipe · Licence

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

## Carte de l'écosystème

NewLife est un écosystème en couches de projets open source versionnés indépendamment. La carte ci-dessous est reprise à l'identique par tous les dépôts NewLife ; chaque projet renvoie à son dépôt et à son paquet NuGet principal.

| Projet | Rôle | Téléchargements |
| --- | --- | --- |
| **Fondation** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Journalisation, configuration, cache, réseau, sérialisation, ordonnancement et traçage APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Intergiciel de données : tables uniques à l'échelle de dizaines de milliards, partitionnement automatique, séparation lecture/écriture et plus de 10 bases de données. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Bibliothèque réseau hautes performances : 1,77 M pps / 14,5 Gbps sur une machine (TCP 1KB, 2026-10), 4 M connexions TCP persistantes. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Communication protocolaire et framework RPC pour applications client/serveur et appareils IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Installe des applications .NET comme démons système : services Windows et systemd Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Modèles de projet `dotnet new` pour console, web, API, service, données et IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Données et messagerie** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Client Redis avec une latence en microsecondes, des millions d'opérations/s et des files de messages intégrées. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Client RocketMQ entièrement managé pour Apache RocketMQ et Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Client et serveur MQTT, y compris la connectivité Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Base de données hybride en C# : embarquée ou en réseau, relationnelle, séries temporelles, file de messages et KV réunis. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Pilote et couche d'assistance MySql construits sur la pile de données NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Pilote ADO.NET TDengine entièrement managé, avec transports REST, WebSocket et RPC natif, sans dépendance native. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Pilote ADO.NET Presto/Trino en C# pur, sans dépendance tierce et avec intégration à XCode ORM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web et distribué** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Framework rapide de plateforme d'administration : permissions, SSO, serveur OAuth et échafaudage CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Exemple découplé pour Cube : backend WebAPI avec Swagger et clients React, Vue et Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Plateforme de services distribués : gestion des nœuds, APM, centre de configuration, registre et centre de publication. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Plateforme de tâches distribuées et d'ordonnancement de données en temps réel avec partitionnement, reprises et backfill. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA et vision** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Client unifié pour 46 fournisseurs de LLM, plus ChatAI, une application web de chat prête à l'emploi. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Base d'imagerie entièrement managée : modèle de pixels, contrats de codec, dessin et métadonnées sans dépendance native. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Algorithmes de vision : OCR, codes-barres, détection d'objets et reconnaissance faciale au-dessus de NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Apprentissage automatique tabulaire pour .NET : transformez des tables de base de données et des feuilles Excel en modèles de prévision et de classification déployables. | — |
| **Industriel et IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Bibliothèque standard IoT définissant les contrats de protocole et les abstractions d'appareils. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Implémentation Modbus TCP/RTU/ASCII au-dessus de NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Protocole pour automate Siemens au-dessus de NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Protocole pour automate Omron au-dessus de NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Protocole pour automate Mitsubishi Melsec au-dessus de NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Pilote de communication pour automates Schneider basé sur Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Client OPC pour l'accès aux données industrielles. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Pile de protocoles BACnet pour l'automatisation des bâtiments. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Protocole LoRaWAN à très faible consommation pour la connectivité IoT longue portée. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Plateforme IoT open source légère avec gestion des passerelles et des appareils. | — |
| **Télématique embarquée** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Protocole de positionnement de véhicules JT/T 808 : plus de 70 corps de message, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocole plateforme à plateforme JT/T 809 pour les autorités de transport. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Vidéo embarquée JT/T 1078 : analyse RTP, remuxage FLV/fMP4 et diffusion en direct. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Composants métier** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Un seul paquet pour Excel, Word, PPT, PDF et plus de 15 formats de documents. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Audio multiplateforme : codecs, E/S d'appareils, DSP, conteneurs et streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Codecs vidéo, formats de conteneurs, traitement des images et streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Interface unifiée pour Baidu, AMap, Tencent et Tianditu avec géocodage et conversion de coordonnées. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Géolocalisation IPv4 avec une base de données hors ligne mappée en mémoire et une API en ligne en secours. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Bibliothèque d'identification des jours fériés chinois et des jours de compensation, avec données annuelles intégrées et prise en charge des fêtes lunaires, entièrement hors ligne. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Outils et produits** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Boîte à outils du développeur : réseau, port série, cryptographie, regex, Modbus et MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Extensions pour tests unitaires : classes de base, tests pilotés par les données et aides à l'injection de dépendances. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Système de gestion de code source Git auto-hébergé. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Installe automatiquement le runtime .NET correspondant lorsqu'il est lancé depuis un hôte plus ancien. | — |

> Les badges indiquent le paquet principal de chaque projet ; les paquets de thèmes, d'extensions et satellites sont répertoriés sur leurs pages NuGet. Les plus de 30 paquets non listés ici (FTP, extensions Office, pilotes de protocoles, etc.) sont disponibles dans l'[organisation NewLifeX](https://github.com/NewLifeX) et sur [newlifex.com](https://newlifex.com).

## Équipe

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

NewLife a été fondée en 2002 et œuvre depuis plus de deux décennies dans l'écosystème .NET et IoT, maintient près de 100 projets open source et fournit des solutions matérielles et logicielles intégrées aux secteurs de l'énergie, de la logistique, de la santé, du contrôle industriel et d'Internet. Notre devise : « l'apprentissage ne connaît pas l'ancienneté — celui qui maîtrise devient maître ».

Site web : https://newlifex.com · Organisation open source : https://github.com/NewLifeX

<details>
<summary>Compte officiel WeChat : 智能大石头 (scannez pour suivre)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licence

Ce projet est distribué sous licence MIT. Voir [LICENSE](LICENSE) pour plus de détails.