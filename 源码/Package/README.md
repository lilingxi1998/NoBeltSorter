# 无带分拣器 · NoBeltSorter

在《戴森球计划》中，无需铺设传送带即可放置分拣器。制作蓝图时，还可以保留无带分拣器与两端目标的连接。

| 项目 | 信息 |
|---|---|
| 版本 | 1.0.0 |
| 作者 | [lilingxi1998](https://github.com/lilingxi1998) |
| 编写说明 | 使用 GPT 和 DEEPSEEK 编写 |
| 适配游戏 | 0.10.35.29659 |
| 依赖 | BepInEx 5.4.17、CommonAPI 1.6.7、UXAssist 1.6.5（另行安装） |
| 许可证 | Unlicense（公有领域） |

## 安装

1. 退出游戏并备份存档，安装上述依赖。
2. 从 [发布页](https://github.com/lilingxi1998/NoBeltSorter/releases) 下载 `lilingxi1998-NoBeltSorter-1.0.0.zip`。取出 `NoBeltSorter.dll`，放入游戏目录下的 `BepInEx/plugins/NoBeltSorter/`。目录不存在时请新建。
3. 启动游戏，打开 UXAssist → **无带分拣器**。首次启动会生成 `BepInEx/config/lilingxi1998.plugin.NoBeltSorter.cfg`。

## 选择建造方式

两个开关**默认全部关闭**，可独立使用。只想粘贴现成蓝图时，开启第二项即可。配置键均位于 `[NoBeltSorter]` 组。

| 开关 | 配置键 | 切换时的影响 |
|---|---|---|
| 手动建造时生成无带分拣器 | `ManualEnabled` | 取消当前手持的分拣器，需要重新选择。 |
| 蓝图复制粘贴时保留无带分拣器 | `BlueprintEnabled` | 取消待粘贴的蓝图，需要重新选择。 |

## 手动放置与 R 键

开启手动建造后，按平常的方式选择分拣器起点和终点。预览时**按住**默认键 `R` 临时改变吸附或方向，松开即恢复。需要按反向建造时，请保持按住直到确认放置。

| 两端目标 | 默认行为 | 按住 R |
|---|---|---|
| 传送带与传送带 | 长度固定为 1 格，吸附起点。 | 改为吸附终点。 |
| 建筑与传送带，任一方向 | 以建筑槽位为基准，对齐槽位前方。 | 反转输入、输出和分拣器朝向。 |
| 建筑与建筑 | 按原版规则放置。 | 不改变方向。 |

插件不会取消长度、段数和碰撞限制。若无法放置，请检查目标位置和周围空间。

## 蓝图复制与粘贴

1. 开启蓝图开关，框选分拣器时，把**两端目标一起选中**。
2. 粘贴前确认蓝图中仍有两端目标。目标完整时，建造后保留连接。
3. 如果编辑蓝图时移除了一端，游戏会按原版规则处理该分拣器。遇到连接缺失时，请重新框选完整结构。

## 关闭与卸载

关闭对应开关后，后续手动放置或蓝图操作按原版规则处理。卸载前建议先完成待建造的分拣器并备份存档，再退出游戏，移除 `NoBeltSorter.dll`。

## 来源与许可

本项目基于 sylf 的 [LongSorter 1.3.3](https://github.com/danielbrenom/DSP_LongSorter)（Thunderstore：`sylf/LongSorter`）改编，感谢原作者。本项目与上游均采用 [Unlicense](https://github.com/lilingxi1998/NoBeltSorter/blob/main/LICENSE)。
