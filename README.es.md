# NewLife.TDengine — controlador ADO.NET de TDengine en C# puro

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [한국어](README.ko.md) | [العربية](README.ar.md)
<!-- lang:end -->

**NewLife.TDengine** es un controlador ADO.NET de TDengine escrito íntegramente en C# por el equipo NewLife. El transporte se elige a partir de la URI del servidor: `http://` usa la API REST, `ws://` usa WebSocket y `tcp://` usa el protocolo RPC nativo heredado. REST y WebSocket pasan por **taosAdapter** (puerto 6041) y no necesitan ninguna biblioteca nativa; el RPC nativo está orientado a **TDengine 2.x**. El paquete tiene licencia MIT, cubre de `net45` a `net11.0` y se integra con el ecosistema de datos NewLife mediante `DbProviderFactory`.

**Contenido**: Inicio rápido · Modos de conexión · Características · Tipos de datos · Compatibilidad · Documentación · Mapa del ecosistema · Equipo · Licencia

## Inicio rápido

### Instalación

```bash
dotnet add package NewLife.TDengine
```

### Modos de conexión

El modo de conexión se deduce del prefijo de la dirección del servidor, sin configuración adicional:

| URI | Modo | Puerto por defecto | Requiere taosAdapter | Recomendado para |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | Sí | Consultas simples, administración y acceso entre versiones |
| `ws://host` | WebSocket | 6041 | Sí | Recomendado: SQL y bloques de resultado binarios |
| `tcp://host` | RPC nativo 2.x | 6030 | No | TDengine 2.x heredado (solo conexión y versión) |

Si la URI no indica esquema se asume `tcp://`; `https://` y `wss://` usan el puerto 443 por defecto.

### Ejemplo ADO.NET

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

### Ejemplo con TdClient

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## Por qué NewLife.TDengine

- **REST y WebSocket totalmente gestionados**: no se necesita `taos.dll` ni una versión concreta del cliente C.
- **Una API, tres transportes**: solo cambia el esquema de la URI para pasar de REST a WebSocket o RPC nativo.
- **Detección automática del esquema**: `http://`, `ws://` y `tcp://` se reconocen con puertos por defecto razonables.
- **Diagnóstico claro**: si falla la conexión se indica iniciar taosAdapter y comprobar el puerto 6041.
- **Integración con NewLife**: implementa `DbProviderFactory`, por lo que XCode y otros consumidores ADO.NET pueden usarlo.
- **Licencia MIT**: apto para proyectos comerciales y entornos de sustitución tecnológica.

### Rendimiento y comparación

Los datos siguientes provienen de una prueba en la misma máquina contra el conector oficial de C# (`TDengine.Connector`, `protocol=WebSocket`) (BenchmarkDotNet ShortRun, TDengine 3.3.6.13, noviembre de 2026; servidor en una VM Linux local). El modo Native del conector oficial no forma parte de esta comparación. Los resultados dependen del hardware, la red y la distribución de los datos, por lo que son orientativos; el método completo y los datos brutos están en el [informe de rendimiento](Doc/性能测试报告.md).

| Escenario | NewLife.TDengine | Conector oficial de C# |
|-----------|------------------|------------------------|
| Inserción de 1 / 1000 filas | 0.56 / 3.84 ms, 3.4 / 247 KB asignados | 0.61 / 4.35 ms, 10.1 / 321 KB asignados |
| Inserción de 1000 filas con line protocol | 2.80 ms, 204 KB asignados | Sin entrada equivalente en la capa ADO.NET |
| Escaneo de 1 millón de filas | 304 ms, 45.2 MB asignados | 327 ms, 169.7 MB asignados |
| Lectura de todas las columnas de 100 mil filas (mapeo de entidades) | 49.9 ms, 7.65 MB asignados | 57.8 ms, 41.1 MB asignados |
| Consulta puntual con conexión reutilizada | 2.04 ms, 4.93 KB asignados | 1.80 ms, 15.79 KB asignados |
| Consulta puntual con conexión por comando | 2.32 ms, 12.8 KB asignados | 4.26 ms, 68.7 KB asignados |
| Consulta puntual con 8 conexiones en paralelo | 4.5k ops/s, 4.81 MB asignados | 5.1k ops/s, 12.38 MB asignados |

En conjunto, la escritura, la lectura masiva, la lectura con mapeo de entidades y la conexión por comando son iguales o más rápidas, con muchas menos asignaciones. Las consultas puntuales con una sola conexión y en paralelo son un 11%-13% más lentas, aunque usan menos memoria. Las agregaciones y las consultas por ventana temporal las domina el servidor y son prácticamente iguales.

Los dos controladores se complementan en lugar de sustituirse:

| Aspecto | NewLife.TDengine | Conector oficial de C# |
|---------|------------------|------------------------|
| Conexión | REST, WebSocket (`/ws` con retroceso a `/rest/ws`) y RPC 2.x heredado; totalmente gestionado | Native (predeterminado) y WebSocket; Native requiere la biblioteca cliente de TDengine |
| Parámetros | Parámetros con nombre/posición en el cliente | Enlace de parámetros STMT2 en el servidor |
| Adaptador de datos | `DbDataAdapter.Fill` y `GetSchemaTable()` | La fábrica ADO.NET no proporciona `DbDataAdapter` |
| Pool de conexiones | Pool de sesiones WebSocket activado por defecto; también admite failover, reconexión automática y tiempos de espera de lectura/escritura | Sin pool a nivel ADO.NET; cada apertura realiza un nuevo handshake |
| Suscripción de datos | TMQ no implementado | TMQ compatible |

El conector oficial es la mejor opción para acceso Native directo a taosd (sin taosAdapter), enlace STMT2 o suscripciones TMQ. Este controlador es la mejor opción para despliegues totalmente gestionados, entornos solo HTTP e integración ADO.NET/ORM como XCode y Cube. La matriz completa de capacidades está en el [análisis de competencia](Doc/竞品分析.md).

## Características

| Característica | Descripción |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| Transporte REST | `POST /rest/sql[/db]`, autenticación Basic y Bearer |
| Transporte WebSocket | Protocolo nativo `/ws` con retroceso a `/rest/ws`; consultas JSON y bloques binarios de resultados |
| RPC nativo heredado | Conexión TDengine 2.x y consulta de versión |
| Parámetros | Sustitución en cliente con escape, fechas, booleanos y arrays de bytes |
| Tipos | BOOL, enteros, reales, BINARY, NCHAR, TIMESTAMP, JSON, VARBINARY, DECIMAL, BLOB, GEOMETRY |
| Asíncrono | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| Integración con ORM | `GetSchemaTable()` y `DbDataAdapter.Fill` |
| Pool de conexiones | Pool de sesiones WebSocket (`Pooling`, `PoolIdleTimeout`, `ClearPool`) |
| Resistencia de conexión | Failover de varias direcciones, reconexión automática, tiempos de espera de lectura/escritura, tiempo de espera/cancelación de comandos y compresión de transporte |
| Escritura Schemaless | `WriteSchemalessAsync` con line protocol, Telnet y JSON |
| Preparación STMT2 | `TdPreparedStatement.PrepareAsync`; la ejecución del enlace espera una corrección del servidor |
| Transacciones | TDengine no las soporta; `BeginTransaction` lanza `NotSupportedException` |
| Documentación multilingüe | 11 idiomas de README y README para NuGet generado |

## Tipos de datos

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal` (texto si se desborda) |

## Compatibilidad

| Elemento | Soporte |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `net6.0` / `net8.0` / `net10.0` |
| TDengine 3.x | REST y WebSocket mediante taosAdapter |
| TDengine 2.x | Conexión RPC nativa y consulta de versión (SQL completo no implementado) |
| taosAdapter | Necesario para REST/WebSocket; incluido con el servidor TDengine |
| Dependencias nativas | Ninguna para REST/WebSocket |
| Transacciones | No soportadas |
| Escritura Schemaless | Line protocol, Telnet y JSON mediante WebSocket |
| STMT2 | Preparación disponible; la ejecución del enlace espera una corrección en taosAdapter 3.3.6.13 |
| TMQ | No implementado |
| AOT / recorte | Probado con NativeAOT para REST y WebSocket |

## Documentación relacionada

| Documento | Descripción |
|----------|-------------|
| [Requisitos](Doc/需求文档.md) | Visión, módulos, alcance y aplazados |
| [Lista de funciones](Doc/功能清单.md) | Estado de implementación, pruebas y comentarios |
| [Arquitectura](Doc/架构设计.md) | Capas, transportes, diagramas y decisiones |
| [Análisis de competencia](Doc/竞品分析.md) | Conectores oficiales y comunitarios |
| [Análisis de protocolo](Doc/协议分析.md) | Formatos RPC 2.x, REST y WebSocket |
| [Informe de rendimiento](Doc/性能测试报告.md) | Prueba comparativa en la misma máquina contra el conector oficial de C# |
| [README en inglés](README.md) | Documentación inglesa mantenida en el mismo lote |

## Mapa del ecosistema

El ecosistema NewLife se organiza en capas según sus dependencias, y cada proyecto tiene su propio versionado y ciclo de publicación. El siguiente mapa es idéntico literalmente en todos los repositorios de NewLife; cada proyecto enlaza a su repositorio de código y a su paquete de NuGet correspondiente.

| Proyecto | Qué hace | Descargas |
| --- | --- | --- |
| **Fundación** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Biblioteca núcleo que sustenta el ecosistema NewLife: reúne en un solo lugar registro de logs, configuración, caché, red, serialización, programación de tareas y seguimiento APM, con alto rendimiento y bajas asignaciones de memoria. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware de datos .NET de alto rendimiento: sostiene tablas individuales de escala de diez mil millones de filas mediante caché multinivel, particionado automático de tablas y bases de datos, y consultas fuertemente tipadas; compatible con decenas de bases de datos. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Biblioteca de comunicación de red .NET de alto rendimiento: compatible con TCP/UDP y el protocolo SRMP, con mediciones en una sola máquina de 1,77 millones de pps y 4 millones de conexiones persistentes. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Framework unificado de comunicación remota para .NET: transporta RPC, notificaciones en streaming, comandos a dispositivos y actualizaciones automáticas mediante SRMP, HTTP y WebSocket. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Framework de servicios multiplataforma para aplicaciones .NET de ejecución prolongada: instala el programa como servicio del sistema y ofrece de forma unificada arranque, parada, supervisión, reinicio y recuperación automática. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Conjunto de plantillas `dotnet new` para proyectos NewLife: cubre paneles de administración, WebApi, capas de datos, tareas en segundo plano, servicios del sistema y servicios de red. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Almacenamiento de datos y mensajería** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Cliente Redis .NET de alto rendimiento: latencia de microsegundos, grupo de conexiones y cola de mensajes integrados, y adaptación a Redis de Alibaba Cloud, Tencent Cloud y Huawei Cloud. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Cliente RocketMQ .NET totalmente administrado: accede mediante los protocolos Remoting y gRPC, sin dependencias de terceros, y se adapta a Apache RocketMQ y a numerosas colas de mensajes en la nube. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Implementación del protocolo MQTT sin dependencias de terceros: el mismo paquete incluye cliente y Broker, cubre de la versión 3.1 a la 5.0 e incorpora clúster, puente y motor de reglas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Base de datos híbrida escrita en C# puro: funciona en modo embebido o en red y combina en un solo motor almacenamiento relacional, series temporales, colas de mensajes y clave-valor; copiar la carpeta basta para respaldar y migrar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Controlador ADO.NET de MySQL en C# puro y sin dependencias de terceros: mejora el rendimiento con escritura por lotes canalizada y asincronía de extremo a extremo, y es compatible con XCode y EF. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Controlador ADO.NET de TDengine en C# puro: elige automáticamente REST, WebSocket o RPC nativo según la dirección; los dos primeros no requieren bibliotecas dinámicas locales. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Controlador ADO.NET en C# puro y sin dependencias de terceros: un solo paquete es compatible con PrestoDB y Trino, se integra preferentemente con XCode y admite EF Core/EF6 en modo de solo lectura. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web y distribuido** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Infraestructura para el desarrollo rápido de paneles de administración .NET: definir una entidad basta para obtener un panel con permisos de usuario y API estándar; incluye SSO, servidor OAuth y soporte para múltiples inquilinos. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.Vue](https://github.com/NewLifeX/NewLife.Cube/tree/master/NewLife.Cube.Vue) | Interfaz frontend Vue 3 + Element Plus para Cube: basta con definir controladores y metadatos de campos en el backend para obtener páginas CRUD utilizables; admite sobrescritura parcial y ensamblaje de microfrontends. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.Vue?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.Vue) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Interfaz frontend React 19 + Ant Design 6 para Cube: genera listas y formularios a partir de los metadatos de campos del backend; basta con referenciar el paquete junto a NewLife.Cube para obtener un panel de administración completo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Reúne en una sola plataforma el registro y descubrimiento de servicios, la configuración, la supervisión, el despliegue y la puerta de enlace de aplicaciones distribuidas; basta con añadir dos líneas de código a la aplicación e instalar un agente en cada nodo para integrarse. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Plataforma .NET pura de programación distribuida de tareas y cálculo de datos en tiempo real: divide las tareas grandes en fragmentos paralelos y reintenta automáticamente los fallos; el negocio solo necesita escribir un Handler. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA, interfaz y visión** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Biblioteca base de IA de código abierto para .NET: conecta 47 proveedores de servicios de modelos mediante la interfaz unificada IChatClient y ofrece llamadas a funciones, MCP, capacidades multimodales y multiagente. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [ChatAI](https://github.com/NewLifeX/NewLife.AI/tree/master/NewLife.ChatAI) | Sistema web de conversación estándar y puerta de enlace de IA de código abierto basado en NewLife.AI: ofrece conversación con varios modelos, gestión de habilidades y de uso, y puede desplegarse por separado o incrustarse en ASP.NET Core. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ChatAI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ChatAI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Biblioteca de imágenes .NET totalmente administrada: decodifica y codifica varios formatos, procesa píxeles y realiza renderizado 2D sin componentes gráficos del sistema, y es compatible con NativeAOT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Imaging?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Imaging) |
| [NewLife.UI](https://github.com/NewLifeX/NewLife.UI) | Framework de interfaz multiplataforma para HMI de control industrial, paneles de supervisión y ofimática con tecnología nacional: ofrece árbol de interfaz, diseño, estilos y enrutamiento de entrada totalmente administrados, con puente nativo preferente y dibujo propio como respaldo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UI) |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Biblioteca de comprensión visual para .NET: transforma píxeles en resultados de texto, códigos de barras, objetos y rostros que se pueden consultar y utilizar para tomar decisiones, con motor de reconocimiento intercambiable. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Vision?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Vision) |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Biblioteca de aprendizaje automático para .NET sobre datos tabulares y de flujo continuo: convierte tablas de negocio en modelos desplegables en cuatro pasos —cargar datos, entrenar, guardar y predecir— y reutiliza entrenamientos externos mediante ONNX. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.ML?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.ML) |
| **Industrial e IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Biblioteca estándar de Internet de las Cosas: define interfaces de controlador, modelos de dispositivos y contratos de transporte unificados que desacoplan la plataforma IoT de los controladores de hardware, e incluye controladores comunes como puerto serie, TCP y HTTP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Biblioteca del protocolo industrial Modbus: incluye maestro y esclavo, cubre 19 códigos de función y transportes TCP/UDP/RTU/ASCII, y admite adquisición por lotes combinando direcciones contiguas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Biblioteca del protocolo Siemens S7: accede de forma totalmente administrada a las series S7-200 a S7-1500, lee y escribe bloques de datos (DB) y áreas de entradas y salidas, incluye un simulador de PLC y puede usarse como controlador estándar de IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Biblioteca del protocolo de PLC Omron: cubre modelos de Ethernet y de puerto serie mediante FINS/TCP, FINS/UDP y HostLink, con lectura y escritura de áreas de memoria y supervisión de dispositivos sin dependencias de terceros. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Biblioteca de comunicación para PLC Mitsubishi: cubre las series FX, Q, iQ-R y otras mediante FxLinks por puerto serie y tramas Ethernet MC y SLMP; es totalmente administrada y no depende de bibliotecas comerciales con licencia. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Controlador de comunicación para PLC Schneider: analiza direcciones nativas como %MW, %M, %I y %QW mediante Modbus TCP y oculta los detalles del protocolo con lectura y escritura por etiquetas y conversión automática de tipos. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Controlador de los protocolos OPC UA y OPC DA: unifica ambos tipos de servidor OPC tras una interfaz de lectura y escritura de puntos IoT que devuelve códigos de calidad y marcas de tiempo, pensada para control de procesos y adquisición en la industria manufacturera. | [![OPC UA](https://img.shields.io/nuget/dt/NewLife.OpcUa?style=flat-square&logo=nuget&label=OPC%20UA)](https://www.nuget.org/packages/NewLife.OpcUa) [![OPC DA](https://img.shields.io/nuget/dt/NewLife.OpcDa?style=flat-square&logo=nuget&label=OPC%20DA)](https://www.nuget.org/packages/NewLife.OpcDa) |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Pila del protocolo de automatización de edificios BACnet/IP: implementación totalmente administrada con descubrimiento de dispositivos, lectura y escritura de propiedades, suscripción a cambios COV y tratamiento de alarmas; dispone de cliente y servidor y puede actuar como controlador de plataformas IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Pila completa de servidores de red y de aplicación LoRaWAN: implementada en C# puro, conecta puertas de enlace Semtech y realiza el registro OTAA/ABP, la programación de enlaces descendentes Class A/C y la persistencia de datos. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Plataforma IoT ligera y puerta de enlace de borde: recoge datos de dispositivos con los controladores de NewLife.IoT, los comunica por HTTP/MQTT y transmite órdenes de control; puede usarse como base para plataformas personalizadas. | — |
| **Telemática vehicular** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Cadena completa de localización y supervisión vehicular JT/T 808: cubre las tres versiones del protocolo (2011, 2013 y 2019) y más de 70 cuerpos de mensaje, e incluye puerta de enlace TCP, gestión web y servicios de consumo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocolo de interconexión entre plataformas regulatorias JT/T 809: proporciona cliente y servidor para plataformas de supervisión de transporte de nivel superior e inferior, admite cifrado del enlace y cubre las tres versiones 2011/2013/2019 de mensajes de negocio. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Protocolo de vídeo a bordo JT/T 1078: analiza RTP y lo remultiplexa a FLV/fMP4; ofrece acceso TCP/UDP, transmisión en directo por HTTP/WebSocket y reproducción de grabaciones. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Componentes de dominio** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Biblioteca de documentos de oficina de código abierto para .NET: lee y escribe Excel, Word, PPT, PDF y otros formatos sin dependencias externas, y ofrece instantáneas estructurales y parches por anclas para la edición asistida por IA. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Biblioteca multiplataforma de procesamiento de audio para .NET: prioriza la implementación totalmente administrada de códecs, DSP, preprocesamiento de voz y lectura y escritura de contenedores, con una cadena de señal que se puede combinar libremente. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Biblioteca de vídeo .NET para supervisión IoT y streaming en tiempo real: organiza códecs, contenedores y envío de flujos mediante una API a nivel de fotograma, y cubre escenarios como ONVIF y GB/T 28181. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Unifica los servicios geográficos de Baidu, AMap, Tencent, Tianditu y otros mediante una sola interfaz IMap, con conversión de coordenadas y protección por circuit breaker para varias claves; cambiar de proveedor no requiere modificar el código de negocio. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Biblioteca de geolocalización IPv4 para servidores: sin conexión realiza búsquedas binarias sobre memoria mapeada para evitar cargar toda la tabla, en línea es opcional y usa caché, y los archivos de datos se actualizan automáticamente. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Biblioteca sin conexión de festivos chinos para control de asistencia, turnos y facturación: incluye los calendarios de vacaciones y días de ajuste laboral de cada año, puede calcular años futuros y añade el calendario lunar y los veinticuatro términos solares. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Herramientas y productos** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Caja de herramientas sin conexión y multiplataforma para desarrolladores y operaciones: reúne generación de código, depuración de redes y dispositivos industriales, cifrado y descifrado, expresiones regulares y procesamiento de texto, entre otras capacidades habituales. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Biblioteca para controlar el orden de ejecución de pruebas xUnit: permite ejecutarlas en el orden del código fuente o establecer prioridades con el atributo TestOrder, para que las pruebas con dependencias se ejecuten según lo esperado. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [XProxy](https://github.com/NewLifeX/XProxy) | Host de servidor proxy: un solo proceso aloja a la vez reenvío de puertos NAT, proxy HTTP directo e inverso; puede instalarse como servicio del sistema y admite recarga en caliente de la configuración y NativeAOT. | — |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Plataforma Git autoalojada lista para usar: admite repositorios públicos y privados, permisos de equipo y personales en dos niveles, y ofrece navegación de código, revisión con Blame y auditoría de operaciones. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Instalador del entorno de ejecución .NET que puede iniciarse desde hosts antiguos: elige automáticamente la versión LTS/STS según el sistema y la instala de forma silenciosa, incluso en Windows y Linux antiguos. | — |

> Las insignias corresponden al paquete NuGet principal de cada proyecto; OPC muestra juntos los dos paquetes UA y DA, y los demás paquetes de temas, extensiones y satélites figuran en su página de NuGet. Los demás componentes no incluidos en la tabla (extensiones de Office, controladores de protocolo, temas de interfaz, etc.) están en la [organización NewLifeX](https://github.com/NewLifeX) y en [newlifex.com](https://newlifex.com).

## Equipo

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

El equipo NewLife se fundó en 2002 y lleva más de veinte años dedicado al ecosistema tecnológico .NET, Internet de las Cosas e IA. Lidera cerca de cien proyectos de código abierto, de los cuales 48 son proyectos principales recogidos en el mapa del ecosistema, y se guía por el lema «en el aprendizaje no hay antigüedad: quien domina es maestro».

Los proyectos de código abierto abarcan sectores como energía eléctrica, logística y paquetería, salud, electrónica automotriz, control industrial, educación, comercio electrónico transfronterizo, gestión empresarial, Internet, big data y tecnología de la información de innovación nacional, y ofrecen a estos sectores soluciones integradas de software y hardware.

Los componentes de código abierto acumulan <!--nuget-total:start-->6.97M<!--nuget-total:end--> descargas en NuGet (cómputo de todo el ecosistema, a fecha de 2026-12).

Sitio web: https://newlifex.com · Organización de código abierto: https://github.com/NewLifeX · NuGet: https://www.nuget.org/profiles/newlife

<details>
<summary>Cuenta oficial de WeChat: 智能大石头 (escanea para seguir)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licencia

Este proyecto se distribuye bajo la licencia MIT. Consulta [LICENSE](LICENSE) para más detalles.