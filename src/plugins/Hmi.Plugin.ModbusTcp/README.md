# Modbus TCP 驱动插件

**插件 ID**：`hmi.driver.modbus-tcp`

采集 Modbus TCP 设备的保持寄存器（Holding Register），将每个寄存器映射为一个实时点位，发布到事件总线。

## 能力

- `protocol:modbus`：Modbus TCP 协议
- `采集`：数据采集
- `scada`：数据采集监控场景

## 数据契约

发布 `IRealtimePoint`（`HmiBuilder.Core.Hmi.Contracts`）到 topic `device.modbus.<设备id>.<点位名>`。

## 参数

| 参数 | 类型 | 说明 |
|------|------|------|
| `host` | string | 设备 IP/主机名 |
| `port` | int | TCP 端口（默认 502） |
| `points` | array | 点位列表：`{ name, address }` |

## 默认配置样例

```json
{
  "host": "192.168.1.10",
  "port": 502,
  "points": [
    { "name": "temp1", "address": 0 },
    { "name": "pressure1", "address": 1 }
  ]
}
```

## 说明

阶段 1 为**占位实现**：用模拟数据源定时产出点位值，用于验证「宿主骨架 + 插件 + 编译」闭环。真实 Modbus TCP 通信在阶段 2 接入。
