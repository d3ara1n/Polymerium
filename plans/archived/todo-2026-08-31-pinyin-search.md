# 拼音首字母搜索

- 立案日期：2026-08-31
- 验收与回填日期：2026-12-11

## 实际方案

选用维护更近、原生支持 `net10.0` 且内置词组多音字词典的 `ToolGood.Words.Pinyin`（`3.1.0.4`，MIT），在 `Utilities` 层封装带缓存的无状态匹配工具，直接接入现有本地过滤管道而不修改数据模型。

### 改动内容

- **`src/Polymerium.Avalonia/Polymerium.Avalonia.csproj`**：新增 `ToolGood.Words.Pinyin` `3.1.0.4` 依赖。
- **`src/Polymerium.Avalonia/Utilities/PinyinSearchHelper.cs`**
  - 提供 `Matches(text, query)` 与分级评分 `MatchScore(text, query)`，支持原文、全拼与拼音首字母匹配。
  - 纯 ASCII/数字文本走快速通道，跳过拼音转换与缓存；含中文文本的转换结果按原文缓存在上限 4096 条的 `ConcurrentDictionary` 中。
- **本地搜索管道接入**
  - `InstancesPageModel.BuildTextFilter`（实例列表）
  - `InstanceSetupPageModel.BuildTextFilter`（包配置）
  - `InstanceFilesPageModel.BuildSearchFilter` / `BuildPackSearchFilter`（模组与资源包）
  - `RecipePageModel.BuildQueryFilter`（清单项）
  - `SnapshotManagementPageModel.BuildTextFilter`（快照标签与备注）
  - `PersistenceService.IsFavoriteQueryMatched`（本地收藏）
  - `CommandPaletteService`（全局命令面板加权排序）

## 验收结果

- `dotnet build "Polymerium.slnx"` 通过（0 警告，0 错误），已随全局命令面板完成实机验收。
