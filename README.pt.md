# NewLife.TDengine — driver ADO.NET TDengine em C# puro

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Русский](README.ru.md) | [한국어](README.ko.md) | [العربية](README.ar.md)
<!-- lang:end -->

**NewLife.TDengine** é um driver ADO.NET para TDengine escrito inteiramente em C# pela equipe NewLife. O transporte é escolhido pela URI do servidor: `http://` usa a API REST, `ws://` usa WebSocket e `tcp://` usa o protocolo RPC nativo legado. REST e WebSocket passam pelo **taosAdapter** (porta 6041) e não exigem biblioteca nativa; o RPC nativo atende ao **TDengine 2.x**. O pacote usa licença MIT, cobre de `net45` a `net11.0` e integra-se ao ecossistema de dados NewLife via `DbProviderFactory`.

**Conteúdo**: Início rápido · Modos de conexão · Recursos · Tipos de dados · Compatibilidade · Documentação · Mapa do ecossistema · Equipe · Licença

## Início rápido

### Instalação

```bash
dotnet add package NewLife.TDengine
```

### Modos de conexão

O modo de conexão é deduzido do prefixo do endereço do servidor, sem configuração extra:

| URI | Modo | Porta padrão | Requer taosAdapter | Indicado para |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | Sim | Consultas simples, administração e acesso entre versões |
| `ws://host` | WebSocket | 6041 | Sim | Recomendado: SQL e blocos de resultado binários |
| `tcp://host` | RPC nativo 2.x | 6030 | Não | TDengine 2.x legado (conexão e versão) |

Sem esquema na URI, assume-se `tcp://`; `https://` e `wss://` usam a porta 443 por padrão.

### Exemplo ADO.NET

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

### Exemplo TdClient

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## Por que NewLife.TDengine

- **REST e WebSocket totalmente gerenciados**: sem `taos.dll` e sem exigir a versão exata do cliente C no servidor de aplicação.
- **Uma API, três transportes**: basta mudar o esquema da URI para alternar entre REST, WebSocket e RPC nativo.
- **Detecção automática de esquema**: `http://`, `ws://` e `tcp://` são reconhecidos com portas padrão adequadas.
- **Diagnóstico claro**: em caso de falha, a mensagem orienta iniciar o taosAdapter e verificar a porta 6041.
- **Integração com NewLife**: implementa `DbProviderFactory`, permitindo uso direto por XCode e outros consumidores ADO.NET.
- **Licença MIT**: adequada a projetos comerciais e ambientes de substituição tecnológica.

### Desempenho e comparação

Os números abaixo vêm de um teste na mesma máquina contra o conector oficial de C# (`TDengine.Connector`, `protocol=WebSocket`) (BenchmarkDotNet ShortRun, TDengine 3.3.6.13, novembro de 2026; servidor em uma VM Linux local). O modo Native do conector oficial não faz parte desta comparação. Os resultados variam com hardware, rede e distribuição dos dados e servem apenas como referência; o método completo e os dados brutos estão no [relatório de desempenho](Doc/性能测试报告.md).

| Cenário | NewLife.TDengine | Conector oficial de C# |
|---------|------------------|------------------------|
| Inserção de 1 / 1000 linhas | 0.56 / 3.84 ms, 3.4 / 247 KB alocados | 0.61 / 4.35 ms, 10.1 / 321 KB alocados |
| Inserção de 1000 linhas em line protocol | 2.80 ms, 204 KB alocados | Sem entrada equivalente na camada ADO.NET |
| Varredura de 1 milhão de linhas | 304 ms, 45.2 MB alocados | 327 ms, 169.7 MB alocados |
| Leitura de todas as colunas de 100 mil linhas (mapeamento de entidades) | 49.9 ms, 7.65 MB alocados | 57.8 ms, 41.1 MB alocados |
| Consulta pontual com conexão reutilizada | 2.04 ms, 4.93 KB alocados | 1.80 ms, 15.79 KB alocados |
| Consulta pontual com conexão por comando | 2.32 ms, 12.8 KB alocados | 4.26 ms, 68.7 KB alocados |
| Consulta pontual com 8 conexões em paralelo | 4.5k ops/s, 4.81 MB alocados | 5.1k ops/s, 12.38 MB alocados |

No geral, escrita, leitura em massa, leitura com mapeamento de entidades e conexão por comando são iguais ou mais rápidas, com muito menos alocações. Consultas pontuais em uma única conexão e em paralelo são cerca de 11%-13% mais lentas, mas ainda usam menos memória. Agregações e consultas por janela temporal são dominadas pelo servidor e ficam praticamente iguais.

Os dois drivers são complementares, não substitutos:

| Aspecto | NewLife.TDengine | Conector oficial de C# |
|---------|------------------|------------------------|
| Conexão | REST, WebSocket (`/ws` com fallback para `/rest/ws`) e RPC 2.x legado; totalmente gerenciado | Native (padrão) e WebSocket; o modo Native exige a biblioteca cliente do TDengine |
| Parâmetros | Parâmetros nomeados/posicionais no cliente | Binding de parâmetros STMT2 no servidor |
| Adaptador de dados | `DbDataAdapter.Fill` e `GetSchemaTable()` | A fábrica ADO.NET não fornece `DbDataAdapter` |
| Pool de conexões | Pool de sessões WebSocket ativado por padrão; também suporta failover, reconexão automática e timeouts de leitura/escrita | Sem pool no nível ADO.NET; cada abertura faz um novo handshake |
| Assinatura de dados | TMQ não implementado | TMQ suportado |

O conector oficial é a melhor escolha para acesso Native direto ao taosd (sem taosAdapter), binding STMT2 ou assinaturas TMQ. Este driver é a melhor escolha para implantação totalmente gerenciada, ambientes somente HTTP e integração ADO.NET/ORM como XCode e Cube. A matriz completa de recursos está na [análise de concorrentes](Doc/竞品分析.md).

## Recursos

| Recurso | Descrição |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| Transporte REST | `POST /rest/sql[/db]`, autenticação Basic e Bearer |
| Transporte WebSocket | Protocolo nativo `/ws` com fallback para `/rest/ws`; consultas JSON e blocos binários de resultados |
| RPC nativo legado | Conexão TDengine 2.x e consulta de versão |
| Parâmetros | Substituição no cliente com escape, datas, booleanos e arrays de bytes |
| Tipos | BOOL, inteiros, reais, BINARY, NCHAR, TIMESTAMP, JSON, VARBINARY, DECIMAL, BLOB, GEOMETRY |
| Assíncrono | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| Integração com ORM | `GetSchemaTable()` e `DbDataAdapter.Fill` |
| Pool de conexões | Pool de sessões WebSocket (`Pooling`, `PoolIdleTimeout`, `ClearPool`) |
| Resiliência de conexão | Failover de vários endereços, reconexão automática, timeouts de leitura/escrita, timeout/cancelamento de comando e compressão de transporte |
| Escrita Schemaless | `WriteSchemalessAsync` com line protocol, Telnet e JSON |
| Preparação STMT2 | `TdPreparedStatement.PrepareAsync`; a execução do binding aguarda uma correção do servidor |
| Transações | TDengine não suporta; `BeginTransaction` lança `NotSupportedException` |
| Documentação multilíngue | 11 idiomas de README e README NuGet gerado |

## Tipos de dados

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal` (texto quando fora do intervalo) |

## Compatibilidade

| Item | Suporte |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
| TDengine 3.x | REST e WebSocket via taosAdapter |
| TDengine 2.x | Conexão RPC nativa e consulta de versão (SQL completo não implementado) |
| taosAdapter | Necessário para REST/WebSocket; incluído no pacote do servidor TDengine |
| Dependências nativas | Nenhuma para REST/WebSocket |
| Transações | Não suportadas |
| Escrita Schemaless | Line protocol, Telnet e JSON via WebSocket |
| STMT2 | Preparação disponível; a execução do binding aguarda uma correção no taosAdapter 3.3.6.13 |
| TMQ | Não implementado |
| AOT / trimming | Testado com NativeAOT para REST e WebSocket |

## Documentação relacionada

| Documento | Descrição |
|----------|-------------|
| [Requisitos](Doc/需求文档.md) | Visão, módulos, escopo e itens adiados |
| [Lista de recursos](Doc/功能清单.md) | Estado de implementação, testes e comentários |
| [Arquitetura](Doc/架构设计.md) | Camadas, transportes, diagramas e decisões |
| [Análise de concorrentes](Doc/竞品分析.md) | Conectores oficiais e da comunidade |
| [Análise de protocolo](Doc/协议分析.md) | Formatos RPC 2.x, REST e WebSocket |
| [Relatório de desempenho](Doc/性能测试报告.md) | Teste comparativo na mesma máquina contra o conector oficial de C# |
| [README em inglês](README.md) | Documentação em inglês mantida no mesmo lote |

## Mapa do ecossistema

NewLife é um ecossistema em camadas de projetos open source versionados de forma independente. O mapa abaixo é compartilhado literalmente por todos os repositórios NewLife; cada projeto tem links para o seu repositório e para o seu pacote principal no NuGet.

| Projeto | O que faz | Downloads |
| --- | --- | --- |
| **Base** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | Log, configuração, cache, rede, serialização, agendamento e rastreamento APM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | Middleware de dados: tabelas únicas na escala de dezenas de bilhões de linhas, particionamento automático, separação de leitura e escrita, mais de 10 bancos de dados. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | Biblioteca de rede de alto desempenho: 1,77M pps / 14,5 Gbps em uma máquina (TCP 1KB, 2026-10), 4M de conexões TCP persistentes. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | Framework de comunicação por protocolo e RPC para aplicações cliente/servidor e dispositivos IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | Instala aplicações .NET como daemons do sistema operacional: serviços do Windows e systemd do Linux. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | Modelos de projeto `dotnet new` para console, web, API, serviço, dados e IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **Dados e mensagens** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Cliente Redis com latência em microssegundos, milhões de operações por segundo e filas de mensagens integradas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Cliente RocketMQ totalmente gerenciado para Apache RocketMQ e Alibaba Cloud Message Queue. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | Cliente e servidor MQTT, incluindo conectividade com o Alibaba Cloud IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | Banco de dados híbrido em C#: embarcado ou em rede, relacional, séries temporais, fila de mensagens e KV em um só. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | Driver MySql e camada auxiliar construídos sobre a pilha de dados NewLife. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | Driver ADO.NET do TDengine totalmente gerenciado, com transportes REST, WebSocket e RPC nativo, sem dependências nativas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | Driver ADO.NET Presto/Trino em C# puro, sem dependências de terceiros e com integração ao XCode ORM. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web e distribuído** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | Framework de plataforma administrativa rápida: permissões, SSO, servidor OAuth e scaffolding CRUD. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Exemplo desacoplado do Cube: backend WebAPI com Swagger e clientes React, Vue e Blazor. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | Plataforma de serviços distribuídos: gestão de nós, APM, centro de configuração, registro e centro de publicação. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | Plataforma distribuída de tarefas e agendamento de dados em tempo real, com particionamento, repetição e reprocessamento. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **IA e visão** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | Cliente unificado para 46 provedores de LLM, além do ChatAI, uma aplicação web de chat pronta para uso. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | Base de imagens totalmente gerenciada: modelo de pixels, contratos de codec, desenho e metadados sem dependências nativas. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | Algoritmos de visão: OCR, códigos de barras, detecção de objetos e reconhecimento facial sobre o NewLife.Imaging. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | Aprendizado de máquina tabular para .NET: transforme tabelas de banco de dados e planilhas Excel em modelos de previsão e classificação implantáveis. | — |
| **Industrial e IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | Biblioteca padrão de IoT que define contratos de protocolo e abstrações de dispositivos. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | Implementação Modbus TCP/RTU/ASCII sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | Protocolo Siemens PLC sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | Protocolo Omron PLC sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | Protocolo Mitsubishi Melsec PLC sobre NewLife.IoT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Driver de comunicação para CLPs Schneider baseado em Modbus TCP. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | Cliente OPC para acesso a dados industriais. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | Pilha do protocolo de automação predial BACnet. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | Protocolo LoRaWAN de baixo consumo para conectividade IoT de longo alcance. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | Plataforma IoT de código aberto leve, com gestão de gateways e dispositivos. | — |
| **Telemática veicular** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | Protocolo de posicionamento veicular JT/T 808: mais de 70 corpos de mensagem, 2011/2013/2019. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | Protocolo plataforma-a-plataforma JT/T 809 para autoridades de transporte. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | Vídeo veicular JT/T 1078: análise RTP, remux para FLV/fMP4 e transmissão ao vivo. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **Componentes de domínio** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Um pacote para Excel, Word, PPT, PDF e mais de 15 formatos de documento. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | Áudio multiplataforma: codecs, E/S de dispositivos, DSP, contêineres e streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | Codecs de vídeo, formatos de contêiner, processamento de frames e streaming. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | Interface unificada sobre Baidu, AMap, Tencent e Tianditu, com geocodificação e conversão de coordenadas. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | Geolocalização IPv4 com banco de dados offline mapeado em memória e API online como alternativa. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | Biblioteca de identificação de feriados chineses e dias de compensação, com dados anuais integrados e suporte a festivais lunares, totalmente offline. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **Ferramentas e produtos** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | Caixa de ferramentas do desenvolvedor: rede, porta serial, criptografia, regex, Modbus e MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | Extensões para testes unitários: classes base, testes orientados a dados e auxiliares de injeção de dependência. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | Sistema auto-hospedado de gerenciamento de código-fonte Git. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | Instala automaticamente o runtime .NET correspondente quando iniciado em um host mais antigo. | — |

> Os badges mostram o pacote principal de cada projeto; pacotes de tema, extensão e satélites estão listados nas respectivas páginas do NuGet. Os mais de 30 pacotes não listados aqui (FTP, extensões do Office, drivers de protocolo e outros) estão disponíveis na [organização NewLifeX](https://github.com/NewLifeX) e em [newlifex.com](https://newlifex.com).

## Equipe

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

Fundada em 2002, a equipe NewLife dedica-se há mais de duas décadas ao ecossistema .NET e de IoT, mantém cerca de 100 projetos de código aberto e oferece soluções integradas de software e hardware para os setores de energia, logística, saúde, controle industrial e internet. Seguimos o lema "não há hierarquia no aprendizado — o domínio conquista o respeito".

Website: https://newlifex.com · Organização de código aberto: https://github.com/NewLifeX

<details>
<summary>Conta oficial no WeChat: 智能大石头 (escaneie para seguir)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## Licença

Este projeto é licenciado sob a licença MIT. Consulte [LICENSE](LICENSE) para mais detalhes.