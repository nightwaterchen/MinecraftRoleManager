# MC 跨存档角色管理器 1.0

Windows x64 离线桌面工具，支持原版物品跨版本和跨平台转换、同版本整合包之间的角色迁移、多人世界玩家选择、背包与装备编辑、兼容性预览、跨世界仓库、开局预设和负面效果。每次导入仅生成新世界副本。

完整解压后双击 `PlayerData.Desktop.exe`，或使用安装版。桌面端需要 Microsoft Edge WebView2 运行时。先读 [使用说明](使用说明.txt)。[房屋搬家教程](HOUSE-GUIDE.md) 分别介绍 Forge 1.20.1 房屋胶囊、Java 原生模板和基岩版行为包。

角色页左侧显示人物、四件护甲和副手，中间是三排背包和九格快捷栏。点任一格，在下方横栏查看物品编号、调整数量、移动或暂存。右侧「跨世界仓库」可以上下滚动，按名称、编号或来源搜索。普通物品取回后从可用列表移除，导出角色包、保存预设或成功迁移所在分组后完成扣除。未保存就放弃草稿时，物品会退回仓库。主动删除和重新存入的物品不会重复退回。下方横排「房屋方块」保留独立档案，可重复使用。

1.0 的便携版和安装版都带有 `Forge-1.20.1/housebridge-0.3.1.jar`。使用房屋胶囊时请手动放入两端整合包及联机服务端的 `mods` 目录。

打开「饰品」中的精妙背包（Sophisticated Backpacks），点击下方的物品组数查看内部清单。选择目标玩家后请勾选背包实际所在的分组。目标缺少饰品栏时可以先移至背包。遇到一批未登记的物品，可先检查暂存清单，再整批移入本机仓库。

从玩家背包点「地图打包」。地图自动最大化，返回时恢复。左键拖动平移，右键旋转，指向建筑滚动可连续缩放。整个视野采用相同的方块精度，极远处统一合并采样。降低剖面可以找到地下建筑。

单击屋顶、墙或地板，程序沿相连结构向外查找并显示截面。拖动六面标记或输入坐标调整范围，用「补选」「剔除」点一格或拖框修改多格。核对室内空气与地基高度后再保存。识别依据方块和空间关系，不能判定建造者。未放入背包的房屋会保存到房屋方块栏，背包满了也能保留。

Java 单栋上限为 X 256、Y 384、Z 256，包围体积不超过 2,097,152 格。大房屋需要 Forge 1.20.1 的 HouseBridge 0.3.1。基岩版附加包支持 64 × 256 × 64 格。游戏内选区、已有房屋包与选区工具集中在「地图工具」。详见[房屋搬家教程](HOUSE-GUIDE.md)。

首页「角色包与预设」列出本机角色包、替换前备份和开局预设。用左右键切换，点击人物查看背包。点击「新建角色」，选择游戏类型和版本，再从原版物品列表填充背包并另存为预设。

- Java 版可选 1.12.2、1.16.5、1.18.2、1.20.1 或 1.21.1。「切换 Java 版本」只转换原版物品，整合包物品会先提醒并原样保留。
- 基岩版可选择本机存档的完整版本号，或手动输入 1.20、1.21、1.26 系列的五段版本号。

### 跨版本和跨平台传递原版物品

在以上版本之间，直接选择目标玩家，勾选背包与快捷栏、装备与副手或末影箱。可以从 Java 版迁到基岩版，也可以反向迁移。仓库物品选中后显示转换结果，支持取回、拖放和交换。目标没有对应物品、超出堆叠上限或不能保留物品属性时，先在源角色中调整。失败时保留原物品和仓库文件。

兼容项包括普通物品和旧版数据值、工具耐久、附魔与附魔书、修复耗费、纯文本名称、基础药水与药箭、潜影盒及其可转换内容。已填写地图、房屋、模组物品、未知标签、非默认方块状态及无法对应的药水或附魔会阻止相关分组转换。其他分组的物品不参与检查。

桌面端替换分组时默认备份目标玩家，可在预览取消。角色包默认放在系统文档目录下的 `MC角色管理器/角色包`，自动备份在其 `替换前备份` 子目录。

## 命令行入口

将发行 ZIP **完整解压**到任意普通目录，保留可执行文件、教程、示例和许可证目录。运行库及本机数据库组件已打包。离线操作无需安装 .NET、Python、Java 或启动 Minecraft；游戏内部署需要对应游戏与附加包。

运行 `cli\PlayerData.Backend.exe --help` 查看入口。前端可以启动 `cli\PlayerData.Backend.exe --stdio`，每行发送一个 JSON 请求，接收一行 JSON 响应。进程串行处理请求，不开放网络端口。

也可以将下文 JSON 保存为 UTF-8 文件，在 PowerShell 中执行：

```powershell
.\cli\PlayerData.Backend.exe --request .\request.json
```

响应格式为 `{ "id": "可选请求编号", "ok": true, "result": ... }`；失败时 `ok=false`，`error` 包含稳定的 `code` 和中文 `message`。单次文件请求失败返回退出码 1。调用前端无需解析终端说明文字。

## 最短操作教程

1. 在游戏内退出源世界和目标世界，服务器存档则停止对应服务器。
2. 用 `discover` 找存档，也可以自行选择一个世界文件夹、`.zip` 或 `.mcworld`。文件夹应直接包含 `level.dat`。
3. 用 `inspect` 列出玩家，从返回的 `id` 中明确选择。单人 Java 玩家通常为 `local`；基岩版本地玩家通常为 `~local_player`。多人角色不依靠猜测昵称选择。
4. 用 `export` 导出 `.mcplayer` 角色包，再用 `show` 查看物品槽与完整带类型数据。
5. 用 `edit` 生成修改后的新角色包。原角色包保留。
6. 用 `plan-import` 选择目标存档、目标玩家、分组和模式，查看差异与冲突。
7. 用相同参数执行 `import`，指定**新的输出目录或归档文件**。不会修改源世界或原目标世界。
8. 在游戏中打开输出副本，检查人物、装备和背包，保存并重新进入后再作为正式存档使用。

### 自动寻找与列出玩家

```json
{"command":"discover","roots":["<整合包目录>"]}
```

默认检查当前系统用户的 `.minecraft/saves` 与 `.minecraft/versions`（版本隔离）、PrismLauncher/MultiMC 实例目录、PCL 已添加的游戏文件夹、桌面或下载目录中 HMCL 配置的游戏目录、Windows 基岩版新旧默认目录；`roots` 用于增加便携启动器、自定义磁盘等位置，最多向下查找 7 层。不扫描整盘。自动寻找仅列出候选世界，不改动它们。

```json
{"command":"inspect","world":"<源世界路径>"}
```

加入 `"player":"local"` 可同时查看玩家的 `containers` 与原始类型树。昵称仅用于辨认。桌面端从本机游戏或模组中加载原始 PNG，找不到时显示名称或 ID。

Java 角色按 UUID 查找本机 CustomSkinLoader 档案及相应的皮肤缓存，优先使用当前实例。其他已发现实例仅在有对应的可用原图且彼此一致时用于补充。无匹配的 Java 角色和基岩版角色使用本机游戏默认皮肤，缺少皮肤资源时显示提示。程序不联网查皮肤，预览用的贴图不会写进存档或角色包。支持原版常规护甲和部分具有匹配静态模型的模组护甲。特殊渲染、动态效果、染色与纹饰可能与游戏内有差异，实际穿戴以装备格为准。

### 导出、查看、编辑

```json
{"command":"export","world":"<源世界路径>","player":"local","output":"<角色包目录>/原角色.mcplayer"}
```

```json
{"command":"show","package":"<角色包目录>/原角色.mcplayer"}
```

```json
{
  "command":"edit",
  "package":"<角色包目录>/原角色.mcplayer",
  "output":"<角色包目录>/修改角色.mcplayer",
  "edits":[{"op":"set","path":["Inventory","0","Count"],"snbt":"16b"}]
}
```

这里的 `0` 是列表索引，**不一定是游戏槽位编号**；前端应使用 `show` 返回的物品 `path`。Java 新版可能使用 `count` 整数，旧版和基岩版常用 `Count` 字节，必须根据实际返回的字段和类型填写。

`set` 修改已有标签并要求类型相同；`add` 添加不存在的复合字段；`remove` 删除已有字段或列表元素。`snbt` 携带类型，例如 `16b` 为 Byte、`16` 为 Int、`16L` 为 Long、`0.5f` 为 Float。复合标签和列表可整段修改，未知子树也保留在角色包中。

不会把 Long、Byte、数组等全部转成普通 JSON 数值。`show` 的标量使用带类型的 SNBT，避免前端 JavaScript 丢失 64 位整数精度。

### 预览和导入目标存档

```json
{
  "command":"plan-import",
  "package":"<角色包目录>/修改角色.mcplayer",
  "target":"<目标世界路径>",
  "player":"local",
  "options":{"mode":"replace","sections":["inventory","equipment"]}
}
```

检查 `canApply`、`conflicts`、`warnings` 和 `changes`。确认内容后，将 `command` 改为 `import` 并增加 `output`：

```json
{
  "command":"import",
  "package":"<角色包目录>/修改角色.mcplayer",
  "target":"<目标世界路径>",
  "player":"local",
  "options":{"mode":"replace","sections":["inventory","equipment"]},
  "output":"<目标世界路径>_导入后"
}
```

Java 可以输出文件夹或 `.zip`；基岩版可以输出文件夹或 `.mcworld`。输出路径必须不存在；导入会基于当前目标重新计算，不复用过期预览。

| 分组 | 内容 |
|---|---|
| `inventory` | 背包、快捷栏；替换模式同时处理已存在的所选槽位字段，基岩版同时处理已存在的 Mainhand |
| `equipment` | 盔甲、副手；Java 与 Inventory 中普通背包槽分开处理 |
| `enderChest` | 末影箱 |
| `experience` | 已明确映射的经验字段 |
| `vitals` | Java 的生命、饥饿、饱和与消耗值，或基岩版角色对应的当前属性值 |
| `effects` | 已适配的负面效果。可用同名选项 `effects` 指定效果名。未选的效果保留 |
| `curios` | Forge 1.20.1、NeoForge 1.21.1 的 Curios 饰品与外观物品 |
| `trinkets` | Java 1.20.1 的 Trinkets 饰品物品 |

`merge` 只支持 `sections:["inventory"]`，将源背包的非空物品堆补入目标空槽，不自动合并堆叠，不覆盖目标物品；空槽不足时整个操作失败。装备、经验和饰品需单独选择 `replace`，让覆盖范围明确。

高级使用者可以设置 `customPaths` 指定自定义玩家数据路径，例如 `[["ExampleMod","SkillLevel"]]`。按叶路径复制，保留目标兄弟字段；不会自动复制整个模组根节点。玩家身份与 DataVersion 不允许通过自定义导入替换。

## 桌面草稿接口

同一个 `--stdio` 进程保存一份内存草稿，关闭进程后清空。以下示例按顺序逐行发送，修改源、目标世界和预设名称。运行时，先等 `role-plan` 返回并查看 `canApply`、`checks`、`slots`、`changes` 和警告，再确认是否发出最后一行。

```jsonl
{"command":"role-open","world":"<源存档路径>","player":"local"}
{"command":"role-edit","op":"vitals","health":8,"food":4}
{"command":"role-edit","op":"effect","resourceId":"weakness","level":2,"seconds":120}
{"command":"preset-save","name":"寒冬开局"}
{"command":"role-open","preset":"寒冬开局"}
{"command":"role-plan","target":"<目标存档路径>","player":"local","options":{"mode":"replace","sections":["inventory","equipment","vitals","effects"],"effects":["weakness"]}}
{"command":"role-import","target":"<目标存档路径>","player":"local","options":{"mode":"replace","sections":["inventory","equipment","vitals","effects"],"effects":["weakness"]},"output":"<输出存档路径>"}
```

- `role-open` 也可传 `package`。`role-show` 查看草稿，`role-save` 接收 `output` 导出，`role-close` 放弃草稿。`item-images` 按 `ids` 读取本机资源。
- `role-appearance` 读取当前草稿对应的离线外观。`textures` 是按资源键索引的原始 PNG 的 Base64 数据，`armor` 按头盔、胸甲、护腿、靴子顺序引用资源键，缺少时为 `null`。`geometry` 提供可识别的模组静态模型，`custom` 表示已匹配本机玩家皮肤，`slim` 表示窄手臂模型。
- `role-edit` 使用上次响应的物品 `path`，支持 `count`、`move`、`remove`、`add`。移动、添加用零起始的 `slot`，添加用 `resourceId` 和 `count`。每次操作后应重新获取路径。
- `vanilla-items` 默认返回五个 Java 预设版本和常用原版物品，每项的 `versions` 是适用版本列表。传入 `"edition":"bedrock"` 可获得基岩版示例版本、五段版本号格式和常用物品的 `maxStack`。传入 `version` 按系列筛选。物品数据来源见[许可说明](licenses/minecraft-data.md)。
- `role-new` 接收 `name`、`version` 和可选的 `edition`，默认 `java`。基岩版示例为 `{"command":"role-new","edition":"bedrock","version":"1.21.120.0.0","name":"基岩开局"}`。实际使用时请从 `discover` 或 `inspect` 读取目标版本。新建基岩版预设时，编辑器检查目录内物品的堆叠上限和护甲部位，未收录的编号需要自行核对。
- `role-convert` 仅适用于 Java 版，转换支持的原版物品编号、数据值和数量格式。无法转换的属性、房屋和外部存储引用（包括嵌套地图）会阻止转换，原草稿保留。其余模组物品保持原样并列入 `warnings`。
- `plan-import`、`import`、`role-plan` 和 `role-import` 自动按目标版本转换。跨版仅允许 `inventory`、`equipment`、`enderChest`，不接受自定义路径。`merge` 仅补背包空格。预览列出目标格子变化和转换冲突。
- 打开角色后，`library-list` 的跨版普通物品包含 `conversion`。可转换时提供目标 `id` 和 `count`，否则提供 `error`。`vault-take` 和 `vault-swap` 重新读取原件并在扣除前验证。放弃未保存的取回时按原版别和原版本恢复文件。
- `role-selector` 添加选区工具。`role-attach-house` 接收 `package` 指向房屋包。背包只有一格空位时优先放房屋。放不下时草稿不变，返回 `shelved` 指向独立保存的房屋包。
- `vault-store` 按 `path` 暂存一组物品，从草稿移走。`vault-take` 按返回的 `name` 取到空槽，`vault-swap` 与已占用槽位交换，冲突不写入。未保存的取回记录由草稿占用，进程异常退出后下次列出仓库时恢复。`vault-house` 按 `package` 保存独立的 `.mchouse`，通过 `role-attach-house` 取回。
- `library-list` 列出角色包、备份、预设、物品仓库 `vault` 和房屋栏 `homes`。传入 `scope:"roles"` 或 `scope:"vault"` 可限定范围。可用环境变量 `MC_PLAYER_LIBRARY` 指定库目录。
- `package-appearance` 传入 `package` 读取单个人物的外观，不替换当前草稿。选人页使用纯中性灰底，不再读取客户端全景图。
- `options.backupTarget:true` 在 `replace` 模式下备份目标玩家，命令行省略时沿用旧版行为。预览检查备份完整性，不写文件。执行时保存独立的 `.mcplayer` 并读回验证，`result.backup` 返回路径。备份失败不发布世界副本。Java 目录在备份成功后才开始复制区块文件，基岩数据库与压缩包先在隔离目录读取。
- 目标保存的 Forge 注册表用于核对物品、房屋方块和实体。未登记默认阻止，只有已确认补装时才显式传 `allowUnregistered:true`。缺少注册表会提示无法核对。导入前会重新检查。

### 背包和地图

| 物品 | 已适配的 Java 存档 | 携带的内容 |
|---|---|---|
| 精妙背包 | 1.20.1、1.21.1 | 按物品中的 UUID 提取背包记录，含物品、升级和设置。保留模组的堆叠数量。可跟随饰品、普通背包、末影箱、房屋容器和实体 |
| 原版已填写地图 | 1.20.1、1.21.1 | 保存原始颜色、维度、中心、标记和锁定状态。未锁定的地图在新世界使用时仍会更新 |
| 暮色森林魔法、迷宫和矿石地图 | 1.20.1 | 保留各自地图文件，与原版地图共用编号计数器 |

导出只沿物品引用收集所需文件，不带出整张背包表或访问记录。导入只处理所选分组，向副本追加独立的背包记录。已有的同编号背包和地图保留，迁入的物品、嵌套物品和结构一起改号。多处引用同一张地图时只生成一份地图文件。预览会列出改号结果、目标未登记的内容和饰品槽差异。饰品栏不匹配且为空时跳过该栏，有物品时需先处理。

普通角色包仍使用第 1 版，带房屋模板时使用第 2 版。含物品附件时，角色包、预设与仓库文件使用第 3 版，房屋包使用第 2 版。`manifest.itemFiles` 列出 `items/<key>.nbt` 和物品组数。`role-open` 和 `show` 返回的物品 `contents` 含背包清单、地图编号和缺失项。旧文件可打开。若选中物品缺少外部内容，需从原世界重新导出。取消该分组仍可迁移其他内容。`allowUnregistered` 不会绕过附件缺失或饰品槽冲突。

## 当前支持范围

- Java 版读取 `level.dat/Data/Player` 和 `playerdata/<UUID>.dat`，单人玩家存在同 UUID 镜像文件时同步写入，保留目标身份。按 `DataVersion` 判定同版，拒绝自动迁移未识别的槽位结构。
- 基岩版支持**未加密**的 LevelDB 世界中的本地和 `player_` 玩家记录。按完整的 `lastOpenedWithVersion` 判定同版。Windows x64 DLL 支持 Bedrock DEFLATE，读写在副本中完成。
- 角色包：版本化 ZIP，包含 `manifest.json` 和按原版式编码的完整 `player.nbt`。导出未知字段，编辑只作用于请求路径，导入只作用于请求分组。
- 饰品按槽位名称和容量匹配，仅复制物品列表，保留目标槽位元数据。Curios 适配 Forge 1.20.1 和 NeoForge 1.21.1，Trinkets 适配 1.20.1。
- 保留目标 UUID/UniqueID、坐标、未选择的字段和其他玩家。数据库外文件以复制方式保留；锁文件由输出副本重新建立。

以下情况会限制“通用”能力：

- 角色状态、模组数据和房屋仍需同版迁移。暂不支持加密数据库和 Accessories 专用适配。
- 没有启动游戏注册表，不宣称目标模组一定存在、任意物品一定可装备或任意数量一定符合游戏规则。缺少模组时，完整保留 NBT 不能替代对应模组。
- 上表之外的模组背包、地图、任务、跨区块网络和基岩版世界级物品数据仍需要单独核对。搬入物品后，目标游戏仍需安装对应模组。
- 负面效果限 Java 1.20.1、1.21.1 和基岩版。3D 模型物品可显示原始材质面，程序不重绘游戏物品。

## 验证与构建

开发仓库中的 `tools/test-backpack-neoforge.ps1` 可用本机 1.21.1 游戏库和精妙背包模组独立比对 Curios 背部栏。传入 `-Instance`（启动器的版本目录）、`-SourceWorld`、`-Copy`、`-Work`（新的测试目录），验证时需要 JDK 21 或更高版本。

仅复查存档安全时，在开发仓库中用以下命令生成隔离测试世界和角色库。该模式跳过存档发现、启动器、外观和世界总图专项，不会扫描本机游戏存档。

```powershell
$run = Join-Path $env:TEMP ("mc-save-safety-" + [guid]::NewGuid().ToString("N"))
dotnet run --project tests/PlayerData.Tests/PlayerData.Tests.csproj -- --save-safety $run
```

0.7.2 的隔离复查通过了 116 项后端测试、30 项 Forge 测试世界检查和 13 项基岩版脚本模拟。复查没有使用真实存档，也没有进行客户端手动验收。

全套自动验证还会运行本机存档发现。需要这些额外检查时使用以下命令。

```powershell
dotnet run --project tests/PlayerData.Tests/PlayerData.Tests.csproj
```

覆盖 Java/Bedrock 读写、未知标签与类型保留、角色编辑、目标身份与非选中字段保留、合并冲突、版本限制、饰品结构、压缩包目录与越界保护、原文件不变。测试世界是合成数据，不作为游戏运行证据。

**早期版本的验证记录**

开发时曾在本机真实基岩版测试存档副本完成导出、修改数量、导入新 `.mcworld`、重新打开和数据库记录对比。只有 `~local_player` 改变，原存档文件和输出的数据库外文件保持不变。报告单独标明 `gameRuntimeTested=false`。

房屋验证覆盖方块读取、含水层、容器未知 NBT、负坐标、双箱截断、满背包和原世界不变。官方基岩服务器 1.26.52.3 实际验证结构部署、箱中 3 个钻石、选区持久保存与恢复。真实存档中含 9 组物品的箱子完成提取、回读和导入副本，原存档字节不变。Forge 1.20.1 的 26 项游戏内自动测试包括读取由角色界面导出的朋友存档、状态和房屋展开收回，以及跨越 129 格的房屋往返。真实整合包服务端还验证了迁入的 1,859 格房屋和容器物品。以上未包含玩家在客户端的手动验收。

基岩二进制 TAG_String 按原字节保留，前端数据视图标记为 `encoding: opaque-bytes`，应只读展示 Base64。字节保留不代表世界级外部引用也已迁移。

构建脚本使用 PowerShell 7.4 或更高版本。开发环境需要 .NET 10 SDK、Visual Studio C++ 工具、CMake、Git、Node.js（附加包检查）和带简体中文语言文件的 Inno Setup。运行发行版无需这些开发工具。

```powershell
.\build.ps1 -ForgeJar '<路径>\housebridge-0.3.1.jar'
```

脚本固定 native LevelDB 提交，编译并静态链接 C++ 运行时，执行测试，再调用 `package.ps1` 生成自包含 Windows x64 便携目录、ZIP、安装包与校验值。`-ForgeJar` 指向单独构建的 Forge 模组，省略时不附加该文件。可传入 `-BuildRoot`、`-OutputRoot`、`-Inno`。离线编译原生组件可用 `-DependencyRoot` 指向含 `crc32c`、`snappy`、`zlib`、`zstd` 四个源码目录的本地缓存，版本需对应此提交的 CMakeLists.txt。已有第三方源码版本不符合锁定提交时停止，不覆盖本地修改。

## 来源与分发

- Microsoft WebView2 SDK 的许可和通知随程序保存在 `licenses`，运行时使用系统安装的版本。
- [fNbt 2.1.0](https://github.com/mstefarov/fNbt)：BSD-3-Clause；NBT 编解码。
- [Amulet-Team/leveldb](https://github.com/Amulet-Team/leveldb)：Mojang LevelDB 的 BSD-3-Clause C++ 分支，固定提交 `1352243bb27d287b27be94f7591218dddb3ef900`。**未使用受其他条款限制的 Amulet Python 包装库。**
- 底层编译的 crc32c、Snappy、Zstandard、zlib 许可证随发行包附带，详见 `licenses`。
- Curios 与 Trinkets 只参考公开存储格式，没有捆绑或复制其游戏模组实现；适配依据：[Curios](https://github.com/TheIllusiveC4/Curios/blob/1.20.x/src/main/java/top/theillusivec4/curios/common/capability/CurioInventoryCapability.java)、[Trinkets](https://github.com/emilyploszaj/trinkets/blob/1.20.1/src/main/java/dev/emi/trinkets/api/LivingEntityTrinketComponent.java)。

程序不捆绑 Minecraft 游戏程序、美术资源、用户存档或模组素材。

房屋格式参考作者的公开实现及官方 API：[Dragonfly](https://github.com/df-mc/dragonfly/blob/master/server/world/chunk/decode.go)、[Anvil 实现](https://github.com/PrismarineJS/prismarine-provider-anvil)、[mcstructure 原始格式研究](https://gist.github.com/tryashtar/87ad9654305e5df686acab05cc4b6205)、[StructureManager](https://learn.microsoft.com/en-us/minecraft/creator/scriptapi/minecraft/server/structuremanager)。仅参考格式，未复制这些项目代码。附加包引用游戏内贴图标识，不附带原版美术。官方服务器仅用于本地测试，不进入发行包。

本工具为非官方工具，未经 Mojang 或 Microsoft 批准，亦与其无关联。
