# 独立依赖更新与后续适配

- 立案日期：2026-12-11
- 验收日期：2026-12-11 15:10:14 CST

## 实施方案与改动

### 1. Huskui 系列接入
- 在 `Huskui.Avalonia` 完成 Avalonia 12.2 原生 `Visual.BackdropEffect` 与 macOS 失焦原生材质适配并发布 `2.3.0` 后，将 `src/Polymerium.Avalonia/Polymerium.Avalonia.csproj` 更新至 `Huskui.Avalonia 2.3.0`、`Huskui.Avalonia.Code 1.7.0`、`Huskui.Avalonia.Markdown 1.6.0`。
- 配套覆盖层主题简化已于前置提交 `3039d8cd` 完成；`changelogs/rolling.md` 在 Avalonia 12.2 条目中补充 `Huskui.Avalonia` 归属。

### 2. 低风险维护补丁与稳定版切换
- `LiveChartsCore.SkiaSharpView.Avalonia`：`2.1.0-dev-798` → `2.2.0`（切回官方支持 Avalonia 12 的稳定版）。
- `Microsoft.Extensions.*`（主应用及 Trident 共 12 个包）：`10.0.12` → `10.0.16`，保持 .NET 10 维护线，不跨 .NET 11。
- 缓存与序列化：`ZiggyCreatures.FusionCache` / `NeueccMessagePack` `2.9.0` → `2.10.0`；因适配器绑定 `MessagePack 3.1.12`，`MessagePack` 仅升至 `3.1.12`，不跨 4.x。
- 其余常规更新：`DynamicData 9.5.0`、`FluentIcons.Avalonia 2.1.345`、`FreeSql.Provider.SqliteCore 3.5.312`、`Irihi.Lingua 1.1.0`、`Markdig 1.6.0`、`SkiaSharp` + `SkiaSharp.NativeAssets.Linux 4.159.0`、`Tomlyn 2.11.2`、`ReverseMarkdown 6.4.1`、`ModelContextProtocol 2.4.1`。

### 3. 带破坏性变更的大版本迁移
- **`Sentry` `6.12.0` → `7.1.0`**：主应用已通过 `Startup.cs` 单点调用 `SentrySdk.Init` 且未使用日志集成，`publish.yml` 已显式启用 `-p:SentryUploadSymbols=true`，升级后无编译警告与行为回归。
- **`CsvHelper` `33.1.0` → `34.1.0`**：在 `InstanceSetupPageModel.cs` 中移除已删除的 `CsvHelper.Configuration`，将 `ExportedEntry` 改为 `[CsvRecord] internal partial record` 满足源生成器 `CSVH004` 约束，读写入口改为 `CsvReader.FromFile` / `CsvWriter.ToFile`，源生成映射与旧版 10 列 CSV 格式完全兼容。
- **`Refit` `16.3.0` → `18.2.0`**：
  - 移除主应用中未使用的 `Refit.Reflection`。
  - `TridentCore.Core` 将 `LowercaseBoolUrlParameterFormatter.Format` 签名从 `ICustomAttributeProvider` 更新为无反射的 `IParameterAttributeProvider`。
  - 在 `RepositoryAgent`、`YggdrasilService`、`ServiceCollectionExtensions` 中为全部 `SystemTextJsonContentSerializer` 的 `JsonSerializerOptions` 显式配置 `TypeInfoResolver = new DefaultJsonTypeInfoResolver()`，适配 v17/v18 核心包移除隐式反射 JSON 解析的变更。
  - 联动升级上游自有库 `MirrorChyan.Net` → `1.0.5`（补齐 `RestService.ForGenerated` 与 `DefaultJsonTypeInfoResolver`）及 `VelopackExtension.MirrorChyan` → `1.0.9`（并同步迁移两库至 NuGet Trusted Publishing），主应用随之升至 `1.0.9`。
- **`GitVersion.MsBuild` `6.8.2` → `7.0.1`**：
  - 将主仓与 Trident 子模块的 `GitVersion.yml` 迁移至 v7 `calculation:` / `output:` 结构并通过 `gitversion config validate`。
  - 主应用 `ServiceCollectionExtensions.cs` 将 `GitVersionInformation.PreReleaseTag` 更新为 `GitVersionInformation.PreReleaseLabel`。
  - 主仓 `.github/workflows/publish.yml` 与子模块 `.github/workflows/publish-cli.yml` 升级至 `gittools/actions/gitversion/*@v5`（`versionSpec: 7.x`），移除已废弃的 `useConfigFile` 输入，输出键改为 `preReleaseLabel` / `majorMinorPatch` / `semVer`。

### 4. Win32 合成交换链评估结论
- 核查 Avalonia 12.2.1 `Win32PlatformOptions.UseCompositionSwapChain` 文档：该选项主要优化全屏窗口的独立翻转延迟，但在 WinUI Composition 透明材质路径下会带来每窗口双倍全尺寸缓冲区开销以及交互缩放时的视觉同步松散，官方默认关闭（`null`）。
- 决定维持默认关闭，不显式开启。

## 验收结果
- `Polymerium.slnx` Debug 与 Release 全方案 0 警告 0 错误通过。
- `trident` CLI 联网冒烟（`repository status`、`package search`、`loader list`）验证 CurseForge、Modrinth（v2/v3）与 PrismLauncher 正常反序列化。
- `GitVersion 7.0.1` 本地校验双仓配置文件及 tagged commit（`v1.13.6`）输出，确认正式 tag 下 `PreReleaseLabel` 为空、`SemVer` 与 tag 一致。
- Windows 实机运行体验验收无异常（含 MirrorChyan 更新源、界面渲染与透明材质表现）。
