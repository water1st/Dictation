# Dictation Agent Instructions

执行本仓库任务前，必须核对用户授权、对应 Task 及当前仓库状态，并根据下表读取所有适用的规则文件。实施、验证和交付均须遵守这些规则规定的前置条件、执行顺序与验收要求；不得跳过流程门禁、擅自变更步骤、扩大授权范围，或将未核实的结果视为已完成。规则冲突时优先遵守适用范围更具体的要求；仍无法确定时，停止受影响操作并报告。

## 通用工作指令

用户发出未指定具体 Task 的“干活”“开始工作”“继续开发”等工作指令时，必须按 `rules/project-management.md` 的「单次工作调度」执行；不得只检查 `開發中` 或要求用户指定任务。指定任务、专项操作或仅要求讨论、排期、Review 时按具体指令处理。

## 规则目录

| 适用内容 | 规则文件 |
|---|---|
| 系统架构、模块依赖、核心业务流程与算法 | `rules/architecture.md` |
| SQLite 用户数据库、日语及英语只读词库的表、字段、约束与索引 | `rules/database-schema.md` |
| 第三方词库与语音资源来源、版本、哈希、运行布局及许可归属 | `rules/resources.md` |
| C# 命名、文件组织、类型及注释规范 | `rules/code-style.md` |
| WPF 主题、组件、页面布局与界面验收 | `rules/ui-design.md` |
| Git 分支、TDD、开发步骤、验证、PR、状态流转 | `rules/workflow.md` |
| Trello Task、身份、Checklist、任务生命周期与版本 | `rules/project-management.md` |
| 需求和设计文档、最终状态、文档版本 | `rules/design-documents.md` |
| GitHub/Trello/Google Drive 插件、开发环境、SDK、工具与工作区 | `rules/tooling.md` |

项目身份及版本配置以 `ProjectInfo.json` 为准。项目 Skills 位于 `.agents/skills/`，其适用条件由相应规则指定。
