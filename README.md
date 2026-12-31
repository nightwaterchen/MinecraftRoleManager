# Minecraft 跨存档角色管理器

> 把你的角色、背包、物品栏和盖好的家带到另一个 Minecraft 世界。
> 既适合单人换存档或设置多个初始开局，也方便联机时管理自己和朋友的存档（请不要恶作剧你的朋友）。

它可以把你的家打包成一个建筑方块放进背包，带到新世界里直接展开；你也可以提前准备几个初始存档跳过重复开荒，或者给自己加点 debuff 来一局困难开局。

<a href="player-data-backend/docs/mc-demo.gif?raw=true"><picture><source type="image/webp" srcset="player-data-backend/docs/mc-demo.webp"><img src="player-data-backend/docs/mc-demo.gif" alt="房屋打包与角色迁移演示" width="800"></picture></a>

工具在 **Windows x64** 上运行，导入时会生成新副本并保留原存档。

> **重要提醒**：进行迁移和放置房屋前请先做好完整备份，以防出现意料之外的错误。

---

## 快速开始

需要 Windows x64 与 Microsoft Edge WebView2。

1. **先退出游戏并备份**：退出源世界与目标世界（联机服务器先停服），给重要世界做完整备份。
2. **下载运行**：前往 [Releases (1.0)](https://github.com/nightwaterchen/MinecraftRoleManager/releases/tag/v1.0) 下载便携包解压后运行 `PlayerData.Desktop.exe`（或安装版从开始菜单打开）。
3. **选择角色与打包房屋**：选择源存档与玩家；想带走房子时，在背包点「地图打包」，选好建筑范围和地基保存到背包。
4. **迁入新副本**：点「选择目标玩家」，勾选要迁移的分组，核对替换格子后生成新副本，再进游戏展开房屋即可。

## 兼容范围

**开发版**支持原版物品跨版本迁移，也支持在 Java 版与基岩版之间双向迁移。跨世界仓库在取回和交换物品时也会自动转换。详见[支持的版本和物品](player-data-backend/README.md#跨版本和跨平台传递原版物品)。

### 1.0 下载版

上方的 1.0 下载包尚未包含跨版本和跨平台转换功能。

| 存档类型 | 角色迁移要求 | 房屋搬家方式 |
| --- | --- | --- |
| **Java 版** | 两个世界的 `DataVersion` 需相同 | Forge 1.20.1 使用随包 HouseBridge 0.3.1 胶囊；1.21.1 等原生结构版本按提示导入展开 |
| **未加密基岩版** | 两个世界的 `lastOpenedWithVersion` 需相同 | 在新副本中启用 HouseBridge 0.2.1 行为包，使用部署方块 |

- **Java 版与基岩版之间不能互转**；使用前请核对两端的版本、模组或附加包一致（Forge 胶囊需在两端及服务器 `mods` 目录装同版模组）。
- 本工具为非官方工具，与 Mojang 或 Microsoft 无关联。

<details>
<summary>更多文档与源码说明</summary>

- [使用说明](player-data-backend/使用说明.txt)
- [房屋搬家教程](player-data-backend/HOUSE-GUIDE.md)
- [源码与构建说明](player-data-backend/README.md)

</details>

## 开源许可

本项目采用 [GPL-3.0](LICENSE) 开源许可。
