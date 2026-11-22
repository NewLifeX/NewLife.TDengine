# NewLife.TDengine — управляемый драйвер ADO.NET для TDengine на чистом C#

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [한국어](README.ko.md) | [العربية](README.ar.md)
<!-- lang:end -->

**NewLife.TDengine** — это драйвер ADO.NET для TDengine, полностью написанный на C# командой NewLife. Транспорт выбирается по URI сервера: `http://` использует REST API, `ws://` — WebSocket, `tcp://` — устаревший native RPC. REST и WebSocket работают через **taosAdapter** (порт 6041) и не требуют native-библиотеки; native RPC предназначен для **TDengine 2.x**. Пакет распространяется по лицензии MIT, поддерживает `net45`–`net11.0` и интегрируется с данными NewLife через `DbProviderFactory`.

**Содержание**: Быстрый старт · Режимы подключения · Возможности · Типы данных · Совместимость · Документация · Экосистема · Команда · Лицензия

## Быстрый старт

### Установка

```bash
dotnet add package NewLife.TDengine
```

### Режимы подключения

Режим подключения определяется префиксом адреса сервера, дополнительная настройка не нужна:

| URI | Режим | Порт по умолчанию | Нужен taosAdapter | Для чего |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | Да | Простые запросы, администрирование, доступ между версиями |
| `ws://host` | WebSocket | 6041 | Да | Рекомендуется: SQL и бинарные блоки результатов |
| `tcp://host` | Native RPC 2.x | 6030 | Нет | Устаревший TDengine 2.x (только подключение и версия) |

Если схема не указана, используется `tcp://`; для `https://` и `wss://` порт по умолчанию — 443.

### Пример ADO.NET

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

### Пример TdClient

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## Почему NewLife.TDengine

- **REST и WebSocket полностью управляемые**: на сервере приложений не нужны `taos.dll` и точное совпадение версии C-клиента.
- **Один API — три транспорта**: достаточно изменить схему URI, чтобы перейти между REST, WebSocket и native RPC.
- **Автоопределение схемы**: `http://`, `ws://` и `tcp://` распознаются автоматически с разумными портами по умолчанию.
- **Понятная диагностика**: при ошибке подключения предлагается запустить taosAdapter и проверить порт 6041.
- **Интеграция с NewLife**: реализован `DbProviderFactory`, поэтому XCode и другие потребители ADO.NET могут использовать драйвер напрямую.
- **Лицензия MIT**: подходит для коммерческих проектов и сред импортозамещения.

### Производительность и сравнение

Приведённые ниже данные получены при сравнении с официальным коннектором C# (`TDengine.Connector`, `protocol=WebSocket`) на одной машине (BenchmarkDotNet ShortRun, TDengine 3.3.6.13, ноябрь 2026 г.; сервер работает в локальной виртуальной машине Linux). Режим Native официального коннектора в это сравнение не входит. Результаты зависят от оборудования, сети и распределения данных и приведены для ориентира; полная методика и исходные данные — в [отчёте о производительности](Doc/性能测试报告.md).

| Сценарий | NewLife.TDengine | Официальный коннектор C# |
|----------|------------------|--------------------------|
| Вставка 1 / 1000 строк | 0.56 / 3.84 мс, выделено 3.4 / 247 КБ | 0.61 / 4.35 мс, выделено 10.1 / 321 КБ |
| Вставка 1000 строк в line protocol | 2.80 мс, выделено 204 КБ | На уровне ADO.NET нет соответствующей точки входа |
| Сканирование 1 млн строк | 304 мс, выделено 45.2 МБ | 327 мс, выделено 169.7 МБ |
| Чтение всех столбцов 100 тыс. строк (маппинг сущностей) | 49.9 мс, выделено 7.65 МБ | 57.8 мс, выделено 41.1 МБ |
| Точечный запрос с переиспользованием соединения | 2.04 мс, выделено 4.93 КБ | 1.80 мс, выделено 15.79 КБ |
| Точечный запрос с новым соединением на команду | 2.32 мс, выделено 12.8 КБ | 4.26 мс, выделено 68.7 КБ |
| 8 параллельных соединений, точечные запросы | 4.5 тыс. оп/с, выделено 4.81 МБ | 5.1 тыс. оп/с, выделено 12.38 МБ |

В целом запись, массовое чтение, чтение с маппингом сущностей и подключение на каждую команду работают на уровне или быстрее при заметно меньших выделениях памяти. Точечные запросы на одном соединении и параллельные точечные запросы примерно на 11–13% медленнее, но используют меньше памяти. Агрегация и запросы по временным окнам определяются сервером и примерно равны.

Драйверы дополняют друг друга, а не заменяют:

| Аспект | NewLife.TDengine | Официальный коннектор C# |
|--------|------------------|--------------------------|
| Подключение | REST, WebSocket (`/ws` с откатом на `/rest/ws`), устаревший RPC 2.x; полностью управляемый | Native (по умолчанию) и WebSocket; для Native нужна клиентская библиотека TDengine |
| Параметры | Именованные и позиционные параметры на клиенте | Серверная привязка параметров STMT2 |
| Адаптер данных | `DbDataAdapter.Fill` и `GetSchemaTable()` | Фабрика ADO.NET не предоставляет `DbDataAdapter` |
| Пул соединений | Пул сессий WebSocket включён по умолчанию; поддерживаются отказоустойчивость, автопереподключение и тайм-ауты чтения/записи | Пула на уровне ADO.NET нет; каждое открытие выполняет новое рукопожатие |
| Подписка на данные | TMQ не реализован | TMQ поддерживается |

Официальный коннектор лучше подходит для прямого Native-доступа к taosd (без taosAdapter), привязки STMT2 или подписки TMQ. Этот драйвер лучше подходит для полностью управляемого развёртывания, сред только с HTTP и интеграции с ADO.NET/ORM (XCode, Cube). Полная матрица возможностей — в [анализе конкурентов](Doc/竞品分析.md).

## Возможности

| Возможность | Описание |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| Транспорт REST | `POST /rest/sql[/db]`, Basic и Bearer аутентификация |
| Транспорт WebSocket | Нативный протокол `/ws` с откатом на `/rest/ws`; JSON-запросы и бинарные блоки результатов |
| Устаревший native RPC | Подключение TDengine 2.x и запрос версии |
| Параметры | Клиентская подстановка с экранированием, датами, логическими значениями и массивами байт |
| Типы | BOOL, целые, с плавающей точкой, BINARY, NCHAR, TIMESTAMP, JSON, VARBINARY, DECIMAL, BLOB, GEOMETRY |
| Асинхронность | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| Интеграция с ORM | `GetSchemaTable()` и `DbDataAdapter.Fill` |
| Пул соединений | Пул сессий WebSocket (`Pooling`, `PoolIdleTimeout`, `ClearPool`) |
| Устойчивость соединения | Отказоустойчивость по нескольким адресам, автопереподключение, тайм-ауты чтения/записи, тайм-аут/отмена команды и сжатие трафика |
| Запись Schemaless | `WriteSchemalessAsync` с line protocol, Telnet и JSON |
| Подготовка STMT2 | `TdPreparedStatement.PrepareAsync`; выполнение привязки ждёт исправления на сервере |
| Транзакции | TDengine не поддерживает; `BeginTransaction` выбрасывает `NotSupportedException` |
| Многоязычная документация | 11 языков README и сгенерированный README для NuGet |

## Типы данных

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal` (строка при переполнении) |

## Совместимость

| Элемент | Поддержка |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
| TDengine 3.x | REST и WebSocket через taosAdapter |
| TDengine 2.x | Native RPC подключение и запрос версии (полный SQL не реализован) |
| taosAdapter | Требуется для REST/WebSocket; входит в пакет сервера TDengine |
| Native-зависимости | Нет для REST/WebSocket |
| Транзакции | Не поддерживаются |
| Запись Schemaless | Line protocol, Telnet и JSON через WebSocket |
| STMT2 | Подготовка доступна; выполнение привязки ждёт исправления в taosAdapter 3.3.6.13 |
| TMQ | Не реализован |
| AOT / trimming | Проверено в NativeAOT для REST и WebSocket |

## Документация

| Документ | Описание |
|----------|-------------|
| [Требования](Doc/需求文档.md) | Видение, модули, границы и отложенные пункты |
| [Список возможностей](Doc/功能清单.md) | Статус реализации, тестов и комментариев |
| [Архитектура](Doc/架构设计.md) | Слои, транспорты, диаграммы и решения |
| [Анализ конкурентов](Doc/竞品分析.md) | Официальные и community-коннекторы |
| [Анализ протокола](Doc/协议分析.md) | Форматы RPC 2.x, REST и WebSocket |
| [Отчёт о производительности](Doc/性能测试报告.md) | Сравнительный тест с официальным коннектором C# на одной машине |
| [README на английском](README.md) | Английская документация, обновляется в том же пакете |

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