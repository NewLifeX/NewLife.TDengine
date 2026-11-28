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

**Содержание**: Быстрый старт · Режимы подключения · Возможности · Типы данных · Совместимость · Документация · Карта экосистемы · Команда · Лицензия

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

## Карта экосистемы

NewLife — это многоуровневая экосистема независимо версионируемых open-source проектов. Карта ниже дословно используется во всех репозиториях NewLife; каждый проект ссылается на свой репозиторий и свой основной пакет NuGet.

| Проект | Что делает | Загрузки |
| --- | --- | --- |
| **Базовый** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Логирование, конфигурация, кэширование, сеть, сериализация, планирование и APM-трассировка. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Промежуточное ПО данных: отдельные таблицы масштаба десятков миллиардов строк, автоматическое секционирование, разделение чтения и записи, более 10 баз данных. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Высокопроизводительная сетевая библиотека: 1,77M pps / 14,5 Гбит/с на машину (TCP 1KB, 2026-10), 4M долгоживущих TCP-соединений. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Протокольная связь и RPC-фреймворк для клиент-серверных приложений и IoT-устройств. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Устанавливает .NET-приложения как демоны ОС: службы Windows и systemd в Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Шаблоны проектов `dotnet new` для консоли, web, API, службы, данных и IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Данные и обмен сообщениями** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Клиент Redis с микросекундной задержкой, миллионами операций в секунду и встроенными очередями сообщений. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Полностью управляемый клиент RocketMQ для Apache RocketMQ и Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Клиент и сервер MQTT, включая подключение к Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Гибридная база данных на C#: встроенная или сетевая, реляционная, временных рядов, очередь сообщений и KV в одном. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Драйвер MySql и вспомогательный слой на основе стека данных NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Полностью управляемый ADO.NET-драйвер TDengine с транспортами REST, WebSocket и нативного RPC, без нативных зависимостей. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Чистый C#-драйвер ADO.NET для Presto/Trino без сторонних зависимостей, с интеграцией с XCode ORM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web и распределённые системы** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Фреймворк быстрой разработки админ-платформ: права, SSO, сервер OAuth и CRUD-скаффолдинг. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Пример разделённого фронтенда для Cube: backend WebAPI со Swagger и клиенты React, Vue и Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Распределённая сервисная платформа: управление узлами, APM, центр конфигурации, реестр и центр публикации. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Распределённая платформа задач и планирования данных в реальном времени с секционированием, повторами и дозаполнением. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI и компьютерное зрение** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Единый клиент для 46 поставщиков LLM плюс ChatAI — готовое веб-приложение для чата. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Полностью управляемая основа для работы с изображениями: модель пикселей, контракты кодеков, рисование и метаданные без нативных зависимостей. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Алгоритмы компьютерного зрения: OCR, штрихкоды, обнаружение объектов и распознавание лиц на базе NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Табличное машинное обучение для .NET: таблицы базы данных и листы Excel превращаются в готовые к развёртыванию модели прогнозирования и классификации. | — |
| **Промышленность и IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Стандартная библиотека IoT, определяющая контракты протоколов и абстракции устройств. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Реализация Modbus TCP/RTU/ASCII поверх NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Протокол Siemens PLC поверх NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Протокол Omron PLC поверх NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Протокол Mitsubishi Melsec PLC поверх NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Драйвер связи с ПЛК Schneider на основе Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Клиент OPC для доступа к промышленным данным. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Стек протокола автоматизации зданий BACnet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Протокол LoRaWAN со сверхнизким энергопотреблением для дальней связи IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Лёгкая open-source платформа IoT с управлением шлюзами и устройствами. | — |
| **Телематика транспорта** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Протокол позиционирования транспорта JT/T 808: более 70 типов сообщений, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Межплатформенный протокол JT/T 809 для органов управления транспортом. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Автомобильное видео JT/T 1078: разбор RTP, ремультиплексирование в FLV/fMP4 и прямая трансляция. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Прикладные компоненты** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Один пакет для Excel, Word, PPT, PDF и более 15 форматов документов. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Кроссплатформенное аудио: кодеки, ввод-вывод устройств, DSP, контейнеры и потоковая передача. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Видеокодеки, форматы контейнеров, обработка кадров и потоковая передача. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Единый интерфейс к Baidu, AMap, Tencent и Tianditu с геокодированием и преобразованием координат. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Геолокация IPv4 с офлайн-базой, отображаемой в память, и онлайн-API как резервом. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Библиотека определения китайских праздников и переносов рабочих дней со встроенными данными по годам и поддержкой лунных праздников, полностью офлайн. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Инструменты и продукты** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Инструменты разработчика: сеть, последовательный порт, шифрование, регулярные выражения, Modbus и MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Расширения для модульных тестов: базовые классы, тесты на основе данных и поддержка внедрения зависимостей. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Самостоятельно размещаемая система управления исходным кодом Git. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Автоматически устанавливает подходящую среду выполнения .NET при запуске на старом хосте. | — |

> Бейджи показывают основной пакет каждого проекта; пакеты тем, расширений и сателлитов перечислены на соответствующих страницах NuGet. Более 30 пакетов, не перечисленных здесь (FTP, расширения Office, драйверы протоколов и другие), доступны в [организации NewLifeX](https://github.com/NewLifeX) и на [newlifex.com](https://newlifex.com).

## Команда

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Команда NewLife основана в 2002 году и более двух десятилетий работает в экосистеме .NET и IoT, поддерживает около 100 проектов с открытым кодом и предлагает интегрированные программно-аппаратные решения для энергетики, логистики, здравоохранения, промышленной автоматизации и интернет-отрасли. Мы следуем девизу «в учении нет старших — мастерство приносит уважение».

Сайт: https://newlifex.com · Организация open source: https://github.com/NewLifeX

<details>
<summary>Официальный аккаунт WeChat: 智能大石头 (отсканируйте, чтобы подписаться)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Лицензия

Проект распространяется по лицензии MIT. Подробности — в файле [LICENSE](LICENSE).