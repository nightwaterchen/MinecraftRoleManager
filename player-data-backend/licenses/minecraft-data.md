# Java 版和基岩版原版物品规则数据来源

基岩版物品编号、堆叠上限和默认方块状态取自 `minecraft-data@3.120.0` 的 `minecraft-data/data/bedrock/`。按 `dataPaths.json` 的版本映射核对 1.20、1.21 和 1.26 系列的 `items.json`、`blocks.json` 和 `blockStates.json`。在源码目录运行 `python tools/bedrock_vanilla_rules.py <minecraft-data/data目录>` 可重新生成 `BedrockVanillaRules.cs`。界面选择器只列出其中的常用物品，中文名称使用本项目的物品名称。

异名及旧数据值另参考 [Bedrock 旧版数据](https://github.com/PrismarineJS/minecraft-data/blob/master/data/bedrock/common/legacy.json)、[去皮木](https://minecraft.wiki/w/Stripped_Wood)、[失活珊瑚块](https://minecraft.wiki/w/Dead_Coral_Block)和[珊瑚扇](https://minecraft.wiki/w/Coral_Fan)。物品属性字段核对了 [Chunker 的基岩版物品读写](https://github.com/HiveGamesOSS/Chunker/blob/main/cli/src/main/java/com/hivemc/chunker/conversion/encoding/bedrock/base/resolver/itemstack/BedrockItemStackResolver.java)、[基岩版药水数据值](https://learn.microsoft.com/en-us/minecraft/creator/documents/create-custom-potions?view=minecraft-bedrock-stable)和[药箭数据值示例](https://minecraft-blog.net/en/items/tipped_arrow_healing)。副手规则参照 [基岩版 26.70 更新记录](https://www.minecraft.net/en-us/article/minecraft--bedrock-edition-26-70-changelog)。

物品 ID、堆叠上限和 1.12.2 旧物品元数据映射来自 PrismarineJS 的开源 minecraft-data，npm 包 `minecraft-data@3.120.0`。原始版本数据路径分别为包中的 `minecraft-data/data/pc/` 与 `minecraft-data/data/pc/common/legacy.json`。按五个 Java 版本提取数据，排除空气，修正 1.12.2 唱片 `record_13` 的堆叠上限为 1。只保留 ID、数量、映射等规则数据。

- https://www.npmjs.com/package/minecraft-data/v/3.120.0
- https://github.com/PrismarineJS/minecraft-data
- https://github.com/PrismarineJS/node-minecraft-data

上游数据仓库和 npm 包声明采用 MIT 许可。以下保留许可文字及来源署名。

Copyright (c) PrismarineJS contributors, Romain Beaumont

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
