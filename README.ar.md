# NewLife.TDengine — مشغل ADO.NET لـ TDengine مكتوب بلغة C# خالصة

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [한국어](README.ko.md)
<!-- lang:end -->

**NewLife.TDengine** هو مشغل ADO.NET لـ TDengine مكتوب بالكامل بلغة C# من فريق NewLife. يُختار النقل تلقائياً من عنوان الخادم: يستخدم `http://` واجهة REST، ويستخدم `ws://` بروتوكول WebSocket، ويستخدم `tcp://` بروتوكول RPC الأصلي القديم. تمر واجهتا REST وWebSocket عبر **taosAdapter** (المنفذ 6041) ولا تحتاج إلى مكتبة أصلية؛ أما RPC الأصلي فيستهدف **TDengine 2.x**. الحزمة مرخّصة بـ MIT، وتدعم `net45` حتى `net11.0`، وتتكامل مع منظومة بيانات NewLife عبر `DbProviderFactory`.

**المحتويات**: البدء السريع · أوضاع الاتصال · الميزات · أنواع البيانات · التوافق · الوثائق · خريطة المنظومة · الفريق · الترخيص

## البدء السريع

### التثبيت

```bash
dotnet add package NewLife.TDengine
```

### أوضاع الاتصال

يُحدد وضع الاتصال من بادئة عنوان الخادم دون إعداد إضافي:

| URI | الوضع | المنفذ الافتراضي | يتطلب taosAdapter | الأنسب لـ |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | نعم | الاستعلامات البسيطة والإدارة والوصول بين الإصدارات |
| `ws://host` | WebSocket | 6041 | نعم | موصى به: SQL وكتل النتائج الثنائية |
| `tcp://host` | RPC أصلي 2.x | 6030 | لا | TDengine 2.x القديم (الاتصال والإصدار فقط) |

إذا لم يحتوِ العنوان على مخطط، يُفترض `tcp://`؛ ويستخدم `https://` و`wss://` المنفذ 443 افتراضياً.

### مثال ADO.NET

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

### مثال TdClient

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## لماذا NewLife.TDengine

- **REST وWebSocket مُداران بالكامل**: لا حاجة إلى `taos.dll` أو مطابقة إصدار عميل C على خادم التطبيق.
- **واجهة واحدة وثلاثة أنواع نقل**: غيّر مخطط URI فقط للتبديل بين REST وWebSocket وRPC الأصلي.
- **اكتشاف تلقائي للمخطط**: يتم التعرف على `http://` و`ws://` و`tcp://` مع منافذ افتراضية مناسبة.
- **تشخيص واضح**: عند فشل الاتصال تُطلب إعادة تشغيل taosAdapter والتحقق من المنفذ 6041.
- **تكامل مع منظومة NewLife**: يُنفذ `DbProviderFactory`، لذا يمكن لـ XCode وغيره من مستهلكي ADO.NET استخدامه مباشرة.
- **ترخيص MIT**: مناسب للمشاريع التجارية وبيئات الاستبدال التقني.

### الأداء والمقارنة

الأرقام أدناه مأخوذة من اختبار على الجهاز نفسه مقابل الموصل الرسمي لـ C# (`TDengine.Connector`، `protocol=WebSocket`) (BenchmarkDotNet ShortRun، TDengine 3.3.6.13، نوفمبر 2026؛ الخادم يعمل في جهاز Linux افتراضي محلي). وضع Native في الموصل الرسمي ليس جزءًا من هذه المقارنة. تتأثر النتائج بالعتاد والشبكة وتوزيع البيانات، لذا فهي للاسترشاد فقط؛ المنهجية الكاملة والبيانات الخام في [تقرير الأداء](Doc/性能测试报告.md).

| السيناريو | NewLife.TDengine | الموصل الرسمي لـ C# |
|-----------|------------------|---------------------|
| إدراج صف واحد / 1000 صف | 0.56 / 3.84 ms، تخصيص 3.4 / 247 KB | 0.61 / 4.35 ms، تخصيص 10.1 / 321 KB |
| إدراج 1000 صف عبر بروتوكول الأسطر | 2.80 ms، تخصيص 204 KB | لا توجد نقطة دخول مكافئة في طبقة ADO.NET |
| مسح مليون صف | 304 ms، تخصيص 45.2 MB | 327 ms، تخصيص 169.7 MB |
| قراءة كل الأعمدة لـ 100 ألف صف (تعيين الكيانات) | 49.9 ms، تخصيص 7.65 MB | 57.8 ms، تخصيص 41.1 MB |
| استعلام نقطي بإعادة استخدام الاتصال | 2.04 ms، تخصيص 4.93 KB | 1.80 ms، تخصيص 15.79 KB |
| استعلام نقطي باتصال جديد لكل أمر | 2.32 ms، تخصيص 12.8 KB | 4.26 ms، تخصيص 68.7 KB |
| استعلام نقطي مع 8 اتصالات متوازية | 4.5k عملية/ثانية، تخصيص 4.81 MB | 5.1k عملية/ثانية، تخصيص 12.38 MB |

بشكل عام، الكتابة والقراءة الكبيرة وقراءة تعيين الكيانات والاتصال لكل أمر متساوية أو أسرع مع تخصيصات أقل بكثير. الاستعلامات النقطية على اتصال واحد والاستعلامات النقطية المتوازية أبطأ بنحو 11%-13%، لكنها تستهلك ذاكرة أقل. التجميع واستعلامات النافذة الزمنية يحددها الخادم وهي متساوية تقريبًا.

الموصلان متكاملان وليسا بديلين:

| الجانب | NewLife.TDengine | الموصل الرسمي لـ C# |
|--------|------------------|---------------------|
| الاتصال | REST وWebSocket (`/ws` مع التراجع إلى `/rest/ws`) وRPC 2.x القديم؛ مُدار بالكامل | Native (الافتراضي) وWebSocket؛ يتطلب وضع Native مكتبة عميل TDengine |
| المعاملات (Parameters) | معاملات مسماة/موضعية من جهة العميل | ربط معاملات STMT2 من جهة الخادم |
| محول البيانات | `DbDataAdapter.Fill` و`GetSchemaTable()` | مصنع ADO.NET لا يوفر `DbDataAdapter` |
| تجمع الاتصالات | تجمع جلسات WebSocket مفعّل افتراضيًا، ويدعم أيضًا تجاوز الأعطال وإعادة الاتصال التلقائية ومهل القراءة/الكتابة | لا يوجد تجمع على مستوى ADO.NET؛ كل فتح ينفذ مصافحة جديدة |
| اشتراك البيانات | TMQ غير منفذ | TMQ مدعوم |

الموصل الرسمي هو الخيار الأفضل للوصول Native المباشر إلى taosd (بدون taosAdapter)، أو ربط STMT2، أو اشتراكات TMQ. هذا الموصل هو الخيار الأفضل للنشر المُدار بالكامل، أو البيئات التي تفتح HTTP فقط، أو تكامل ADO.NET/ORM مثل XCode وCube. مصفوفة القدرات الكاملة في [تحليل المنافسين](Doc/竞品分析.md).

## الميزات

| الميزة | الوصف |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| نقل REST | `POST /rest/sql[/db]` مع مصادقة Basic وBearer |
| نقل WebSocket | بروتوكول `/ws` الأصلي مع التراجع إلى `/rest/ws`؛ استعلامات JSON وكتل نتائج ثنائية |
| RPC الأصلي القديم | اتصال TDengine 2.x والاستعلام عن الإصدار |
| المعاملات | استبدال من جهة العميل مع الهروب والتواريخ والقيم المنطقية ومصفوفات البايت |
| الأنواع | BOOL والأعداد الصحيحة والعشرية وBINARY وNCHAR وTIMESTAMP وJSON وVARBINARY وDECIMAL وBLOB وGEOMETRY |
| غير متزامن | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| تكامل ORM | `GetSchemaTable()` و`DbDataAdapter.Fill` |
| تجمع الاتصالات | تجمع جلسات WebSocket (`Pooling` و`PoolIdleTimeout` و`ClearPool`) |
| مرونة الاتصال | تجاوز الأعطال متعدد العناوين، إعادة اتصال تلقائية، مهل قراءة/كتابة، مهلة/إلغاء الأوامر وضغط النقل |
| كتابة Schemaless | `WriteSchemalessAsync` مع بروتوكول الأسطر وTelnet وJSON |
| تحضير STMT2 | `TdPreparedStatement.PrepareAsync`؛ تنفيذ الربط ينتظر إصلاحًا من الخادم |
| المعاملات (Transactions) | لا يدعمها TDengine؛ يرفع `BeginTransaction` استثناء `NotSupportedException` |
| وثائق متعددة اللغات | 11 لغة README وREADME مُولد لـ NuGet |

## أنواع البيانات

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal` (نص عند تجاوز النطاق) |

## التوافق

| العنصر | الدعم |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
| TDengine 3.x | REST وWebSocket عبر taosAdapter |
| TDengine 2.x | اتصال RPC الأصلي والاستعلام عن الإصدار (SQL الكامل غير منفذ) |
| taosAdapter | مطلوب لـ REST/WebSocket؛ مرفق مع حزمة خادم TDengine |
| التبعيات الأصلية | لا توجد لـ REST/WebSocket |
| المعاملات | غير مدعومة |
| كتابة Schemaless | بروتوكول الأسطر وTelnet وJSON عبر WebSocket |
| STMT2 | التحضير متاح؛ تنفيذ الربط ينتظر إصلاحًا في taosAdapter 3.3.6.13 |
| TMQ | غير منفذ |
| AOT / التشذيب | تم اختباره مع NativeAOT لـ REST وWebSocket |

## الوثائق ذات الصلة

| الوثيقة | الوصف |
|----------|-------------|
| [المتطلبات](Doc/需求文档.md) | الرؤية والوحدات والنطاق والعناصر المؤجلة |
| [قائمة الميزات](Doc/功能清单.md) | حالة التنفيذ والاختبارات والتعليقات |
| [البنية](Doc/架构设计.md) | الطبقات والنقل والمخططات والقرارات |
| [تحليل المنافسين](Doc/竞品分析.md) | موصلات TDengine الرسمية والمجتمعية |
| [تحليل البروتوكول](Doc/协议分析.md) | صيغ RPC 2.x وREST وWebSocket |
| [تقرير الأداء](Doc/性能测试报告.md) | اختبار مرجعي على الجهاز نفسه مقابل الموصل الرسمي لـ C# |
| [README بالإنجليزية](README.md) | الوثائق الإنجليزية تُصان في نفس الدفعة |

## خريطة المنظومة

NewLife منظومة متعدّدة الطبقات من مشاريع مفتوحة المصدر تُصدَر بإصدارات مستقلة. الخريطة أدناه مشتركة حرفيًا بين جميع مستودعات NewLife؛ وكل مشروع يرتبط بمستودعه وبحزمته الرئيسية على NuGet.

| المشروع | الوظيفة | التنزيلات |
| --- | --- | --- |
| **الأساس** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | التسجيل والتهيئة والتخزين المؤقت والشبكات والتسلسل والجدولة وتتبّع أداء APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | وسيط بيانات: جداول واحدة بمستوى عشرات المليارات من الصفوف، تقسيم تلقائي للجداول، فصل القراءة عن الكتابة، وأكثر من 10 قواعد بيانات. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | مكتبة شبكات عالية الأداء: 1.77 مليون pps / 14.5 Gbps على جهاز واحد (TCP 1KB، 2026-10)، و4 ملايين اتصال TCP طويل الأمد. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | إطار اتصال بروتوكولي وRPC لتطبيقات العميل/الخادم وأجهزة إنترنت الأشياء. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | يثبّت تطبيقات .NET كخدمات حارسة لنظام التشغيل: خدمات Windows وsystemd في Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | قوالب مشاريع `dotnet new` للطرفية وweb وAPI والخدمات والبيانات وإنترنت الأشياء. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **البيانات والمراسلة** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | عميل Redis بزمن استجابة بالميكروثانية، وملايين العمليات في الثانية، وقوائم رسائل مدمجة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | عميل RocketMQ مُدار بالكامل لـ Apache RocketMQ وخدمة رسائل Alibaba Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | عميل وخادم MQTT، بما في ذلك الاتصال بـ Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | قاعدة بيانات هجينة بلغة C#: مدمجة أو شبكية، وعلائقية، وسلاسل زمنية، وقائمة رسائل، وKV في واحد. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | برنامج تشغيل MySql وطبقة مساعدة مبنية على مكدّس بيانات NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | برنامج تشغيل TDengine ADO.NET مُدار بالكامل، يدعم نقل REST وWebSocket وRPC الأصلي دون أي اعتماديات أصلية. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | برنامج تشغيل Presto/Trino ADO.NET مكتوب بلغة C# خالصة، بلا اعتماديات خارجية ومع تكامل XCode ORM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web والأنظمة الموزّعة** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | إطار منصة إدارة سريعة: الصلاحيات، والدخول الموحّد SSO، وخادم OAuth، وتوليد واجهات CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | نموذج واجهة أمامية منفصلة لـ Cube: خلفية WebAPI مع Swagger وعملاء React وVue وBlazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | منصة خدمات موزّعة: إدارة العقد، وAPM، ومركز الإعدادات، ومركز التسجيل، ومركز النشر. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | منصة موزّعة للمهام وجدولة البيانات الفورية، مع التقسيم وإعادة المحاولة وإعادة التعبئة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **الذكاء الاصطناعي والرؤية** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | عميل موحّد لـ 46 مزوّد LLM بالإضافة إلى ChatAI، تطبيق ويب جاهز للمحادثة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | أساس معالجة صور مُدار بالكامل: نموذج البكسل وعقود الترميز والرسم والبيانات الوصفية دون اعتماديات أصلية. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | خوارزميات الرؤية: OCR والباركود وكشف الأجسام والتعرّف على الوجوه فوق NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | تعلّم آلي جدولي لـ .NET: حوّل جداول قواعد البيانات وأوراق Excel إلى نماذج تنبؤ وتصنيف جاهزة للنشر. | — |
| **الصناعة وإنترنت الأشياء** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | مكتبة معايير إنترنت الأشياء التي تعرّف عقود البروتوكولات وتجريدات الأجهزة. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | تنفيذ Modbus TCP/RTU/ASCII فوق NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | بروتوكول Siemens PLC فوق NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | بروتوكول Omron PLC فوق NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | بروتوكول Mitsubishi Melsec PLC فوق NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | برنامج تشغيل اتصال PLC من شنايدر مبني على Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | عميل OPC للوصول إلى البيانات الصناعية. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | مكدّس بروتوكول BACnet لأتمتة المباني. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | بروتوكول LoRaWAN منخفض الطاقة للغاية لاتصالات إنترنت الأشياء بعيدة المدى. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | منصة إنترنت أشياء مفتوحة المصدر وخفيفة، مع إدارة البوابات والأجهزة. | — |
| **تليماتيكا المركبات** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | بروتوكول تحديد مواقع المركبات JT/T 808: أكثر من 70 جسم رسالة، 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | بروتوكول JT/T 809 بين المنصات لجهات إدارة النقل. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | فيديو داخل المركبة JT/T 1078: تحليل RTP وإعادة التجميع إلى FLV/fMP4 والبث المباشر. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **مكوّنات المجال** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | حزمة واحدة لـ Excel وWord وPPT وPDF وأكثر من 15 صيغة مستندات. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | صوت عبر المنصات: مرمّزات، وإدخال/إخراج الأجهزة، وDSP، وحاويات، وبث. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | مرمّزات الفيديو وصيغ الحاويات ومعالجة الإطارات والبث. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | واجهة موحّدة فوق Baidu وAMap وTencent وTianditu مع الترميز الجغرافي وتحويل الإحداثيات. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | تحديد الموقع الجغرافي لعناوين IPv4 بقاعدة بيانات غير متصلة مُعيّنة في الذاكرة، وواجهة API عبر الإنترنت كبديل. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | مكتبة للتعرف على الأعياد الصينية وأيام العمل المعدّلة، مع بيانات سنوية مدمجة ودعم للأعياد القمرية، وتعمل دون اتصال بالكامل. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **الأدوات والمنتجات** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | صندوق أدوات المطوّر: الشبكات والمنفذ التسلسلي والتشفير والتعبيرات النمطية وModbus وMQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | امتدادات لاختبارات الوحدة: فئات أساسية واختبارات معتمدة على البيانات ومساعدة في حقن التبعيات. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | نظام استضافة ذاتية لإدارة الشيفرة المصدرية Git. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | يثبّت بيئة تشغيل .NET المطابقة تلقائيًا عند التشغيل من مضيف أقدم. | — |

> تعرض الشارات الحزمة الرئيسية لكل مشروع؛ أما حزم السمات والإضافات والحزم التابعة فمذكورة في صفحاتها على NuGet. الحزم التي تتجاوز 30 حزمة وغير المذكورة هنا (FTP وإضافات Office وبرامج تشغيل البروتوكولات وغيرها) متاحة في [منظمة NewLifeX](https://github.com/NewLifeX) وعلى [newlifex.com](https://newlifex.com).

## الفريق

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

تأسّست NewLife في عام 2002، وأمضت أكثر من عقدين في منظومة .NET وإنترنت الأشياء، وتدير ما يقارب 100 مشروع مفتوح المصدر، وتقدّم حلولًا متكاملة للبرمجيات والأجهزة لقطاعات الكهرباء والخدمات اللوجستية والرعاية الصحية والتحكّم الصناعي والإنترنت. ونلتزم بمبدأ "لا أسبقية في التعلّم — الإتقان يكسب الاحترام".

الموقع: https://newlifex.com · المنظمة مفتوحة المصدر: https://github.com/NewLifeX

<details>
<summary>حساب WeChat الرسمي: 智能大石头 (امسح للاشتراك)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## الترخيص

هذا المشروع مرخّص بموجب MIT. راجع [LICENSE](LICENSE) لمزيد من التفاصيل.