# 账号数据损坏时静默跳过而不崩溃

- 立案日期：2026-10-25
- 验收与回填日期：2026-12-11

## 实际方案

最终确定不做软件内损坏条目展示或删除入口，而是参照 `ProfileManager` 处理损坏 `profile.json` 的方式：损坏账号行保留在数据库中不动，在读取侧静默跳过并记录日志，使其成为不可用记录，避免个别坏行导致启动器无法打开或功能崩溃。

### 改动内容

- **`src/Polymerium.Avalonia/Utilities/AccountHelper.cs`**
  - 强化 `ToCooked`，除 JSON 反序列化失败或返回 `null` 外，若 `Uuid` 或 `Username` 为 `null` 也抛出 `FormatException`。
  - 新增 `TryToCooked` 非抛异常解析方法。
- **`src/Polymerium.Avalonia/Services/PersistenceService.cs`**
  - 注入 `ILogger<PersistenceService>`，新增 `IsUsableAccount` 统一校验，反序列化失败时记录 `Warning` 日志并跳过。
  - 在 `GetAccounts()`、`GetDefaultAccount()`、`GetAccount(string uuid)`、`HasMicrosoftAccount()` 全部读取入口过滤不可用记录，覆盖所有消费页面与启动/导出路径（当实例绑定的账号损坏时，启动沿用既有 `AccountNotFoundException` 提示）。
  - 将 `AppendAccount` 改为 `InsertOrUpdate`，避免用户重新登录曾损坏的同一 UUID 时触发 SQLite 主键冲突。

## 验收结果

- `dotnet build "Polymerium.slnx"` 通过（0 警告，0 错误）。
- 全部账号读取入口统一收口于 `PersistenceService`，损坏行不再引发未处理异常。
