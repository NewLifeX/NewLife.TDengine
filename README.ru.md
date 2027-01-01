# NewLife.TDengine — управляемый драйвер ADO.NET для TDengine на чистом C#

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
| .NET | `net45` / `net461` / `netstandard2.0` / `net6.0` / `net8.0` / `net10.0` |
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

Экосистема NewLife организована по уровням зависимостей: каждый проект версионируется и выпускается независимо. Приведённая ниже карта дословно совпадает во всех репозиториях NewLife; каждый проект ссылается на репозиторий с исходным кодом и соответствующий пакет NuGet.

| Проект | Что делает | Загрузки |
| --- | --- | --- |
| **Базовый слой** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Базовая библиотека экосистемы NewLife: логирование, конфигурация, кэширование, сетевые функции, сериализация, планировщик задач и APM-трассировка в одном наборе, сочетающем высокую производительность с минимальными выделениями памяти. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Высокопроизводительное промежуточное ПО для данных на .NET: многоуровневый кэш, автоматическое секционирование таблиц и баз данных и строго типизированные запросы позволяют работать с таблицами в десятки миллиардов строк; поддерживаются десятки СУБД. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Высокопроизводительная библиотека сетевого взаимодействия для .NET с поддержкой TCP/UDP и SRMP: на одной машине измерено 1,77 млн pps и 4 млн долгоживущих TCP-соединений. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Единая платформа удалённого взаимодействия для .NET: на базе SRMP, HTTP и WebSocket реализованы RPC, потоковая передача, доставка команд устройствам и автоматическое обновление. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Кроссплатформенная сервисная платформа для длительно работающих .NET-приложений: устанавливает программу как системную службу и централизованно обеспечивает запуск, остановку, мониторинг, перезапуск и самовосстановление. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Набор шаблонов dotnet new для проектов NewLife: панели администрирования, WebApi, уровень данных, фоновые задачи, системные демоны и сетевые сервисы. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Хранение данных и обмен сообщениями** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Высокопроизводительный клиент Redis для .NET: задержка в микросекундах, встроенные пул соединений и очереди сообщений, поддержка Redis в Alibaba Cloud, Tencent Cloud и Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Полностью управляемый клиент RocketMQ для .NET: подключение по двум протоколам, Remoting и gRPC, без сторонних зависимостей; совместим с Apache RocketMQ и облачными очередями сообщений разных провайдеров. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Реализация протокола MQTT без сторонних зависимостей: один пакет предоставляет и клиент, и брокер, охватывает версии 3.1–5.0 и включает кластеризацию, мосты и движок правил. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Гибридная база данных на чистом C#: работает во встраиваемом и сетевом режимах; единый движок объединяет реляционное хранилище, временные ряды, очередь сообщений и хранилище «ключ — значение». Для резервной копии и переноса достаточно скопировать папку. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Драйвер MySQL ADO.NET на чистом C# без сторонних зависимостей: конвейерная пакетная запись и асинхронность на всём пути выполнения повышают пропускную способность; поддерживает XCode и EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Драйвер TDengine ADO.NET на чистом C#: по адресу автоматически выбирает REST, WebSocket или нативный RPC; для первых двух локальные динамические библиотеки не требуются. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Драйвер ADO.NET на чистом C# без сторонних зависимостей: один пакет поддерживает PrestoDB и Trino, в первую очередь адаптирован к XCode, а также поддерживает EF Core/EF6 в режиме только для чтения. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web и распределённые системы** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Инфраструктура для быстрой разработки административных панелей на .NET: достаточно определить сущности, чтобы получить панель с правами пользователей и стандартным API; встроены SSO, сервер OAuth и мультиарендность. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Интерфейсная тема Cube на Vue 3 и Element Plus: после определения контроллеров и метаданных полей на сервере сразу получаются готовые CRUD-страницы; поддерживаются локальные переопределения и подключение в качестве микрофронтенда. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Интерфейсная тема Cube на React 19 и Ant Design 6: по метаданным полей с сервера строит списки и формы; вместе с NewLife.Cube достаточно подключить пакет, чтобы получить полноценную административную панель. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Единая платформа для распределённых приложений: регистрация и обнаружение, конфигурация, мониторинг, публикация и шлюз; для подключения достаточно двух строк кода в приложении и одного агента на узле. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Платформа распределённого планирования задач и вычислений над данными в реальном времени на чистом .NET: большие задачи делятся на параллельные шарды, при сбое выполнение автоматически повторяется, а бизнес-логике достаточно написать один Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI, пользовательские интерфейсы и компьютерное зрение** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Открытая базовая библиотека AI для .NET: единый интерфейс IChatClient для подключения 47 поставщиков моделей; поддерживает вызов функций, MCP, мультимодальность и мультиагентные сценарии. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Открытая стандартная веб-система диалога и AI-шлюз на основе NewLife.AI: диалоги с несколькими моделями, управление навыками и учёт использования; развёртывается отдельно или встраивается в ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Полностью управляемая базовая библиотека изображений для .NET: кодирование и декодирование многих форматов, обработка пикселей и 2D-рендеринг без системных графических компонентов; поддерживает NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Кроссплатформенный UI-фреймворк для промышленных HMI, панелей мониторинга и офисных приложений на китайском импортозамещающем ИТ-стеке: полностью управляемый, предоставляет дерево интерфейса, компоновку, стили и маршрутизацию ввода; приоритет — нативный мост, запасной вариант — собственная отрисовка. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Библиотека компьютерного зрения для .NET: преобразует пиксели в пригодные для поиска и принятия решений результаты — текст, штрихкоды, объекты и лица; движок распознавания можно заменять. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Библиотека машинного обучения для табличных и потоковых данных на .NET: четыре шага — получение данных, обучение, сохранение и прогнозирование — превращают бизнес-таблицу в готовую к развёртыванию модель; результаты внешнего обучения можно использовать через ONNX. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Промышленность и IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Стандартная библиотека IoT: унифицированные интерфейсы драйверов, модель устройства и транспортные контракты отделяют IoT-платформу от аппаратных драйверов; содержит общие драйверы для последовательного порта, TCP, HTTP и других каналов. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Библиотека промышленного протокола Modbus: реализованы ведущая и ведомая стороны, 19 функциональных кодов и передача по TCP/UDP/RTU/ASCII; поддерживает объединение последовательных адресов для пакетного сбора данных. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Библиотека протокола Siemens S7: полностью управляемый доступ к семействам от S7-200 до S7-1500, чтение и запись DB и областей ввода-вывода, встроенный симулятор ПЛК; может использоваться как стандартный драйвер IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Библиотека протоколов ПЛК Omron: FINS/TCP, FINS/UDP и HostLink охватывают модели с сетевым интерфейсом и последовательным портом; без сторонних зависимостей реализованы чтение и запись областей памяти и мониторинг устройств. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Библиотека связи с ПЛК Mitsubishi: последовательный FxLinks и кадры MC и SLMP по Ethernet охватывают семейства FX, Q, iQ-R и другие; полностью управляемая, без зависимости от коммерческих лицензируемых библиотек. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Драйвер связи с ПЛК Schneider: на основе Modbus TCP разбирает нативные адреса %MW, %M, %I, %QW и другие; чтение и запись по тегам и автоматическое преобразование типов скрывают детали протокола. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Драйверы протоколов OPC UA и OPC DA: оба типа OPC-серверов объединены в единый интерфейс чтения и записи точек IoT; результаты содержат код качества и метку времени; ориентированы на управление технологическими процессами и сбор данных в производстве. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Стек протокола автоматизации зданий BACnet/IP: полностью управляемая реализация обнаружения устройств, чтения и записи свойств, подписки на изменения COV и обработки тревожных событий; есть клиент и сервер, может использоваться как драйвер IoT-платформы. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Полный стек сетевого сервера и сервера приложений LoRaWAN: реализован на чистом C#, подключает шлюзы Semtech, поддерживает активацию OTAA/ABP, нисходящее планирование для классов A/C и сохранение данных. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Лёгкая IoT-платформа и пограничный шлюз: собирает данные устройств через драйверы NewLife.IoT, передаёт их внешним системам по HTTP/MQTT и доставляет команды управления; может служить каркасом для собственной платформы. | — |
| **Телематика транспорта** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Полный контур позиционирования и мониторинга транспорта JT/T 808: три версии протокола — 2011, 2013 и 2019 — и более 70 типов сообщений; в комплекте TCP-шлюз, веб-панель управления и сервис-потребитель. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Протокол взаимодействия платформ JT/T 809: клиент и сервер для вышестоящих и нижестоящих платформ транспортного надзора, шифрование канала, три версии бизнес-сообщений — 2011, 2013 и 2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Протокол автомобильного видео JT/T 1078: разбирает RTP и переупаковывает его в FLV/fMP4, обеспечивает приём по TCP/UDP, прямые трансляции через HTTP/WebSocket и воспроизведение записей. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Прикладные компоненты** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Открытая библиотека офисных документов для .NET: без внешних зависимостей читает и записывает Excel, Word, PPT, PDF и другие форматы; для редактирования с помощью AI предоставляет снимок структуры и патчи по якорям. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Кроссплатформенная библиотека обработки звука для .NET: кодеки, DSP, предобработка речи и чтение/запись контейнеров реализованы в первую очередь на полностью управляемом коде; сигнальную цепочку можно свободно комбинировать. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Библиотека видео для .NET, ориентированная на мониторинг IoT и потоковое вещание в реальном времени: покадровый API для работы с кодеками, контейнерами и публикацией потока; охватывает ONVIF, GB/T 28181 и другие видеосценарии. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Единый интерфейс IMap объединяет геосервисы Baidu, AMap, Tencent, Tianditu и других: встроены взаимное преобразование координат и механизм автоматического отключения при сбоях для нескольких ключей; сменить поставщика можно без изменений в бизнес-коде. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Серверная библиотека геолокации IPv4: в офлайн-режиме двоичный поиск по отображённому в память файлу избавляет от загрузки всей таблицы; онлайн-режим доступен как опция и использует кэш; файлы данных обновляются автоматически. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Офлайн-библиотека китайских праздников для учёта посещаемости, составления графиков и тарификации: содержит праздничные дни и переносы выходных за прошедшие годы, умеет рассчитывать праздники на будущие годы, а также включает лунный календарь и 24 солнечных сезона. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Инструменты и продукты** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Кроссплатформенный офлайн-инструментарий для разработчиков и инженеров эксплуатации: генерация кода, отладка сетей и промышленного оборудования, шифрование и расшифровка, работа с регулярными выражениями и текстом, а также другие повседневные задачи. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Библиотека управления порядком выполнения тестов xUnit: поддерживает запуск в порядке исходного кода и указание приоритета атрибутом TestOrder, чтобы зависимые по порядку тесты выполнялись как ожидается. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Хост прокси-сервера: в одном процессе одновременно обслуживает NAT-перенаправление портов, прямой и обратный HTTP-прокси; устанавливается как системная служба, поддерживает горячую перезагрузку конфигурации и NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Готовая к работе платформа для самостоятельного размещения Git: поддерживает публичные и приватные репозитории, права доступа двух уровней — для команд и отдельных пользователей, встроенные просмотр кода, Blame и аудит операций. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Установщик среды выполнения .NET, запускаемый на старом хосте: автоматически выбирает версию LTS/STS для системы и устанавливает её в тихом режиме; работает в старых версиях Windows и Linux. | — |

> Бейджи показывают основной пакет NuGet каждого проекта; для OPC рядом показаны пакеты UA и DA. Остальные тематические пакеты, пакеты расширений и сопутствующие пакеты смотрите на соответствующих страницах NuGet. Другие компоненты, не перечисленные в таблице (расширения Office, различные драйверы протоколов, темы оформления и т. п.), см. в [организации NewLifeX](https://github.com/NewLifeX) и на [newlifex.com](https://newlifex.com).

## Команда

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Команда NewLife основана в 2002 году; более двадцати лет она работает в экосистеме технологий .NET, IoT и AI, ведёт почти сотню открытых проектов (в карту экосистемы входят 48 основных проектов) и следует девизу «в учении нет старших — мастерство приносит уважение».

Открытые проекты охватывают энергетику, логистику и экспресс-доставку, здравоохранение, автомобильную электронику, промышленную автоматизацию, образование, трансграничную электронную коммерцию, управление предприятиями, интернет-индустрию, большие данные и сферу импортозамещения ИТ, предоставляя для этих отраслей интегрированные программно-аппаратные решения.

Компоненты с открытым исходным кодом скачали с NuGet <!--nuget-total:start-->6.97M<!--nuget-total:end--> раз (по всей экосистеме, по состоянию на 2026-12).

Сайт: https://newlifex.com · Организация с открытым исходным кодом: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

<details>
<summary>Официальный аккаунт WeChat: 智能大石头 (отсканируйте, чтобы подписаться)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Лицензия

Проект распространяется по лицензии MIT. Подробности — в файле [LICENSE](LICENSE).