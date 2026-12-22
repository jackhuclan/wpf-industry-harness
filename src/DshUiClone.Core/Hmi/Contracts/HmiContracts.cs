using System.Globalization;

namespace DshUiClone.Core.Hmi.Contracts;

/// <summary>
/// 通用上位机 Agent 的核心数据契约（阶段 0 地基）。
///
/// 设计原则（来自 grilling 决策 D13）：
///  - 核心数据类型用「强类型 interface」固化，这是六类上位机 skill 能共享插件的唯一可能；
///  - 长尾/非标数据走事件总线的弱类型 topic 兜底，不在此处穷举。
///  - 本文件零 UI 依赖、零框架依赖，仅供插件与宿主骨架引用。
///
/// 命名约定：契约接口以「I」开头，位于 <see cref="DshUiClone.Core.Hmi.Contracts"/>；
/// 实现类与具体传输载体由各插件/宿主提供，不在核心库定义。
/// </summary>

/// <summary>
/// 所有 HMI 数据契约的公共基元：唯一标识、来源、时间戳。
/// 每种核心数据都携带可追踪的出处与时间，便于事件总线、日志与回放统一处理。
/// </summary>
public interface IHmiData
{
    /// <summary>该条数据的全局唯一标识（GUID 或业务主键）。</summary>
    string Id { get; }

    /// <summary>产生该数据的来源标识，如「device.plc.1」「alarm.engine」。</summary>
    string Source { get; }

    /// <summary>产生时刻（UTC）。</summary>
    DateTimeOffset Timestamp { get; }
}

/// <summary>
/// 实时点位：设备/工艺过程中的一个实时数值，是数据采集监控（SCADA）最基础的数据单元。
/// </summary>
public interface IRealtimePoint : IHmiData
{
    /// <summary>点位完整键，遵循 topic 命名规范：device.&lt;协议&gt;.&lt;设备id&gt;.&lt;点位&gt;，如 device.modbus.1.temp1。</summary>
    string PointKey { get; }

    /// <summary>点位名称（人类可读，如「炉温 1」）。</summary>
    string Name { get; }

    /// <summary>点位值（bool/double/int/string 等，由 ValueType 指示实际类型）。</summary>
    object Value { get; }

    /// <summary>值类型，用于事件总线弱类型 payload 的运行时还原。</summary>
    HmiValueKind ValueKind { get; }

    /// <summary>工程单位（如 ℃、MPa、rpm；无量纲可为 null）。</summary>
    string? Unit { get; }

    /// <summary>数据质量标志。</summary>
    HmiQuality Quality { get; }
}

/// <summary>报警事件：设备/工艺触发的告警。</summary>
public interface IAlarmEvent : IHmiData
{
    /// <summary>报警代码（业务唯一，如「TEMP_OVER」）。</summary>
    string AlarmCode { get; }

    /// <summary>报警严重级别。</summary>
    AlarmSeverity Severity { get; }

    /// <summary>触发该报警的点位键（关联 <see cref="IRealtimePoint.PointKey"/>）。</summary>
    string? PointKey { get; }

    /// <summary>报警文本描述。</summary>
    string Message { get; }

    /// <summary>报警状态。</summary>
    AlarmState State { get; }

    /// <summary>确认人（未确认时为 null）。</summary>
    string? AcknowledgedBy { get; }
}

/// <summary>
/// 配方：设备控制与工艺配方（recipe/调参）的核心单元。
/// 配方 = 一组命名参数的集合，可被加载/校验/下发到设备。
/// </summary>
public interface IRecipe : IHmiData
{
    /// <summary>配方名称（如「A 线-升温段-型号X」）。</summary>
    string Name { get; }

    /// <summary>配方版本号。</summary>
    string Version { get; }

    /// <summary>配方参数集合（键值对）。</summary>
    IReadOnlyDictionary<string, string> Parameters { get; }

    /// <summary>该配方适用的设备类型标识。</summary>
    string? DeviceType { get; }
}

/// <summary>
/// 设备状态：设备自身的运行/连接状态（区别于实时点位，描述设备整体状态）。
/// </summary>
public interface IDeviceStatus : IHmiData
{
    /// <summary>设备标识（如「plc.1」「robot.3」）。</summary>
    string DeviceId { get; }

    /// <summary>设备运行状态。</summary>
    DeviceState State { get; }

    /// <summary>连接状态（是否可达）。</summary>
    bool IsConnected { get; }

    /// <summary>补充说明（如错误码、断线原因）。</summary>
    string? Detail { get; }
}

/// <summary>日志条目：系统/设备运行日志，供追溯与审计。</summary>
public interface ILogEntry : IHmiData
{
    /// <summary>日志级别。</summary>
    LogLevel Level { get; }

    /// <summary>日志分类（如 system、device、vision）。</summary>
    string? Category { get; }

    /// <summary>日志正文。</summary>
    string Message { get; }
}

/// <summary>
/// 数据采集样本：连续采样（如波形、时序曲线）的一个样本点。
/// 与 <see cref="IRealtimePoint"/> 的区别：后者是「当前最新值」，前者是「历史序列中的一个点」。
/// </summary>
public interface IAcquisitionSample : IHmiData
{
    /// <summary>所属采集序列标识（如「wave.temp1」）。</summary>
    string SeriesKey { get; }

    /// <summary>样本序号（单调递增）。</summary>
    long Index { get; }

    /// <summary>样本值。</summary>
    double Value { get; }
}

/// <summary>
/// 视觉结果：视觉检测（算子管线）的输出，二期待办。
/// 由于视觉需要独立的 DAG 执行引擎与图像专用通道（决策 D15），此处仅定义占位契约，
/// 不参与阶段 0 事件总线数据流，避免把图像数据硬塞进普通总线。
/// </summary>
public interface IVisionResult : IHmiData
{
    /// <summary>检测项名称（如「定位」「缺陷分类」）。</summary>
    string InspectionItem { get; }

    /// <summary>判定结果：OK/NG/NA。</summary>
    VisionJudgement Judgement { get; }

    /// <summary>置信度/得分（0~1 或工程分值）。</summary>
    double? Score { get; }

    /// <summary>结构化测量结果（JSON 或键值）。</summary>
    string? Measurements { get; }
}

/// <summary>
/// 设备台账：设备的运行累计统计（运行小时、启停次数、故障次数、保养倒计时）。
/// 用于 SCADA 场景的设备管理（如 PumpScada 的「设备台账」能力）。
/// 与 <see cref="IDeviceStatus"/>（实时状态）互补：前者是累计统计，后者是当前状态。
/// </summary>
public interface IEquipmentLedger : IHmiData
{
    /// <summary>设备标识（如「pump.1」「tank.3」）。</summary>
    string DeviceId { get; }

    /// <summary>累计运行小时数。</summary>
    double RunningHours { get; }

    /// <summary>累计启停次数。</summary>
    long StartStopCount { get; }

    /// <summary>累计故障次数。</summary>
    long FaultCount { get; }

    /// <summary>下次保养剩余小时数（如 2000h 保养倒计时）。</summary>
    double MaintenanceRemainingHours { get; }
}

/// <summary>点位值类型。</summary>
public enum HmiValueKind
{
    Boolean,
    Int32,
    Int64,
    Double,
    String,
}

/// <summary>数据质量标志。</summary>
public enum HmiQuality
{
    Good,
    Bad,
    Uncertain,
}

/// <summary>报警严重级别。</summary>
public enum AlarmSeverity
{
    Info,
    Warning,
    Critical,
}

/// <summary>报警状态。</summary>
public enum AlarmState
{
    Active,
    Acknowledged,
    Cleared,
}

/// <summary>设备运行状态。</summary>
public enum DeviceState
{
    Unknown,
    Idle,
    Running,
    Paused,
    Stopped,
    Fault,
}

/// <summary>日志级别。</summary>
public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>视觉判定结果。</summary>
public enum VisionJudgement
{
    OK,
    NG,
    NA,
}

/// <summary>
/// 数据契约的轻量辅助：提供稳定的字符串归一化，避免插件间因大小写/空格导致对接失败。
/// </summary>
public static class HmiContractHelper
{
    /// <summary>归一化 topic/键：去首尾空白并转小写（遵循 topic 命名规范的大小写约定）。</summary>
    public static string NormalizeKey(string key) => key.Trim().ToLower(CultureInfo.InvariantCulture);
}
