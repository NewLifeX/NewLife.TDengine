# NewLife.TDengine — 순수 C# TDengine ADO.NET 드라이버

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
🌐 [English](README.md) | [简体中文](README.zh-CN.md) | [繁體中文](README.zh-TW.md) | [Español](README.es.md) | [Deutsch](README.de.md) | [日本語](README.ja.md) | [Français](README.fr.md) | [Português](README.pt.md) | [Русский](README.ru.md) | [العربية](README.ar.md)
<!-- lang:end -->

**NewLife.TDengine**은 NewLife 팀이 만든 순수 C# TDengine ADO.NET 드라이버입니다. 서버 URI에 따라 전송 방식을 자동 선택합니다. `http://`는 REST, `ws://`는 WebSocket, `tcp://`는 기존 네이티브 RPC를 사용합니다. REST와 WebSocket은 **taosAdapter**(6041 포트)를 거치며 네이티브 라이브러리가 필요 없고, 네이티브 RPC는 구버전 **TDengine 2.x**를 대상으로 합니다. MIT 라이선스이며 `net45`부터 `net11.0`까지 지원하고, `DbProviderFactory`를 통해 NewLife 데이터 생태계와 연동됩니다.

**목차**: 빠른 시작 · 연결 모드 · 기능 · 데이터 형식 · 호환성 · 관련 문서 · 생태계 지도 · 뉴라이프 개발팀 · 라이선스

## 빠른 시작

### 설치

```bash
dotnet add package NewLife.TDengine
```

### 연결 모드

연결 모드는 서버 주소 접두사로 결정되며 추가 설정이 필요 없습니다.

| URI | 모드 | 기본 포트 | taosAdapter 필요 | 적합한 용도 |
|-----|------|:------------:|:--------------------:|----------|
| `http://host` | REST | 6041 | 예 | 단순 조회, 관리, 버전 간 접근 |
| `ws://host` | WebSocket | 6041 | 예 | 권장: SQL과 바이너리 결과 블록 |
| `tcp://host` | 네이티브 RPC 2.x | 6030 | 아니요 | 구버전 TDengine 2.x(연결과 버전만 지원) |

URI에 스킴이 없으면 `tcp://`로 간주하며, `https://`와 `wss://`의 기본 포트는 443입니다.

### ADO.NET 예제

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

### TdClient 예제

```csharp
using NewLife.TDengine;

using var client = new TdClient { Server = "http://127.0.0.1:6041", Database = "test" };
var result = await client.ExecuteAsync("SELECT SERVER_VERSION()");
Console.WriteLine(result.Rows[0][0]);
```

## NewLife.TDengine을 선택하는 이유

- **REST와 WebSocket 완전 관리형**: 애플리케이션 서버에 `taos.dll`이나 버전이 일치하는 C 클라이언트가 필요 없습니다.
- **하나의 API, 세 가지 전송**: URI 스킴만 바꾸면 REST, WebSocket, 네이티브 RPC를 전환할 수 있습니다.
- **스킴 자동 감지**: `http://`, `ws://`, `tcp://`를 인식하고 합리적인 기본 포트를 적용합니다.
- **명확한 진단**: 연결 실패 시 taosAdapter 시작과 6041 포트 확인을 안내합니다.
- **NewLife 생태계 연동**: `DbProviderFactory`를 구현하여 XCode 등 ADO.NET 사용자가 바로 사용할 수 있습니다.
- **MIT 라이선스**: 상용 프로젝트와 국산화 환경에 적합합니다.

### 성능 및 비교

아래 수치는 공식 C# 커넥터(`TDengine.Connector`, `protocol=WebSocket`)와 동일 머신에서 비교한 결과입니다(BenchmarkDotNet ShortRun, TDengine 3.3.6.13, 2026년 11월, 서버는 로컬 Linux VM에서 실행). 공식 커넥터의 Native 모드는 이 비교에 포함되지 않습니다. 하드웨어, 네트워크, 데이터 분포에 따라 달라질 수 있으므로 선택 참고용으로만 사용하십시오. 전체 방법과 원시 데이터는 [성능 테스트 보고서](Doc/性能测试报告.md)를 참조하십시오.

| 시나리오 | NewLife.TDengine | 공식 C# 커넥터 |
|----------|------------------|----------------|
| 1행 / 1000행 쓰기 | 0.56 / 3.84 ms, 할당 3.4 / 247 KB | 0.61 / 4.35 ms, 할당 10.1 / 321 KB |
| 1000행 라인 프로토콜 쓰기 | 2.80 ms, 할당 204 KB | ADO.NET 계층에 해당 진입점 없음 |
| 100만 행 스캔 | 304 ms, 할당 45.2 MB | 327 ms, 할당 169.7 MB |
| 10만 행 전체 열 읽기(엔터티 매핑) | 49.9 ms, 할당 7.65 MB | 57.8 ms, 할당 41.1 MB |
| 연결 재사용 시 점 조회 | 2.04 ms, 할당 4.93 KB | 1.80 ms, 할당 15.79 KB |
| 명령마다 연결하는 점 조회 | 2.32 ms, 할당 12.8 KB | 4.26 ms, 할당 68.7 KB |
| 8개 연결 동시 점 조회 | 4.5k 회/초, 할당 4.81 MB | 5.1k 회/초, 할당 12.38 MB |

전반적으로 쓰기, 대량 읽기, 엔터티 매핑 읽기, 명령별 연결에서는 동등하거나 더 빠르며 할당 메모리는 크게 낮습니다. 단일 연결 점 조회와 동시 점 조회는 약 11%~13% 느리지만 메모리 사용량은 여전히 낮습니다. 집계와 시간 창 쿼리는 서버가 주도하므로 거의 동등합니다.

두 드라이버는 대체가 아니라 상호 보완 관계입니다.

| 항목 | NewLife.TDengine | 공식 C# 커넥터 |
|------|------------------|----------------|
| 연결 방식 | REST, WebSocket(`/ws`, `/rest/ws` 폴백), 레거시 2.x RPC. 완전 관리형 | Native(기본) 및 WebSocket. Native 모드는 TDengine 클라이언트 라이브러리 필요 |
| 매개변수 | 클라이언트 측 이름/위치 매개변수 | 서버 측 STMT2 매개변수 바인딩 |
| 데이터 어댑터 | `DbDataAdapter.Fill` 및 `GetSchemaTable()` 제공 | ADO.NET 팩토리에서 `DbDataAdapter` 미제공 |
| 연결 풀 | WebSocket 세션 풀이 기본 활성화. 장애 조치, 자동 재연결, 읽기/쓰기 시간 초과 지원 | ADO.NET 수준 연결 풀 없음. 열 때마다 새로 핸드셰이크 |
| 데이터 구독 | TMQ 미구현 | TMQ 지원 |

Native 직접 연결(taosAdapter 미경유), STMT2 바인딩 또는 TMQ 구독이 필요하면 공식 커넥터가 적합합니다. 완전 관리형 배포, HTTP만 개방된 환경, XCode/Cube 등 ADO.NET/ORM 통합이 필요하면 이 프로젝트가 적합합니다. 전체 기능 매트릭스는 [경쟁 분석](Doc/竞品分析.md)을 참조하십시오.

## 기능

| 기능 | 설명 |
|---------|-------------|
| ADO.NET | `Connection` / `Command` / `DataReader` / `Parameter` / `Factory` |
| REST 전송 | `POST /rest/sql[/db]`, Basic 및 Bearer 인증 |
| WebSocket 전송 | `/ws` 네이티브 프로토콜, `/rest/ws` 폴백 가능. JSON 조회 + 바이너리 결과 블록 |
| 기존 네이티브 RPC | TDengine 2.x 연결 핸드셰이크와 버전 조회 |
| 매개변수 | 클라이언트 치환, 이스케이프, 날짜, 부울, 바이트 배열 지원 |
| 형식 매핑 | BOOL, 정수, 부동소수점, BINARY, NCHAR, TIMESTAMP, JSON, VARBINARY, DECIMAL, BLOB, GEOMETRY |
| 비동기 | `OpenAsync` / `ExecuteReaderAsync` / `ExecuteScalarAsync` / `ExecuteNonQueryAsync` |
| ORM 통합 | `GetSchemaTable()` 및 `DbDataAdapter.Fill` |
| 연결 풀 | WebSocket 세션 풀(`Pooling`, `PoolIdleTimeout`, `ClearPool`) |
| 연결 복원력 | 다중 주소 장애 조치, 자동 재연결, 읽기/쓰기 시간 초과, 명령 시간 초과/취소, 전송 압축 |
| Schemaless 쓰기 | `WriteSchemalessAsync`. 라인 프로토콜, Telnet, JSON 지원 |
| STMT2 준비 | `TdPreparedStatement.PrepareAsync`. 바인딩 실행은 서버 측 수정 대기 |
| 트랜잭션 | TDengine은 지원하지 않음. `BeginTransaction`은 `NotSupportedException` 발생 |
| 다국어 문서 | 11개 언어 README와 생성된 NuGet README |

## 데이터 형식

| TDengine | .NET |
|----------|------|
| TIMESTAMP | `DateTime` |
| BOOL | `Boolean` |
| TINYINT / SMALLINT / INT / BIGINT | `SByte` / `Int16` / `Int32` / `Int64` |
| TINYINT UNSIGNED / SMALLINT UNSIGNED / INT UNSIGNED / BIGINT UNSIGNED | `Byte` / `UInt16` / `UInt32` / `UInt64` |
| FLOAT / DOUBLE | `Single` / `Double` |
| BINARY / VARBINARY / BLOB / GEOMETRY / JSON | `Byte[]` |
| NCHAR | `String` |
| DECIMAL | `Decimal`(범위 초과 시 문자열) |

## 호환성

| 항목 | 지원 |
|------|---------|
| .NET | `net45` / `net461` / `netstandard2.0` / `netstandard2.1` / `net6.0` / `net8.0` / `net10.0` / `net11.0` |
| TDengine 3.x | taosAdapter를 통한 REST 및 WebSocket |
| TDengine 2.x | 네이티브 RPC 연결과 버전 조회(전체 SQL 미구현) |
| taosAdapter | REST/WebSocket에 필요하며 TDengine 서버 패키지에 포함 |
| 네이티브 의존성 | REST/WebSocket에는 없음 |
| 트랜잭션 | 지원하지 않음 |
| Schemaless 쓰기 | WebSocket을 통한 라인 프로토콜, Telnet, JSON |
| STMT2 | 준비 가능. 바인딩 실행은 taosAdapter 3.3.6.13 수정 대기 |
| TMQ | 미구현 |
| AOT / 트리밍 | REST 및 WebSocket을 NativeAOT로 스모크 테스트 완료 |

## 관련 문서

| 문서 | 설명 |
|----------|-------------|
| [요구사항](Doc/需求文档.md) | 비전, 모듈, 범위, 보류 항목 |
| [기능 목록](Doc/功能清单.md) | 구현·테스트·주석 3축 상태 |
| [아키텍처](Doc/架构设计.md) | 계층, 전송, 시퀀스, 설계 결정 |
| [경쟁 분석](Doc/竞品分析.md) | 공식 및 커뮤니티 커넥터 비교 |
| [프로토콜 분석](Doc/协议分析.md) | RPC 2.x, REST, WebSocket 와이어 형식 |
| [성능 테스트 보고서](Doc/性能测试报告.md) | 공식 C# 커넥터와의 동일 머신 벤치마크 |
| [English README](README.md) | 영어 문서, 동일 배치에서 유지 |

## 생태계 지도

NewLife는 독립적으로 버전이 관리되는 오픈소스 프로젝트의 계층형 생태계입니다. 아래 지도는 모든 NewLife 리포지토리에서 그대로 동일하게 공유되며, 각 프로젝트는 코드 리포지토리와 기본 NuGet 패키지로 연결됩니다.

| 프로젝트 | 한 줄 소개 | 다운로드 |
| --- | --- | --- |
| **기반** | | |
| [NewLife.Core](https://github.com/NewLifeX/X) | 로깅, 구성, 캐시, 네트워크, 직렬화, 스케줄링, APM 추적. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Core?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Core) |
| [NewLife.XCode](https://github.com/NewLifeX/NewLife.XCode) | 데이터 미들웨어: 단일 테이블 수백억 건, 자동 분할 테이블, 읽기/쓰기 분리, 10여 종 데이터베이스 지원. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCode?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCode) |
| [NewLife.Net](https://github.com/NewLifeX/NewLife.Net) | 고성능 네트워크 라이브러리: 단일 노드 177만 pps, 14.5 Gbps(TCP 1KB, 2026-10 실측), 400만 Tcp 장기 연결. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Net?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Net) |
| [NewLife.Remoting](https://github.com/NewLifeX/NewLife.Remoting) | CS 애플리케이션과 IoT 장치를 위한 프로토콜 통신 및 RPC 프레임워크. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Remoting?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Remoting) |
| [NewLife.Agent](https://github.com/NewLifeX/NewLife.Agent) | .NET 애플리케이션을 운영체제 데몬으로 설치: Windows 서비스와 Linux systemd. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Agent?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Agent) |
| [NewLife.Templates](https://github.com/NewLifeX/NewLife.Zero) | 콘솔, Web, API, 서비스, 데이터, IoT용 `dotnet new` 프로젝트 템플릿. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Templates?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Templates) |
| **데이터 및 메시징** | | |
| [NewLife.Redis](https://github.com/NewLifeX/NewLife.Redis) | Redis 클라이언트: 마이크로초 수준 지연, 백만 수준 처리량, 메시지 큐 내장. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Redis?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Redis) |
| [NewLife.RocketMQ](https://github.com/NewLifeX/NewLife.RocketMQ) | Apache RocketMQ와 알리바바 클라우드 메시지 큐를 지원하는 순수 관리형 RocketMQ 클라이언트. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.RocketMQ?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.RocketMQ) |
| [NewLife.MQTT](https://github.com/NewLifeX/NewLife.MQTT) | MQTT 클라이언트와 서버, 알리바바 클라우드 IoT 연결 포함. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MQTT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MQTT) |
| [NewLife.NovaDb](https://github.com/NewLifeX/NewLife.NovaDb) | C# 하이브리드 데이터베이스: 임베디드/네트워크 두 모드, 관계형, 시계열, 메시지 큐, KV를 하나로. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.NovaDb?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.NovaDb) |
| [NewLife.MySql](https://github.com/NewLifeX/NewLife.MySql) | NewLife 데이터 스택 위에 구축한 MySql 드라이버와 도우미 계층. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.MySql?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.MySql) |
| [NewLife.TDengine](https://github.com/NewLifeX/NewLife.TDengine) | REST, WebSocket, 네이티브 RPC를 지원하는 순수 관리형 TDengine ADO.NET 드라이버입니다. 네이티브 의존성이 없습니다. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.TDengine?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.TDengine) |
| [NewLife.Presto](https://github.com/NewLifeX/NewLife.Presto) | 서드파티 의존성 없이 XCode ORM과 연동되는 순수 C# Presto/Trino ADO.NET 드라이버입니다. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Presto?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Presto) |
| **Web 및 분산** | | |
| [NewLife.Cube](https://github.com/NewLifeX/NewLife.Cube) | 빠른 관리 플랫폼 프레임워크: 권한, SSO, OAuth 서버, CRUD 스캐폴딩. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube) |
| [NewLife.Cube.React](https://github.com/NewLifeX/NewLife.Cube.React) | Cube 프런트엔드 분리 예제입니다. WebAPI 백엔드 + Swagger와 React/Vue/Blazor 클라이언트를 제공합니다. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Cube.React?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Cube.React) |
| [Stardust](https://github.com/NewLifeX/Stardust) | 분산 서비스 플랫폼: 노드 관리, APM, 구성 센터, 등록 센터, 배포 센터. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Stardust?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Stardust) |
| [AntJob](https://github.com/NewLifeX/AntJob) | 샤딩, 재시도, 백필을 지원하는 분산 작업 및 실시간 데이터 스케줄링 플랫폼. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AntJob?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AntJob) |
| **AI 및 비전** | | |
| [NewLife.AI](https://github.com/NewLifeX/NewLife.AI) | 46개 LLM 공급자를 통합 연결하는 클라이언트와 바로 사용할 수 있는 ChatAI 웹 채팅 애플리케이션. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.AI?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.AI) |
| [NewLife.Imaging](https://github.com/NewLifeX/NewLife.Imaging) | 순수 관리형 이미징 기반 라이브러리입니다. 픽셀 모델, 코덱 계약, 그리기, 메타데이터를 제공하며 네이티브 의존성이 없습니다. | — |
| [NewLife.Vision](https://github.com/NewLifeX/NewLife.Vision) | OCR, 바코드, 객체 감지, 얼굴 인식을 NewLife.Imaging 위에 구축하는 비전 알고리즘 라이브러리입니다. | — |
| [NewLife.ML](https://github.com/NewLifeX/NewLife.ML) | .NET용 표 형식 머신러닝입니다. 데이터베이스 테이블과 Excel 시트를 배포 가능한 예측·분류 모델로 바꿉니다. | — |
| **산업 및 IoT** | | |
| [NewLife.IoT](https://github.com/NewLifeX/NewLife.IoT) | 프로토콜 계약과 장치 추상을 정의하는 IoT 표준 라이브러리. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IoT?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IoT) |
| [NewLife.Modbus](https://github.com/NewLifeX/NewLife.Modbus) | NewLife.IoT 기반으로 구현한 Modbus TCP/RTU/ASCII. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Modbus?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Modbus) |
| [NewLife.Siemens](https://github.com/NewLifeX/NewLife.Siemens) | NewLife.IoT 기반으로 구현한 지멘스 PLC 프로토콜. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Siemens?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Siemens) |
| [NewLife.Omron](https://github.com/NewLifeX/NewLife.Omron) | NewLife.IoT 기반으로 구현한 오므론 PLC 프로토콜. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Omron?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Omron) |
| [NewLife.Melsec](https://github.com/NewLifeX/NewLife.Melsec) | NewLife.IoT 기반으로 구현한 미쓰비시 Melsec PLC 프로토콜. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Melsec?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Melsec) |
| [NewLife.Schneider](https://github.com/NewLifeX/NewLife.Schneider) | Modbus TCP 기반 슈나이더 PLC 통신 드라이버입니다. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Schneider?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Schneider) |
| [NewLife.OPC](https://github.com/NewLifeX/NewLife.OPC) | 산업 데이터 수집용 OPC 클라이언트. | — |
| [NewLife.BACnet](https://github.com/NewLifeX/NewLife.BACnet) | BACnet 빌딩 자동화 프로토콜 스택. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.BACnet?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.BACnet) |
| [NewLife.LoRa](https://github.com/NewLifeX/NewLife.LoRa) | 초저전력 장거리 IoT 통신 프로토콜 LoRaWAN입니다. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.LoRa?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.LoRa) |
| [ZeroIoT](https://github.com/NewLifeX/ZeroIoT) | 게이트웨이와 장치 관리를 갖춘 경량 오픈소스 IoT 플랫폼. | — |
| **차량 텔레매틱스** | | |
| [NewLife.JT808](https://github.com/NewLifeX/NewLife.JT808) | JT/T 808 차량 위치 프로토콜: 70개 이상 메시지 본문, 2011/2013/2019 지원. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT808?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT808) |
| [NewLife.JT809](https://github.com/NewLifeX/NewLife.JT809) | 운송 관리 부서를 위한 JT/T 809 플랫폼 간 프로토콜. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT809?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT809) |
| [NewLife.JT1078](https://github.com/NewLifeX/NewLife.JT1078) | JT/T 1078 차량용 비디오: RTP 파싱, FLV/fMP4 리먹싱, 라이브 스트리밍. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.JT1078?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.JT1078) |
| **도메인 컴포넌트** | | |
| [NewLife.Office](https://github.com/NewLifeX/NewLife.Office) | Excel, Word, PPT, PDF 등 15개 이상 문서 형식을 하나의 패키지로. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Office?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Office) |
| [NewLife.Audio](https://github.com/NewLifeX/NewLife.Audio) | 크로스 플랫폼 오디오: 코덱, 장치 IO, DSP, 컨테이너, 스트리밍. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Audio?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Audio) |
| [NewLife.Video](https://github.com/NewLifeX/NewLife.Video) | 비디오 코덱, 컨테이너 형식, 프레임 처리, 스트리밍. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Video?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Video) |
| [NewLife.Map](https://github.com/NewLifeX/NewLife.Map) | 바이두/고덕/텐센트/톈디투 지도 통합 인터페이스, 지오코딩과 좌표 변환 지원. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Map?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Map) |
| [NewLife.IP](https://github.com/NewLifeX/NewLife.IP) | IPv4 위치 정보: 오프라인 메모리 매핑 데이터베이스와 온라인 API 이중 소스. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.IP?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.IP) |
| [NewLife.Holiday](https://github.com/NewLifeX/NewLife.Holiday) | 중국 공휴일과 대체 근무일을 판별하는 라이브러리입니다. 연도별 공휴일 데이터와 음력 명절을 지원하며 완전히 오프라인으로 동작합니다. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.Holiday?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.Holiday) |
| **도구 및 제품** | | |
| [CrazyCoder](https://github.com/NewLifeX/XCoder) | 개발자 도구 모음: 네트워크, 시리얼 포트, 암호화, 정규식, Modbus, MQTT. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.XCoder?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.XCoder) |
| [NewLife.UnitTest](https://github.com/NewLifeX/NewLife.UnitTest) | 단위 테스트 확장 라이브러리입니다. 테스트 기본 클래스, 데이터 기반 테스트, 의존성 주입 도우미를 제공합니다. | [![NuGet](https://img.shields.io/nuget/dt/NewLife.UnitTest?style=flat-square&logo=nuget&label=downloads)](https://www.nuget.org/packages/NewLife.UnitTest) |
| [GitCandy](https://github.com/NewLifeX/GitCandy) | 셀프 호스팅 Git 소스 코드 관리 시스템. | — |
| [LuckyClover](https://github.com/NewLifeX/LuckyClover) | 구버전 호스트에서 시작할 때 일치하는 .NET 런타임을 자동으로 설치합니다. | — |

> 배지는 각 프로젝트의 기본 패키지를 나타냅니다. 테마, 확장, 위성 패키지는 해당 NuGet 페이지에서 확인하세요. 여기에 나열하지 않은 30여 개 패키지(FTP, Office 확장, 각종 프로토콜 드라이버 등)는 [NewLifeX 조직](https://github.com/NewLifeX)과 [newlifex.com](https://newlifex.com)에서 확인할 수 있습니다.

## 뉴라이프 개발팀

<img src="https://newlifex.com/logo.png" width="48" align="right" alt="NewLife" />

뉴라이프 팀(NewLife)은 2002년에 설립되어 20여 년간 .NET과 IoT 기술 생태계에 집중하며 100여 개의 오픈소스 프로젝트를 유지하고, 전력, 물류, 의료, 산업 제어, 인터넷 등 산업에 소프트웨어와 하드웨어를 아우르는 통합 솔루션을 제공해 왔습니다. "학문에는 선후가 없으며, 이룬 사람이 스승이다"라는 신조를 따릅니다.

웹사이트: https://newlifex.com · 오픈소스 조직: https://github.com/NewLifeX

<details>
<summary>위챗 공식 계정: 智能大石头(스캔하여 팔로우)</summary>

![智能大石头](https://newlifex.com/stone.jpg)

</details>

## 라이선스

이 프로젝트는 MIT 라이선스를 따릅니다. 자세한 내용은 [LICENSE](LICENSE)를 참고하세요.