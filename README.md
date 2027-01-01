# 上一步计划 · PreviousPlan

《杀戮尖塔 2》回溯模组。打错牌、买错商品或想试另一条路线时，可以回到之前的操作，再决定下一步。

**[Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3867687512)**　·　**[下载最新版安装包](https://github.com/ghhhhughg638/PreviousPlan/releases/latest)**　·　[安装与使用](#安装)　·　[多人联机](#多人联机)

支持《杀戮尖塔 2》**v0.111.1 至 v0.115.0**。已在正式版 v0.111.1 和测试版 v0.115.0 实测，两个分支共用同一个安装包。游戏更新或其他模组改变战斗逻辑后，回溯可能失效。建议先备份存档。

![战斗中的沙漏、动作列表和步数](docs/previousplan/history.png)

<details>
<summary>查看地图操作列表、死亡回溯和多人权限界面</summary>

![地图中的操作列表](docs/previousplan/map.png)

![死亡前的回溯确认](docs/previousplan/rewind.png)

![多人战斗中的房主授权](docs/previousplan/multiplayer.png)

</details>

## 安装

创意工坊版和手动安装版请二选一。已手动安装的玩家，订阅前请先退出游戏，将旧的 `mods/PreviousPlan` 文件夹移到游戏目录外。以下为手动安装步骤。

1. 在 [Releases](https://github.com/ghhhhughg638/PreviousPlan/releases/latest) 的 Assets 下下载以 `PreviousPlan-` 开头的 ZIP。GitHub 自动生成的 Source code 压缩包只含源码。
2. 退出游戏，在 Steam 库中右键游戏，选择「管理」→「浏览本地文件」。
3. 将 ZIP 解压到游戏的 `mods` 目录，确认目录结构如下。更新时请替换旧版，避免重复加载。
4. 启动游戏并启用「上一步计划」。请勿同时启用 Undo And Restart 或其他撤销模组。

```text
mods/
└── PreviousPlan/
    ├── PreviousPlan.dll
    ├── PreviousPlan.Beta.dll
    ├── PreviousPlan.json
    └── language/
```

## 界面语言

支持简体中文、繁體中文、English、日本語、한국어。模组跟随游戏语言，其他语言默认使用英语。切换语言前保存的历史标题会保留原来的文字。

## 单人操作

| 场景 | 操作 |
| --- | --- |
| 战斗 | 按 ← / → 撤销或重做，也可以使用能量球两侧的按钮。拖动按钮可调整位置。 |
| 动作列表 | 点击战斗左侧的沙漏悬浮球打开动作列表。拖动可调整位置。在可回溯的战斗选牌界面也可撤销或重做。数字显示本场当前动作和总数，起手为 0 / 0。 |
| 死亡 | 有可用记录时可在结算前回到致命操作前。主动放弃和已结算的对局无法恢复。 |
| 地图、事件和商店 | 打开「操作列表」，展开楼层并选择记录。若要撤销购买或选项，选择它的上一步。地图计数排除战斗内的单次动作。 |
| 地图笔迹 | 本次游戏中，各幕分别保留最新的画笔标记。同一幕的历史分支共享标记，回溯不会撤销擦除操作。 |
| 分支和跨幕 | 回退后进行新操作会建立分支。通过「历史分支」预览并切换路线，包括之前的幕。 |
| 重启楼层 | 地图操作列表中的按钮会要求确认。地图上按 F5 会直接重启当前楼层。 |

模组设置中可以关闭回溯动画。切换楼层会重建房间并重放操作，请等回放结束后再操作。部分选牌、删牌或奖励需要重新选择。其他模组、特殊事件或随机效果可能导致结果不同。

### 当前局历史与 Steam 云

每个单人存档位只保留当前局的历史，默认目录为 `%APPDATA%\SlayTheSpire2\PreviousPlan\history`。结算、放弃或换新局会清理旧局。重启游戏后，先用原版「继续」，再到「历史分支」选择「恢复上次位置」。

启用 Steam 云并在两台设备使用相同的账号、游戏版本、模组版本及存档位。换机前请等待 Steam 客户端完成同步。云服务不可用或单个同步包超过 32 MiB 时，请以本机记录为准。

## 多人联机

**全员必须安装并启用相同版本。** 每次回溯都会改变全队战斗状态。

- 房主默认独占操作权限，可在「联机回溯」面板授权全员或指定成员。
- 仅支持当前战斗，保留最近 40 个可操作状态。多人同时操作可能合并为一步。请等全员均可出牌后再回溯。
- 联机不支持死亡回溯、商店和事件撤销、跨层回溯、历史分支存盘或历史云同步。

战斗时，能量球左下方是上一步，右上方是下一步。右上角的「联机回溯」可查看共同记录和管理权限。成员断开后暂停回溯，重新连接后需由房主重新授权。

## 从源码构建

需要支持 .NET 9 的 SDK，以及本机已安装的游戏。在仓库根目录用 PowerShell 运行以下命令，按实际位置修改游戏路径。

```powershell
./tools/build-previousplan.ps1 -BetaGameDir 'D:\Games\Beta' -GameDir 'D:\SteamLibrary\steamapps\common\Slay the Spire 2'
```

安装包输出到 `artifacts/`。本分支的入口项目是 `PreviousPlan.csproj`，原项目的构建脚本和文档仅供参考。

## 来源

构建时请提供正式版 v0.111.1 和测试版 v0.115.0 的游戏目录，并使用包含提交 `8da0f64` 的 Git 仓库。脚本会从该提交读取测试版的接口适配代码，两个分支共用当前的界面与回溯控制代码。正式版战斗适配参考了上游 [release-0.111](https://github.com/yuudong123/Sts2UndoAndRestart/tree/3225e32e8d8ae8307eb0f8bfc83e822b94f25436)。

本项目基于 yuudong2 的 [Undo And Restart](https://github.com/yuudong123/Sts2UndoAndRestart/tree/dba2bf194a4b81dd5896be212f781e725037d6c6) 0.115.0.4 开发，保留上游 Git 历史。感谢原作者的战斗快照和撤销实现。

## 许可证

经原作者授权，本分支的模组代码采用 [MIT 许可证](LICENSE)。游戏本体、商标、游戏截图中的美术资源及第三方依赖不在本项目的 MIT 授权范围内。
