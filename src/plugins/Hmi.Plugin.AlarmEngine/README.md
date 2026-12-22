# 报警引擎插件

**插件 ID**：`hmi.logic.alarm-engine`

订阅实时点位，按阈值规则产生报警事件（`IAlarmEvent`），支持四级阈值 + 死区 + 确认/抑制。

## 能力

- `报警` / `告警`：报警检测
- `阈值`：阈值判断
- `scada`：数据采集监控场景

## 数据契约

- 订阅 `IRealtimePoint`（`device.modbus.*.*`）
- 发布 `IAlarmEvent`（`alarm.*`）

## 参数

| 参数 | 类型 | 说明 |
|------|------|------|
| `rules` | string | 报警规则 JSON 文件路径 |

## 默认配置样例

```json
{
  "rules": "alarms.json"
}
```

`alarms.json` 规则示例：

```json
[
  { "point": "device.modbus.1.temp1", "highHigh": 845, "high": 800, "severity": "Critical" },
  { "point": "device.modbus.1.pressure2", "high": 1.25, "severity": "Warning" }
]
```

## 说明

阶段 5 为占位实现：提供报警引擎服务接口 + 简化阈值判断，用于端到端打通验证。
