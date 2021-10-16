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
        Submit,
        Query,
        Fetch,
        UpdateTagVal,
        Dummy1,
        Dummy2,
        Dummy3,

        Connect = 22,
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

        CreateTable = 58,
        DropTable,
        AlterTable,
        TableMeta,

        HeartBeat = 72,
    }
}