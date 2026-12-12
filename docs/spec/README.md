# RandPlay 规格文档（v2 的唯一输入）

本目录是"规格侧"的产物：从旧版（Win32）提取出的外部行为记录，以及新版（v2，Avalonia）必须满足的功能规格。
旧实现已在重写完成后从仓库删除；`legacy-behavior.md` 与 `legacy-defects.md` 中引用的源码路径仅作历史记录。

## 净室规则（历史）

| 阶段 | 当时能否阅读旧实现 | 依据 |
|---|---|---|
| A · 规格：编写或修订本目录文档 | 可以 | 旧代码本身 |
| B · 实现：编写 `src/`、`tests/` | **禁止** | 仅 `functional-spec.md` |
| C · 对照验证：执行 `parity-checklist.md` | 可以（只读） | 清单 + 两版程序的黑盒行为 |

实现过程中发现规格有歧义或缺漏时：**先改规格，再写代码**，不要去别处找答案。

重写方案明确批准从旧实现沿用的只有两项非代码资产：`LICENSE` 与应用图标（现位于
`src/RandPlay.App/Assets/`）。其余内容一律依据规格重新编写。

旧实现已删除；对照验证阶段只能使用归档的 v1 发布包，或直接以本目录的行为记录为准。

## 文档一览

| 文档 | 用途 | 实现阶段 |
|---|---|---|
| [`functional-spec.md`](functional-spec.md) | 新版功能规格 | **必须读**，唯一输入 |
| [`legacy-behavior.md`](legacy-behavior.md) | 旧版实际行为（提取记录） | 不需要读 |
| [`legacy-defects.md`](legacy-defects.md) | 旧版缺陷与新版处置 | 不需要读 |
| [`parity-checklist.md`](parity-checklist.md) | 两平台对照验证清单 | 验证阶段读 |
| [`../adr/`](../adr/) | 架构决策记录 | 按需读 |

## 来源与可信度

`legacy-behavior.md` 与 `legacy-defects.md` 由三路独立通读旧代码（核心逻辑、界面逻辑、资源与文档）汇总而成，关键结论经过第二人复核。两份文档中的"行为"均来自**阅读源码**，未实际运行旧程序；标注"（推断）"的条目依赖操作系统的运行期行为，未经实测。
