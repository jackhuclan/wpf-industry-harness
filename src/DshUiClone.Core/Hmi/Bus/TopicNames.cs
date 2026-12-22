namespace DshUiClone.Core.Hmi.Bus;

/// <summary>
/// topic 命名规范（决策 D14）。插件之间通过 topic 字符串对接，
/// 命名遵循以下层级，用「.」分隔、全小写，便于独立开发的插件能「对上」：
///
///   device.&lt;协议&gt;.&lt;设备id&gt;.&lt;点位&gt;     实时点位（如 device.modbus.1.temp1）
///   device.&lt;设备id&gt;.status             设备状态（如 device.plc.1.status）
///   alarm.&lt;设备id&gt;                      报警事件（如 alarm.oven.1）
///   recipe.&lt;设备类型&gt;                   配方（如 recipe.furnace）
///   acquisition.&lt;序列id&gt;                采集样本（如 acquisition.wave.temp1）
///   vision.&lt;检测项&gt;                      视觉结果（二期待办）
///   log.&lt;分类&gt;                          日志（如 log.system）
/// </summary>
public static class TopicNames
{
    /// <summary>实时点位：device.&lt;协议&gt;.&lt;设备id&gt;.&lt;点位&gt;。</summary>
    public static string Point(string protocol, string deviceId, string point) =>
        $"device.{protocol}.{deviceId}.{point}".ToLowerInvariant();

    /// <summary>设备状态：device.&lt;设备id&gt;.status。</summary>
    public static string DeviceStatus(string deviceId) => $"device.{deviceId}.status".ToLowerInvariant();

    /// <summary>报警事件：alarm.&lt;设备id&gt;。</summary>
    public static string Alarm(string deviceId) => $"alarm.{deviceId}".ToLowerInvariant();

    /// <summary>配方：recipe.&lt;设备类型&gt;。</summary>
    public static string Recipe(string deviceType) => $"recipe.{deviceType}".ToLowerInvariant();

    /// <summary>采集样本：acquisition.&lt;序列id&gt;。</summary>
    public static string Acquisition(string seriesId) => $"acquisition.{seriesId}".ToLowerInvariant();

    /// <summary>日志：log.&lt;分类&gt;。</summary>
    public static string Log(string category) => $"log.{category}".ToLowerInvariant();
}

/// <summary>
/// topic 通配符匹配（供订阅使用）。支持：
///  - 精确匹配：「device.modbus.1.temp1」
///  - 尾部通配符「*」：匹配其后任意层级，如「device.modbus.1.*」
///  - 单层通配符「#」：匹配恰好一层，如「device.#.1.temp1」
/// 匹配按小写归一化后的段进行比较。
/// </summary>
public static class TopicMatcher
{
    /// <summary>判断某个 topic 是否匹配一个（可含通配符的）订阅模式。</summary>
    public static bool Matches(string pattern, string topic)
    {
        var p = pattern.Split('.');
        var t = topic.Split('.');

        for (int i = 0; i < p.Length; i++)
        {
            var seg = p[i];
            if (seg == "*")
            {
                // 尾部通配符：吃掉剩余所有段。
                return true;
            }

            if (seg == "#")
            {
                // 单层通配符：要求 topic 还有一层可匹配。
                if (i >= t.Length)
                {
                    return false;
                }
                continue;
            }

            if (i >= t.Length || !string.Equals(seg, t[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        // 所有段都匹配完，要求 topic 也恰好用完。
        return p.Length == t.Length;
    }
}
