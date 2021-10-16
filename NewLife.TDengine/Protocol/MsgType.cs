using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NewLife.TDengine.Protocol
{
    /// <summary>消息类型</summary>
    public enum MsgType
    {
        Null = 0,

        /// <summary>添删改</summary>
        Submit,
        /// <summary>添删改响应</summary>
        SubmitResponse,
        /// <summary>查询</summary>
        Query,
        /// <summary>查询响应</summary>
        QueryResponse,
        /// <summary>获取结果</summary>
        Fetch,
        /// <summary>获取结果响应</summary>
        FetchResponse,
        UpdateTagVal,
        UpdateTagValResponse,
        Dummy1,
        Dummy2,
        Dummy3,

        Connect = 43,
        ConnectResponse,
        CreateAcct,
        AlterAcct,
        DropAcct,
        CreateUser,
        AlterUser,
        DropUser,
        CreateDataNode,
        DropDataNode,
        CreateDb,
        CreateFunction,
        DropDb,
        DropFunction,
        UseDb,
        AlterDb,

        CreateTable = 75,
        CreateTableResponse,
        DropTable,
        DropTableResponse,
        AlterTable,
        AlterTableResponse,
        TableMeta = 81,
        TableMetaResponse,
        MultiTableMeta = 88,
        MultiTableMetaResponse,

        HeartBeat = 72,
    }
}