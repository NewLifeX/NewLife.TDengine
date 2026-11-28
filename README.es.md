# NewLife.TDengine — controlador ADO.NET de TDengine en C# puro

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
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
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

NewLife es un ecosistema por capas de proyectos de código abierto con versionado independiente. El mapa siguiente se comparte literalmente en todos los repositorios de NewLife; cada proyecto enlaza a su repositorio y a su paquete principal de NuGet.

| Proyecto | Qué hace | Descargas |
| --- | --- | --- |
| **Fundación** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Registro de logs, configuración, caché, red, serialización, programación de tareas y seguimiento APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware de datos: tablas únicas a escala de decenas de miles de millones, particionado automático, separación lectura/escritura y más de 10 bases de datos. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Biblioteca de red de alto rendimiento: 1,77 M pps / 14,5 Gbps en una máquina (TCP 1KB, 2026-10), 4 M conexiones TCP persistentes. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Framework de comunicación por protocolo y RPC para aplicaciones cliente/servidor y dispositivos IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Instala aplicaciones .NET como demonios del sistema operativo: servicios de Windows y systemd de Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Plantillas de proyecto `dotnet new` para consola, web, API, servicio, datos e IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Datos y mensajería** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Cliente Redis con latencia de microsegundos, millones de operaciones por segundo y colas de mensajes integradas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Cliente RocketMQ totalmente administrado para Apache RocketMQ y Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Cliente y servidor MQTT, incluida la conectividad con Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Base de datos híbrida en C#: embebida o en red, relacional, series temporales, cola de mensajes y KV en una sola. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Controlador y capa de ayuda de MySql construidos sobre la pila de datos de NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Controlador ADO.NET de TDengine totalmente administrado, con transportes REST, WebSocket y RPC nativo, sin dependencias nativas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Controlador ADO.NET Presto/Trino en C# puro, sin dependencias de terceros e integración con XCode ORM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web y distribuido** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Framework rápido para plataformas de administración: permisos, SSO, servidor OAuth y andamiaje CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Ejemplo desacoplado para Cube: backend WebAPI con Swagger y clientes React, Vue y Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Plataforma distribuida de servicios: gestión de nodos, APM, centro de configuración, registro y centro de despliegues. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Plataforma de tareas distribuidas y programación de datos en tiempo real con particionado, reintentos y relleno histórico. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA y visión** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Cliente unificado para 46 proveedores de LLM más ChatAI, una aplicación web de chat lista para usar. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Base de imágenes totalmente administrada: modelo de píxeles, contratos de códec, dibujo y metadatos sin dependencias nativas. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Algoritmos de visión: OCR, códigos de barras, detección de objetos y reconocimiento facial sobre NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Aprendizaje automático tabular para .NET: convierte tablas de base de datos y hojas de Excel en modelos de predicción y clasificación desplegables. | — |
| **Industrial e IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Biblioteca estándar de IoT que define contratos de protocolo y abstracciones de dispositivos. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Implementación de Modbus TCP/RTU/ASCII sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Protocolo para PLC Siemens sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Protocolo para PLC Omron sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Protocolo para PLC Mitsubishi Melsec sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Controlador de comunicación para PLC Schneider basado en Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Cliente OPC para el acceso a datos industriales. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Pila de protocolo BACnet para la automatización de edificios. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Protocolo LoRaWAN de bajo consumo para conectividad IoT de largo alcance. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Plataforma IoT de código abierto y ligera con gestión de pasarelas y dispositivos. | — |
| **Telemática vehicular** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Protocolo de posicionamiento vehicular JT/T 808: más de 70 cuerpos de mensaje, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocolo plataforma a plataforma JT/T 809 para autoridades de transporte. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Vídeo a bordo JT/T 1078: análisis RTP, remultiplexado FLV/fMP4 y transmisión en directo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Componentes de dominio** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Un solo paquete para Excel, Word, PPT, PDF y más de 15 formatos de documento. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Audio multiplataforma: códecs, E/S de dispositivos, DSP, contenedores y streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Códecs de vídeo, formatos de contenedor, procesamiento de fotogramas y streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Interfaz unificada sobre Baidu, AMap, Tencent y Tianditu con geocodificación y conversión de coordenadas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Geolocalización IPv4 con una base de datos offline mapeada en memoria y una API en línea de respaldo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Biblioteca de identificación de festivos chinos y días de ajuste laboral, con datos anuales integrados y soporte de fiestas lunares, totalmente sin conexión. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Herramientas y productos** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Caja de herramientas del desarrollador: red, puerto serie, criptografía, expresiones regulares, Modbus y MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Extensiones para pruebas unitarias: clases base, pruebas basadas en datos y ayuda para inyección de dependencias. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Sistema de gestión de código fuente Git autoalojado. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Instala automáticamente el runtime de .NET correspondiente cuando se ejecuta desde un host más antiguo. | — |

> Las insignias muestran el paquete principal de cada proyecto; los paquetes de temas, extensiones y satélites figuran en sus páginas de NuGet. Los más de 30 paquetes no listados aquí (FTP, extensiones de Office, controladores de protocolo, etc.) están disponibles en la [organización NewLifeX](https://github.com/NewLifeX) y en [newlifex.com](https://newlifex.com).

## Equipo

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

NewLife se fundó en 2002 y lleva más de dos décadas dedicado al ecosistema .NET e IoT, mantiene cerca de 100 proyectos de código abierto y ofrece soluciones integradas de software y hardware para los sectores de energía, logística, salud, control industrial e Internet. Nos guía el lema «en el aprendizaje no hay antigüedad: quien domina es maestro».

Sitio web: https://newlifex.com · Organización de código abierto: https://github.com/NewLifeX

<details>
<summary>Cuenta oficial de WeChat: 智能大石头 (escanea para seguir)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licencia

Este proyecto se distribuye bajo la licencia MIT. Consulta [LICENSE](LICENSE) para más detalles.