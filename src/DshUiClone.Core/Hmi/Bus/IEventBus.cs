using DshUiClone.Core.Hmi.Contracts;

namespace DshUiClone.Core.Hmi.Bus;

/// <summary>
/// 进程内事件总线（决策 D6/D14）。中央内存事件总线 + 约定式数据契约。
///
/// 职责：
///  - 插件通过 <see cref="Publish"/> 发布数据，通过 <see cref="Subscribe"/> 订阅数据；
///  - 订阅模式支持精确匹配与通配符（见 <see cref="TopicMatcher"/>）；
///  - 提供「连接校验」：装配期可预检是否存在「订阅了却无人发布」或「发布了却无人订阅」的悬空 topic（决策 D14）。
///
/// 线程安全：发布/订阅/取消订阅均为线程安全；订阅回调在发布线程同步调用（单机场景足够，避免引入不必要的调度复杂度）。
/// </summary>
public interface IEventBus
{
    /// <summary>发布一条数据到指定 topic（topic 会按命名规范归一化）。</summary>
    void Publish(string topic, IHmiData data);

    /// <summary>
    /// 订阅一个 topic 模式，返回可释放的订阅句柄（释放即取消订阅）。
    /// 回调签名：(topic, data)。
    /// </summary>
    IDisposable Subscribe(string pattern, Action<string, IHmiData> handler);

    /// <summary>返回当前所有已注册的订阅模式（供连接校验与诊断）。</summary>
    IReadOnlyList<string> Subscriptions { get; }

    /// <summary>返回当前所有已发布过的 topic（供连接校验与诊断）。</summary>
    IReadOnlyList<string> PublishedTopics { get; }

    /// <summary>
    /// 连接校验：检查是否存在悬空的订阅（订阅了但没有任何发布方声明过该 topic）。
    /// 返回悬空订阅模式列表；为空表示无悬空。
    /// </summary>
    IReadOnlyList<string> FindDanglingSubscriptions();
}
