# NewLife.TDengine — pilote ADO.NET TDengine en C# pur

[![test](https://github.com/NewLifeX/NewLife.TDengine/actions/workflows/test.yml/badge.svg?branch=master)](https://github.com/NewLifeX/NewLife.TDengine/actions/workflows/test.yml)
![GitHub License](https://img.shields.io/github/license/NewLifeX/NewLife.TDengine?logo=github)
![NuGet Downloads](https://img.shields.io/nuget/dt/NewLife.TDengine?logo=nuget)
![NuGet](https://img.shields.io/nuget/v/NewLife.TDengine?logo=nuget)
![NuGet prerelease](https://img.shields.io/nuget/vpre/NewLife.TDengine?label=dev%20nuget&logo=nuget)
![platform](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-blue)
![TFM](https://img.shields.io/badge/TFM-6%20%28net45%20%E2%86%92%20net10.0%29-512BD4?logo=dotnet)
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
| .NET | `net45` / `net461` / `netstandard2.0` / `net6.0` / `net8.0` / `net10.0` |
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

L'écosystème NewLife est organisé en couches selon les dépendances ; chaque projet est versionné et publié indépendamment. La carte ci-dessous est reprise à l'identique dans tous les dépôts NewLife ; chaque projet renvoie à son dépôt de code et au paquet NuGet correspondant.

| Projet | Rôle | Téléchargements |
| --- | --- | --- |
| **Fondation** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Bibliothèque centrale de l'écosystème NewLife : fournit de manière unifiée journalisation, configuration, cache, réseau, sérialisation, ordonnancement et traçage APM, avec de hautes performances et des allocations réduites. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Intergiciel de données .NET hautes performances : compatible avec des dizaines de bases de données, il gère des tables uniques de dizaines de milliards de lignes grâce à ses caches multiniveaux, à son partitionnement automatique des tables et des bases et à ses requêtes fortement typées. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Bibliothèque de communication réseau .NET hautes performances : prend en charge les protocoles TCP/UDP et SRMP, avec des mesures sur une seule machine de 1,77 million de paquets par seconde (pps) et de 4 millions de connexions persistantes. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Framework unifié de communication à distance pour .NET : transporte RPC, diffusion en flux continu, transmission de commandes aux appareils et mises à jour automatiques via SRMP, HTTP et WebSocket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Framework de services multiplateforme pour applications .NET de longue durée : installe un programme comme service système et gère de manière unifiée son démarrage, son arrêt, sa supervision, son redémarrage et sa récupération automatique. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Collection de modèles dotnet new pour les projets NewLife : couvre les back-offices d'administration, WebApi, la couche de données, les tâches en arrière-plan, les démons système et les services réseau. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Stockage de données et messagerie** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Client Redis .NET hautes performances : latence de l'ordre de la microseconde, pool de connexions et files de messages intégrés ; compatible avec les services Redis d'Alibaba Cloud, de Tencent Cloud et de Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Client RocketMQ .NET entièrement managé : prend en charge les protocoles Remoting et gRPC, sans aucune dépendance tierce, et est compatible avec Apache RocketMQ ainsi qu'avec plusieurs services de messagerie cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Implémentation du protocole MQTT sans dépendance tierce : le même paquet fournit client et broker, couvre les versions 3.1 à 5.0 et intègre clustering, pontage et moteur de règles. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Base de données hybride en C# pur : fonctionne en mode embarqué ou en réseau ; un même moteur réunit données relationnelles, séries temporelles, files de messages et stockage clé-valeur, et la copie du dossier suffit pour la sauvegarde et la migration. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Pilote ADO.NET MySQL en C# pur et sans dépendance tierce : les écritures groupées en pipeline et l'asynchronisme de bout en bout améliorent le débit ; compatible avec XCode et EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Pilote ADO.NET TDengine en C# pur : choisit automatiquement REST, WebSocket ou RPC natif selon l'adresse ; les deux premiers ne nécessitent aucune bibliothèque native locale. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Pilote ADO.NET en C# pur et sans dépendance tierce : un seul paquet compatible avec PrestoDB et Trino, adapté en priorité à XCode et prenant en charge EF Core/EF6 en lecture seule. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web et systèmes distribués** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Infrastructure de développement rapide de back-offices pour .NET : il suffit de définir une entité pour obtenir un back-office doté de permissions utilisateurs et d'une API standard, avec SSO, serveur OAuth et gestion multi-locataires intégrés. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Habillage front-end Vue 3 + Element Plus pour Cube : une fois les contrôleurs et les métadonnées de champs définis côté backend, les pages CRUD sont directement utilisables ; prend en charge les surcharges locales et l'assemblage en micro-frontends. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Habillage front-end React 19 + Ant Design 6 pour Cube : génère listes et formulaires à partir des métadonnées de champs du backend ; associé à NewLife.Cube, il suffit d'ajouter les paquets pour obtenir un back-office complet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Réunit en une seule plateforme l'enregistrement et la découverte de services, la configuration, la supervision, la publication et la passerelle pour applications distribuées ; deux lignes de code dans l'application et un agent installé sur chaque nœud suffisent pour l'intégrer. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Plateforme de planification de tâches distribuées et de calcul de données en temps réel, 100 % .NET : découpe les tâches volumineuses en partitions parallèles et réessaie automatiquement en cas d'échec ; côté métier, il suffit d'écrire un seul Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA, interfaces et vision** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Bibliothèque de base d'IA open source pour .NET : l'interface unifiée IChatClient connecte 47 fournisseurs de modèles et fournit appels de fonctions, MCP, multimodalité et capacités multi-agents. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Système de chat Web standard open source et passerelle d'IA basés sur NewLife.AI : ils gèrent les dialogues multi-modèles ainsi que les compétences et la consommation, et peuvent être déployés de façon autonome ou intégrés à ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Bibliothèque fondamentale d'imagerie .NET entièrement managée : encodage et décodage de nombreux formats, traitement des pixels et rendu 2D sans composants graphiques système ; prend en charge NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Framework d'interface multiplateforme pour les HMI industriels, les tableaux de bord de supervision et la bureautique souveraine : entièrement managé, il fournit un arbre d'interface, la disposition, les styles et le routage des entrées, en privilégiant les ponts natifs et en se rabattant sur son propre rendu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Bibliothèque de compréhension visuelle pour .NET : convertit les pixels en résultats de texte, de codes-barres, d'objets et de visages, consultables et exploitables pour la décision, avec des moteurs de reconnaissance interchangeables. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Bibliothèque d'apprentissage automatique pour .NET dédiée aux données tabulaires et aux flux : transforme une table métier en modèle déployable en quatre étapes (extraction, entraînement, sauvegarde et prédiction) et réutilise des modèles entraînés ailleurs grâce à ONNX. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Industrie et IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Bibliothèque standard pour l'IoT : définit des interfaces de pilotes, un modèle d'appareils et des contrats de transport unifiés, découple les plateformes IoT des pilotes matériels et fournit des pilotes génériques pour le port série, TCP, HTTP, etc. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Bibliothèque du protocole Modbus pour les environnements industriels : rôles maître et esclave, 19 codes de fonction et transports TCP/UDP/RTU/ASCII pris en charge, avec fusion des adresses contiguës pour des acquisitions par lots. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Bibliothèque du protocole Siemens S7 : accès entièrement managé aux séries S7-200 à S7-1500, lecture et écriture des blocs DB et des zones d'entrées/sorties, simulateur d'automate programmable (PLC) intégré et utilisation possible comme pilote IoT standard. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Bibliothèque de protocoles pour les automates programmables Omron : FINS/TCP, FINS/UDP et HostLink couvrent les modèles Ethernet et série ; lecture et écriture des zones mémoire et supervision des équipements sans aucune dépendance tierce. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Bibliothèque de communication pour les automates programmables Mitsubishi : FxLinks en série et trames Ethernet MC et SLMP couvrent les séries FX, Q, iQ-R, etc. ; entièrement managée et sans dépendance à une bibliothèque à licence commerciale. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Pilote de communication pour automates programmables Schneider : s'appuie sur Modbus TCP pour interpréter les adresses natives %MW, %M, %I, %QW, etc. ; la lecture et l'écriture par tags ainsi que la conversion automatique des types masquent les détails du protocole. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Pilotes pour les protocoles OPC UA et OPC DA : unifient les deux types de serveurs OPC derrière une interface de lecture et d'écriture de points IoT, avec un code de qualité et un horodatage dans les résultats ; destinés au contrôle des procédés et à la collecte dans l'industrie manufacturière. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Pile de protocoles BACnet/IP pour l'automatisation des bâtiments : implémentation entièrement managée de la découverte d'équipements, de la lecture et de l'écriture de propriétés, de l'abonnement aux changements de valeur (COV) et du traitement des alarmes ; rôles client et serveur disponibles, utilisable comme pilote de plateforme IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Pile LoRaWAN complète, du serveur réseau au serveur applicatif : implémentée en C# pur, elle se connecte aux passerelles Semtech et assure l'activation OTAA/ABP, l'ordonnancement descendant de classe A/C et la persistance des données. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Plateforme IoT légère et passerelle de périphérie : collecte les données des équipements côté sud via les pilotes NewLife.IoT, les remonte et envoie les commandes côté nord via HTTP/MQTT ; peut servir de base à une plateforme personnalisée. | — |
| **Télématique embarquée** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Chaîne complète de localisation et de supervision de véhicules JT/T 808 : couvre les trois versions 2011/2013/2019 du protocole et plus de 70 corps de messages, avec passerelle TCP, administration Web et services de consommation des messages. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocole d'interconnexion des plateformes JT/T 809 : fournit les rôles client et serveur pour les plateformes de supervision des transports de niveaux supérieur et inférieur, avec chiffrement des liaisons et prise en charge des messages métier des versions 2011, 2013 et 2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Protocole de vidéo embarquée JT/T 1078 : analyse les flux RTP et les réencapsule en FLV/fMP4 ; fournit l'accès TCP/UDP, la diffusion en direct via HTTP/WebSocket et la lecture des enregistrements vidéo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Composants métier** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Bibliothèque open source de documents bureautiques pour .NET : lit et écrit de manière unifiée les formats Excel, Word, PPT, PDF, etc., sans aucune dépendance externe ; fournit à l'édition assistée par IA des instantanés de structure et des correctifs par points d'ancrage. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Bibliothèque de traitement audio multiplateforme pour .NET : privilégie une implémentation entièrement managée pour l'encodage et le décodage, le DSP, le prétraitement vocal, ainsi que la lecture et l'écriture de conteneurs ; la chaîne de signal est librement composable. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Bibliothèque vidéo .NET pour la surveillance IoT et la diffusion multimédia en temps réel : organise l'encodage et le décodage, les conteneurs et la diffusion de flux via une API au niveau des images ; couvre des scénarios vidéo comme ONVIF, GB/T 28181, etc. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | L'interface IMap unifie les services géographiques Baidu, AMap, Tencent, Tianditu, etc., avec conversion des coordonnées et disjoncteur multi-clés intégrés ; changer de fournisseur ne nécessite aucune modification du code métier. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Base de localisation d'adresses IPv4 côté serveur : la recherche dichotomique hors ligne sur un fichier mappé en mémoire évite de charger toute la table ; recherche en ligne optionnelle avec cache et mise à jour automatique du fichier de données. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Bibliothèque hors ligne des jours fériés chinois pour le suivi des présences, la planification des équipes et la facturation : intègre les congés et les jours de compensation des années écoulées, peut calculer les années futures et inclut le calendrier lunaire ainsi que les vingt-quatre termes solaires. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Outils et produits** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Boîte à outils hors ligne multiplateforme pour les développeurs et les équipes d'exploitation : génération de code, débogage des réseaux et des équipements industriels, chiffrement et déchiffrement, expressions régulières et traitement de texte, entre autres. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Bibliothèque de contrôle de l'ordre d'exécution des tests xUnit : permet de suivre l'ordre du code source ou de définir une priorité avec l'attribut TestOrder, afin que les tests qui dépendent les uns des autres s'exécutent dans l'ordre prévu. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Hôte de serveurs proxy : héberge dans un seul processus la redirection de ports NAT ainsi que les proxies HTTP direct et inverse ; installable comme service système, avec rechargement à chaud de la configuration et prise en charge de NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Plateforme Git auto-hébergée prête à l'emploi : dépôts publics et privés, permissions à deux niveaux (équipe et individu), navigation dans le code, revue Blame et audit des opérations intégrés. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Programme d'installation du runtime .NET capable de démarrer depuis un hôte plus ancien : choisit automatiquement la version LTS ou STS adaptée au système et l'installe en mode silencieux, y compris sur les anciennes versions de Windows et sous Linux. | — |

> Les badges correspondent au paquet NuGet principal de chaque projet ; pour OPC, les deux paquets UA et DA sont affichés côte à côte. Les autres paquets de thèmes, d'extensions et satellites sont répertoriés sur leurs pages NuGet. Les autres composants absents du tableau (extensions Office, pilotes de protocoles, habillages, etc.) sont disponibles dans l'[organisation NewLifeX](https://github.com/NewLifeX) et sur [newlifex.com](https://newlifex.com).

## Équipe

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

NewLife a été fondée en 2002. Depuis plus de vingt ans, l'équipe se consacre à l'écosystème technologique .NET, à l'IoT et à l'IA, et pilote près d'une centaine de projets open source, dont 48 projets principaux recensés dans la carte de l'écosystème. Sa devise : « l'apprentissage ne connaît pas l'ancienneté ; celui qui maîtrise devient maître ».

Les projets open source couvrent l'énergie, la logistique et la livraison express, la santé, l'électronique automobile, le contrôle industriel, l'éducation, le commerce électronique transfrontalier, la gestion d'entreprise, l'Internet, le big data et l'informatique souveraine, entre autres secteurs. Ils fournissent à ces industries des solutions matérielles et logicielles intégrées.

Les composants open source cumulent <!--nuget-total:start-->6.97M<!--nuget-total:end--> téléchargements sur NuGet (ensemble de l'écosystème, chiffres arrêtés en 2026-12).

Site web : https://newlifex.com · Organisation open source : https://github.com/NewLifeX · NuGet : https://www.nuget.org/profiles/newlife

<details>
<summary>Compte officiel WeChat : 智能大石头 (scannez pour suivre)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licence

Ce projet est distribué sous licence MIT. Voir [LICENSE](LICENSE) pour plus de détails.