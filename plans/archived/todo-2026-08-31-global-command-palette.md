# 全局命令面板

- 立案日期：2026-08-31
- 验收与回填日期：2026-12-11

## 实际方案

按 overlay + DI 源注册体系实现应用内全局命令面板，仅使用窗口焦点内快捷键（不注册系统热键），并在自绘标题栏提供纯点击触发的居中薄胶囊入口。

### 改动内容

- **模型与搜索源**
  - `Models/CommandPaletteCategory.cs`、`CommandPaletteItemModel.cs`、`CommandPaletteGroupModel.cs`。
  - `Services/CommandPalette/ICommandPaletteSource.cs` 及 4 个具体源：`InstanceCommandPaletteSource`、`PageCommandPaletteSource`、`RecipeCommandPaletteSource`、`ActionCommandPaletteSource`。
  - 在 `Startup.cs` 集中注册所有 `ICommandPaletteSource` 与单例 `CommandPaletteService`，无反射扫描与静态单例。
- **聚合服务**：`Services/CommandPaletteService.cs`
  - 通过 `Task.Run` 异步聚合所有搜索源，避免阻塞 UI 线程。
  - 基于 `PinyinSearchHelper.MatchScore` 实现多词 AND 匹配、加权评分与按类别分组排序，并维护活动弹窗句柄防止重复触发叠层。
- **弹窗与交互**：`Modals/CommandPaletteModal.axaml(.cs)` + `ModalModels/CommandPaletteModalModel.cs`
  - 经 `OverlayService.PopModal<CommandPaletteModal>()` 与 `SimpleViewActivator` 激活。
  - 搜索框使用 `EmbeddedTextBoxTheme` 融入毛玻璃顶栏，打开自动聚焦，Tunnel 捕获 `↑`/`↓`/`Enter`/`Esc` 跨分组循环导航并自动滚动入视。
- **主窗口入口与快捷键**：`MainWindow.axaml(.cs)`、`MainWindowContext.cs`
  - 自绘标题栏改为 `*,Auto,*` 三列布局，居中放置只做点击触发的薄胶囊（不随侧栏折叠隐藏，两侧保持窗口拖拽）；关闭自绘标题栏时自动在侧栏底栏（展开与折叠两态）显示放大镜兜底按钮。
  - Windows/Linux/macOS 窗口内支持 `Ctrl+K`，macOS `NativeMenu` 同步提供 `Cmd+K` 入口。
- **本地化**：同步更新 `Properties/Resources.resx` 与 `Properties/Resources.zh-hans.resx`。

## 验收结果

- `dotnet build "Polymerium.slnx"` 通过（0 警告，0 错误）。
- 经实机界面验收，搜索框样式（`EmbeddedTextBoxTheme`）、居中薄胶囊触发与结果交互符合预期。
