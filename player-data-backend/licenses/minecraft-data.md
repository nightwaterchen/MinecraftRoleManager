# Java 原版物品规则数据来源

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
