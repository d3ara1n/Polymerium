# Play 与 Studio 的实例架构

Play 和 Studio 是同一实例的两种工作环境。进入 Studio 不复制实例、不解除来源锁定、不要求 Git。Play 面向日常游玩，Studio 面向整合包制作。引擎能力属于 Trident，桌面端负责呈现、交互和当前会话。

## 导航与生命周期

- [NavigationService](../src/Polymerium.Avalonia/Services/NavigationService.cs) 的 `OpenPlay` 和 `OpenStudio` 接收实例 Key 和可选目标页。普通打开和创建完成进入 Play，构建快捷入口直达 Studio 的构建页，不触发导出。
- [InstanceShellPage](../src/Polymerium.Avalonia/Pages/InstanceShellPage.axaml) 持有公共身份栏、启动设置和实例操作。内部 Frame 切换工作环境，不把切换操作压入全局返回历史。环境各自声明子页和微件，显式目标优先于记忆位置。
- [InstanceSessionService](../src/Polymerium.Avalonia/Services/InstanceSessionService.cs) 按已加载的 Profile 对象持有会话，实例删除后复用同名 Key 不能继承旧草稿。会话保留两端的子页位置、Studio 侧栏和日志面板状态、发布草稿以及最近一次成功构建。不要缓存页面或依靠隐藏视图保存状态。
- [InstanceEnvironmentPage](../src/Polymerium.Avalonia/Controls/InstanceEnvironmentPage.cs) 协调子页选择和激活。子页接收 `InstanceContextParameter`，临时审阅目标随单次导航传递。事件和预览资源随视图释放。Studio 日志面板独立于当前子页，复用仪表盘的日志视图。
- 实例活动的唯一来源是 Trident 的 `InstanceManager`。桌面端用 `InstanceStateAggregator` 订阅活动，用 `InstanceStateService` 读取文件差异、整合包源、附件和 Patch 等状态。不要用当前页面是否可见推断游戏是否运行。

## 设置的归属

| 内容 | 负责人 | 写入边界 |
| --- | --- | --- |
| 全局默认值和实例启动设置 | [InstanceRuntimeSettingsModalModel](../src/Polymerium.Avalonia/ModalModels/InstanceRuntimeSettingsModalModel.cs) | 显式保存改动的字段。清除覆盖后按各字段规则回退，不改正在运行的进程。 |
| 单次试运行参数 | [StudioRunDialogModel](../src/Polymerium.Avalonia/DialogModels/StudioRunDialogModel.cs) 与 [InstanceService](../src/Polymerium.Avalonia/Services/InstanceService.cs) | 仅交给本次启动，不改配置或导出预设。普通试运行仍使用作者实例的运行目录。 |
| 发布名称、作者和版本 | [ModpackReleaseService](../src/Polymerium.Avalonia/Services/ModpackReleaseService.cs) | 未保存的草稿不参与导出。保存写入已有 `modpack.*` 键，导出窗口的一次性编辑只作用于副本。 |
| 导出选项 | [ModpackExportService](../src/Polymerium.Avalonia/Services/ModpackExportService.cs) 和 Trident `ExporterAgent` | 预设只保存格式与导出选项。Trident 格式可明确携带实例中的指定覆盖项，不代入全局默认值或单次参数。 |

启动设置和发布资料使用 `ProfileManager.TryUpdateOverrides` 核对管理器中的原值，冲突时保留草稿。该检查不是跨进程文件锁。构建还会核对磁盘配置。

## 从审阅到产物

1. [构建页](../src/Polymerium.Avalonia/PageModels/StudioBuildPageModel.cs) 区分整合包源 `import/`、运行目录 `build/` 和本地保留 `persist/`。点击差异后，[工作区](../src/Polymerium.Avalonia/PageModels/StudioWorkspacePageModel.cs) 重新扫描并按相对路径定位，不自动勾选或同步。忽略差异不排除源文件。同步以整份文件为单位；时间戳不能证明哪一方修改了内容。同步、Git 提交与导出是三个独立操作。
2. [ExportPackageHelper](../submodules/Trident.Net/src/TridentCore.Core/Utilities/ExportPackageHelper.cs) 统一包声明的预览分类和导出规则。标签排除不移除整合包源中的同名文件。在线 Trident 保留禁用声明；离线打包还需解析包并应用部署规则。
3. [ExporterAgent](../submodules/Trident.Net/src/TridentCore.Core/Services/ExporterAgent.cs) 固定配置副本和选项并准备格式元数据。[ExportPlan](../submodules/Trident.Net/src/TridentCore.Core/Exporters/ExportPlan.cs) 生成最终路径、来源、大小、摘要和包处理结果。路径冲突时格式元数据与附件优先，其次是整合包源，最后是包文件。确认后使用同一计划，不再重新解析包。
4. 打包过程中核对实际写入的字节，完成后复核输入。发现变化必须重新审阅。本地路径用同目录临时文件替换；不能提供本地路径的存储提供方在验证成功后接收归档，最后复制的原子性取决于提供方。
5. [构建记录](../submodules/Trident.Net/src/TridentCore.Abstractions/Exporters/ExportReceipt.cs) 可单独保存，包含归档摘要、清单和最近一次产物验证结果。记录不是签名，也不能保证日后重新解析在线引用得到同一版本。

## 产物验证

[ModpackValidationService](../src/Polymerium.Avalonia/Services/ModpackValidationService.cs) 将验证绑定到具体构建，而非发起操作的页面。[ImporterAgent](../submodules/Trident.Net/src/TridentCore.Core/Services/ImporterAgent.cs) 校验归档私有副本的大小与 SHA-256，再从同一份副本导入并核对文件。[InstanceManager](../submodules/Trident.Net/src/TridentCore.Core/Services/InstanceManager.Validation.cs) 管理临时实例、取消和清理。

导入、部署、试运行逐层增加验证范围。临时实例不注册到实例库，不复用作者存档、用户层 Patch、账号或个人启动参数。试运行使用临时体验账号和托管 Java。验证共享下载缓存，**不是安全沙箱**。进程分离或退出状态不确定时保留目录。正常退出仅代表进程退出码为零，游戏内容与服务端兼容性仍需人工检查。

跨次构建的依赖固定、双向文件同步的共同基准、独立的作者建议配置都需要 Trident 提供相应契约，不应由桌面端根据文件时间或本机设置推断。
