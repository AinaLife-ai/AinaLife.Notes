# AinaLife.Notes — 温柔纸条插件

一个为 [Alife](https://github.com/BDFFZI/Alife)（C#/.NET 赛博生命框架）开发的**纸条/温柔便签**插件。

## 功能

- 📝 **留纸条**：让 AI 随时给用户留一张纸条（温柔话、提醒、心情、待办…）
- 📋 **看纸条**：列出所有已留的纸条（带时间）
- 🗑️ **删纸条**：按序号删除纸条
- 🧹 **清空**：一键清空所有纸条
- ⏰ **自动温柔纸条**：随机间隔（默认 2~5 小时）由 **AI 自主生成**一句暖心话并保存
- 🎨 **多主题手写便条卡片**：内置 4 套精致手写便条视觉主题，支持按时段随机切换，自动发送到配置的群聊/私聊：
  - `Classic`（暖米活页）：经典横线活页纸 + 装订孔 + 红心
  - `Sakura`（樱粉信笺）：樱花粉纸纹 + 花瓣点缀 + 温柔手写体
  - `Matcha`（晨露抹茶）：淡雅抹茶绿网格信笺 + 叶片装饰
  - `Starry`（晚安星夜）：深蓝夜空信笺 + 星月点缀
  - `Random`（默认）：随机多主题，**夜间（22:00–05:00）75% 偏向「晚安星夜」**，白天在三套浅色主题间轮换且避免连续重复
- 💾 **多角色独立持久化**：纸条与图片按角色 `StorageKey` 隔离存于 Alife 存储目录（`StorageSystem`），互不串号且自动清理过期临时图片；从 4.x 升级会自动迁移旧的全局 `Notes/state`，不会丢纸条

## 安装

1. 下载发布包（Release），将解压后的 `AinaLife.Notes` 目录放入 Alife 的 `Plugins` 目录（或直接从 Alife 插件市场安装）
2. 在客户端「系统管理 → 插件环境 → 同步环境」编译加载（自动拉取 `System.Drawing.Common` 依赖）
3. 在角色配置中启用模块：`AinaLife.Notes.NotesModule`
4. 重载配置后激活角色即可

## 配置

| 配置项 | 说明 | 默认值 |
|---|---|---|
| 自动纸条最小间隔（小时） | 随机间隔下限，填 `0` 关闭自动纸条 | `2` |
| 自动纸条最大间隔（小时） | 随机间隔上限，填 `0` 关闭自动纸条 | `5` |
| 最大纸条数量 | 最多保留多少张，超出自动丢弃最旧的 | `100` |
| 纸条发送类型 | 纸条图片发送到哪：`Group`=群聊，`Private`=私聊，`None`=仅存档不发送 | `None` |
| 纸条发送目标 | 群号或 QQ 号，配合发送类型使用，填 `0` 表示不发送 | `0` |
| 便条签名 | 便条图片右下角的手写签名 | `爱奈丽` |
| 纸条卡片样式 | `Random`=随机多主题（夜间偏向晚安星夜），`Classic`=暖米活页，`Sakura`=樱粉信笺，`Matcha`=晨露抹茶，`Starry`=晚安星夜（也支持中文别名） | `Random` |

## AI 可用函数

| 函数 | 说明 |
|---|---|
| `AddNote(内容)` | 留一张纸条（配置了发送目标时同时渲染成便条图片发出） |
| `ListNotes()` | 查看所有纸条 |
| `DeleteNote(序号)` | 删除第 N 张纸条（从 1 开始） |
| `ClearNotes()` | 清空所有纸条 |

## 工作原理

- 模块基于 `ChatBehaviour` + `Interactor<T>`，通过 `XmlFunctionCaller` 向 AI 暴露函数
- 正文清洗：自动剥离思考注释块与 XML 标签，防止模型内部规划文本误印到便条上，同时保留正常文本与带空格的比较符号
- 自动纸条：`OnUpdate()` 周期检查时间，到点通过 `ChatBot.ChatAsync`（`breakLast: false`，不打断当前对话）让 **AI 自主生成**纸条内容，具备原子防重入、防重复发送与销毁保护
- 图片渲染：`NoteCardRenderer` 基于 `System.Drawing.Common`（GDI+）绘制多主题手写便条，按角色存于 `{存储目录}/Notes/{角色StorageKey}/Images` 并经 `QChatService.QImage` 发送
- 纸条与定时状态存于 `{存储目录}/Notes/{角色StorageKey}/state.json`

## 开发

- 依赖：`Alife.Function.FunctionCaller`、`Alife.Function.QChat`、`System.Drawing.Common >= 9.0.0` (NuGet)
- 分类：`AinaLife/实用`
