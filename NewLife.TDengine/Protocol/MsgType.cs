namespace NewLife.TDengine.Protocol;

/// <summary>TDengine 2.x 消息类型</summary>
public enum MsgType
{
    /// <summary>空</summary>
    Null = 0,

    /// <summary>添删改</summary>
    Submit = 1,

    /// <summary>添删改响应</summary>
    SubmitResponse = 2,

    /// <summary>查询</summary>
    Query = 3,

    /// <summary>查询响应</summary>
    QueryResponse = 4,

    /// <summary>获取结果</summary>
    Fetch = 5,

    /// <summary>获取结果响应</summary>
    FetchResponse = 6,

    /// <summary>更新标签值</summary>
    UpdateTagVal = 7,

    /// <summary>更新标签值响应</summary>
    UpdateTagValResponse = 8,

    /// <summary>连接</summary>
    Connect = 43,

    /// <summary>连接响应</summary>
    ConnectResponse = 44,

    /// <summary>创建表</summary>
    CreateTable = 75,

    /// <summary>创建表响应</summary>
    CreateTableResponse = 76,

    /// <summary>删除表</summary>
    DropTable = 77,

    /// <summary>删除表响应</summary>
    DropTableResponse = 78,

    /// <summary>修改表</summary>
    AlterTable = 79,

    /// <summary>修改表响应</summary>
    AlterTableResponse = 80,
}