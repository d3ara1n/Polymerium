using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FreeSql.DataAnnotations;
using Microsoft.Extensions.Logging;
using NanoidDotNet;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions.Repositories;
using TridentCore.Abstractions.Repositories.Resources;
using TridentCore.Core.Accounts;
using TridentCore.Core.Engines.Launching;
using TridentCore.Pref;

namespace Polymerium.Avalonia.Services;

public class PersistenceService(IFreeSql freeSql, ILogger<PersistenceService> logger)
{
    #region ActionKind enum

    public enum ActionKind { Install, Update, Unlock, Reset, Rename, EditPackage, EditLoader }

    #endregion

    #region Nested type: Account

    public class Account
    {
        [Column(IsPrimary = true)]
        public required string Uuid { get; set; }

        public required string Kind { get; set; }

        [Column(DbType = "BLOB")]
        public required string Data { get; set; }

        public required DateTime EnrolledAt { get; set; }
        public required DateTime? LastUsedAt { get; set; }
        public required bool IsDefault { get; set; }
    }

    #endregion

    #region Nested type: AccountSelector

    public class AccountSelector
    {
        [Column(IsPrimary = true)]
        public required string Key { get; set; }

        public required string Uuid { get; set; }
    }

    #endregion

    #region Nested type: Action

    [Index("{TableName}_idx_key_kind_at", "Key, Kind, At DESC")]
    public class Action
    {
        public DateTime At { get; set; } = DateTime.Now;
        public required string Key { get; set; }

        public required ActionKind Kind { get; set; }
        public string? Old { get; set; }
        public string? New { get; set; }
    }

    #endregion

    #region Nested type: Activity

    [Index("{TableName}_idx_key_end", "Key, End DESC")]
    public class Activity
    {
        public required string Key { get; set; }

        public required DateTime Begin { get; set; }
        public required DateTime End { get; set; }
        public required string AccountId { get; set; }
        public required bool DieInPeace { get; set; }
        public LaunchOutcome? Outcome { get; set; }
    }

    #endregion

    #region Nested type: WidgetLocalSection

    public class WidgetLocalSection
    {
        [Column(IsPrimary = true)]
        public required string Key { get; set; }

        [Column(IsPrimary = true)]
        public required string WidgetId { get; set; }

        [Column(IsPrimary = true)]
        public required string Indicator { get; set; }

        [Column(DbType = "BLOB")]
        public required string Data { get; set; }
    }

    #endregion

    #region Nested type: ViewState

    public class ViewState
    {
        [Column(IsPrimary = true)]
        public required string Key { get; set; }

        [Column(DbType = "BLOB")]
        public required string Data { get; set; }
    }

    #endregion

    #region Nested type: FavoriteProject

    public class FavoriteProject
    {
        [Column(IsPrimary = true)]
        public required string Label { get; set; }

        [Column(IsPrimary = true)]
        public required string Namespace { get; set; }

        [Column(IsPrimary = true)]
        public required string ProjectId { get; set; }

        public required string ProjectName { get; set; }
        public required string Author { get; set; }
        public required string Summary { get; set; }
        public required string Reference { get; set; }
        public string? Thumbnail { get; set; }
        public required ResourceKind Kind { get; set; }
        public required ulong DownloadCount { get; set; }
        public required DateTime CreatedAt { get; set; }
        public required DateTime UpdatedAt { get; set; }
        public DateTime AddedAt { get; set; } = DateTime.Now;

        [Column(DbType = "BLOB")]
        public required string Tags { get; set; }
    }

    #endregion

    #region Nested type: PinnedInstance

    public class PinnedInstance
    {
        [Column(IsPrimary = true)]
        public required string Key { get; set; }
    }

    #endregion

    #region Nested type: InstanceTag

    public class InstanceTag
    {
        [Column(IsPrimary = true)]
        public required string Key { get; set; }

        [Column(IsPrimary = true)]
        public required string Tag { get; set; }
    }

    #endregion

    #region Nested type: UpdateBlacklist

    public class UpdateBlacklist
    {
        [Column(IsPrimary = true)]
        public required string Key { get; set; }

        [Column(IsPrimary = true)]
        public required string Label { get; set; }

        [Column(IsPrimary = true)]
        public required string Namespace { get; set; }

        [Column(IsPrimary = true)]
        public required string ProjectId { get; set; }

        public string? VersionId { get; set; }
    }

    #endregion

    #region Nested type: Recipe

    public class Recipe
    {
        [Column(IsPrimary = true)]
        public required string Id { get; set; }

        public required string Name { get; set; }

        public string? Description { get; set; }

        public required DateTime CreatedAt { get; set; }

        public required DateTime UpdatedAt { get; set; }
    }

    #endregion

    #region Nested type: RecipeItem

    public class RecipeItem
    {
        [Column(IsPrimary = true)]
        public required string RecipeId { get; set; }

        [Column(IsPrimary = true)]
        public required string Label { get; set; }

        [Column(IsPrimary = true)]
        public required string Namespace { get; set; } = string.Empty;

        [Column(IsPrimary = true)]
        public required string ProjectId { get; set; }

        [Column(DbType = "BLOB")]
        public string Tags { get; set; } = "[]";

        public string? Note { get; set; }
    }

    #endregion


    #region Actions

    public void AppendAction(Action action) => freeSql.Insert(action).ExecuteAffrows();

    public IReadOnlyList<Action> GetActions(string key, int pageIndex, int pageSize, out int totalCount)
    {
        var query = freeSql.Select<Action>().Where(x => x.Key == key && x.Kind == ActionKind.EditPackage);

        totalCount = (int)query.Count();

        return query.OrderByDescending(x => x.At).Skip(pageIndex * pageSize).Take(pageSize).ToList();
    }

    public IReadOnlyList<Action> GetActions(string key) =>
        freeSql
           .Select<Action>()
           .Where(x => x.Key == key && x.Kind == ActionKind.EditPackage)
           .OrderByDescending(x => x.At)
           .ToList();

    public int ClearActions(string key) => freeSql.Delete<Action>().Where(x => x.Key == key).ExecuteAffrows();

    public int ClearAllActions() => freeSql.Delete<Action>().Where("1=1").ExecuteAffrows();

    #endregion

    #region Activity

    public void AppendActivity(Activity activity) => freeSql.Insert(activity).ExecuteAffrows();

    public Activity? GetLastActivity(string key) =>
        freeSql.Select<Activity>().Where(x => x.Key == key).OrderByDescending(x => x.End).First();

    public Activity? GetLastActivity() => freeSql.Select<Activity>().OrderByDescending(x => x.End).First();

    public TimeSpan GetTotalPlayTime(string key)
    {
        var totalSeconds = freeSql.Select<Activity>().Where(x => x.Key == key).Sum(x => (x.End - x.Begin).TotalSeconds);
        return TimeSpan.FromSeconds((double)totalSeconds);
    }

    public TimeSpan GetTotalPlayTime()
    {
        var totalSeconds = freeSql.Select<Activity>().Sum(x => (x.End - x.Begin).TotalSeconds);
        return TimeSpan.FromSeconds((double)totalSeconds);
    }

    public int GetActiveDays(string key) =>
        (int)freeSql.Select<Activity>().Where(x => x.Key == key).GroupBy(x => x.End.Date).Count();

    public int GetActiveDays() => (int)freeSql.Select<Activity>().GroupBy(x => x.End.Date).Count();

    public int GetSessionCount(string key) => (int)freeSql.Select<Activity>().Where(x => x.Key == key).Count();

    public int GetSessionCount() => (int)freeSql.Select<Activity>().Count();

    // Legacy sessions have no outcome; their original classification is retained.
    public int GetCrashCount(string key) =>
        (int)freeSql.Select<Activity>()
            .Where(x => x.Key == key && (x.Outcome == LaunchOutcome.Crashed || (x.Outcome == null && !x.DieInPeace)))
            .Count();

    public int GetCrashCount() =>
        (int)freeSql.Select<Activity>()
            .Where(x => x.Outcome == LaunchOutcome.Crashed || (x.Outcome == null && !x.DieInPeace))
            .Count();

    public int GetTotalPlayTimeRank(string key)
    {
        // WARNING: FreeSql 的 SQLite 方言只对 TotalSeconds 生成正确翻译（strftime('%s') 差值），
        //  换成 TotalHours 会生成 strftime('%h')（月份缩写），统计值恒错，勿改。
        var playTimes = freeSql
                       .Select<Activity>()
                       .GroupBy(x => x.Key)
                       .ToList(g => new
                       {
                           Key = g.Key,
                           TotalSeconds = g.Sum((g.Value.End - g.Value.Begin).TotalSeconds)
                       })
                       .OrderByDescending(x => x.TotalSeconds)
                       .ToList();

        var rank = playTimes.FindIndex(x => x.Key == key);
        return rank == -1 ? playTimes.Count + 1 : rank + 1;
    }

    public TimeSpan GetDayPlayTime(string key, DateTimeOffset date)
    {
        var totalSeconds = freeSql
                          .Select<Activity>()
                          .Where(x => x.Key == key && x.End.Date == DateTimeHelper.ToPersistedLocalDateTime(date).Date)
                          .Sum(x => (x.End - x.Begin).TotalSeconds);
        return TimeSpan.FromSeconds((double)totalSeconds);
    }

    public double GetPercentageInTotalPlayTime(string key)
    {
        var keyTotalSeconds = freeSql
                             .Select<Activity>()
                             .Where(x => x.Key == key)
                             .Sum(x => (x.End - x.Begin).TotalSeconds);

        var allTotalSeconds = freeSql.Select<Activity>().Sum(x => (x.End - x.Begin).TotalSeconds);

        if (allTotalSeconds == 0)
        {
            return 0d;
        }

        return (double)(keyTotalSeconds / allTotalSeconds);
    }

    public Activity? GetFirstActivity(string key) =>
        freeSql.Select<Activity>().Where(x => x.Key == key).OrderBy(x => x.Begin).First();

    public TimeSpan GetLongestSession(string key)
    {
        // FreeSql 的 Max 对空集返回 0，与原先无会话时返回 TimeSpan.Zero 的行为一致
        var longestSeconds = freeSql
                            .Select<Activity>()
                            .Where(x => x.Key == key)
                            .Max(x => (x.End - x.Begin).TotalSeconds);
        return TimeSpan.FromSeconds(longestSeconds);
    }

    public TimeSpan GetWeekPlayTime(string key, int weeksAgo)
    {
        var weekStart = DateTime.Today.AddDays(-(int)DateTime.Today.DayOfWeek - weeksAgo * 7);
        var weekEnd = weekStart.AddDays(7);
        var totalSeconds = freeSql
                          .Select<Activity>()
                          .Where(x => x.Key == key && x.End >= weekStart && x.End < weekEnd)
                          .Sum(x => (x.End - x.Begin).TotalSeconds);
        return TimeSpan.FromSeconds((double)totalSeconds);
    }

    public int ClearActivities(string key) => freeSql.Delete<Activity>().Where(x => x.Key == key).ExecuteAffrows();

    public int ClearAllActivities() => freeSql.Delete<Activity>().Where("1=1").ExecuteAffrows();

    #endregion

    #region Accounts

    // Corrupted rows are skipped on read, so re-adding the same UUID must overwrite rather than hit a PK conflict.
    public void AppendAccount(Account account) =>
        freeSql.InsertOrUpdate<Account>().SetSource(account).ExecuteAffrows();

    public IReadOnlyList<Account> GetAccounts() =>
        freeSql.Select<Account>().ToList().Where(IsUsableAccount).ToList();

    public Account? GetDefaultAccount() =>
        freeSql.Select<Account>().Where(x => x.IsDefault).ToList().FirstOrDefault(IsUsableAccount);

    public Account? GetAccount(string uuid)
    {
        var account = freeSql.Select<Account>().Where(x => x.Uuid == uuid).First();
        return account is not null && IsUsableAccount(account) ? account : null;
    }

    public bool HasMicrosoftAccount() =>
        freeSql.Select<Account>().Where(x => x.Kind == nameof(MicrosoftAccount)).ToList().Any(IsUsableAccount);

    private bool IsUsableAccount(Account account)
    {
        try
        {
            _ = AccountHelper.ToCooked(account);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to deserialize account {Uuid} ({Kind}), skipping", account.Uuid, account.Kind);
            return false;
        }
    }

    public void MarkDefaultAccount(string uuid) =>
        freeSql.Transaction(() =>
        {
            // WARNING: FreeSql 对无 Where 的 Update 一律不执行（全表更新保护），清零所有账户的
            //  默认标记必须显式带 Where，哪怕条件恒真。
            freeSql.Update<Account>().Where(x => true).Set(x => x.IsDefault, false).ExecuteAffrows();
            freeSql.Update<Account>().Where(x => x.Uuid == uuid).Set(x => x.IsDefault, true).ExecuteAffrows();
        });

    public void RemoveAccount(string uuid) => freeSql.Delete<Account>().Where(x => x.Uuid == uuid).ExecuteAffrows();

    public void UseAccount(string uuid) =>
        freeSql.Update<Account>().Where(x => x.Uuid == uuid).Set(x => x.LastUsedAt, DateTime.Now).ExecuteAffrows();

    public void UpdateAccount(string uuid, string data) =>
        freeSql.Update<Account>().Where(x => x.Uuid == uuid).Set(x => x.Data, data).ExecuteAffrows();

    #endregion

    #region AccountSelectors

    public AccountSelector? GetAccountSelector(string key) =>
        freeSql.Select<AccountSelector>().Where(x => x.Key == key).First();

    public void SetAccountSelector(string key, string uuid) =>
        freeSql.Transaction(() =>
        {
            var found = freeSql.Select<AccountSelector>().Where(x => x.Key == key).First();
            if (found != null)
            {
                if (found.Uuid != uuid)
                {
                    freeSql.Update<AccountSelector>().Where(x => x.Key == key).Set(x => x.Uuid, uuid).ExecuteAffrows();
                }
            }
            else
            {
                freeSql.Insert(new AccountSelector { Key = key, Uuid = uuid }).ExecuteAffrows();
            }
        });

    #endregion

    #region PinnedInstance

    public bool IsPinnedInstance(string key) => freeSql.Select<PinnedInstance>().Where(x => x.Key == key).Any();

    public IEnumerable<string> GetPinnedInstanceKeys() => freeSql.Select<PinnedInstance>().ToList(x => x.Key);

    public void SetPinnedInstance(string key, bool pinned)
    {
        if (pinned)
        {
            freeSql.InsertOrUpdate<PinnedInstance>().SetSource(new() { Key = key }).ExecuteAffrows();
        }
        else
        {
            freeSql.Delete<PinnedInstance>().Where(x => x.Key == key).ExecuteAffrows();
        }
    }

    #endregion

    #region Widgets

    public T? GetWidgetLocalData<T>(string key, string widgetId, string indicator)
    {
        var data = freeSql
                  .Select<WidgetLocalSection>()
                  .Where(x => x.Key == key && x.WidgetId == widgetId && x.Indicator == indicator)
                  .First();
        return data == null ? default : JsonSerializer.Deserialize<T>(data.Data);
    }

    public void SetWidgetLocalData<T>(string key, string widgetId, string indicator, T data)
    {
        var serializedData = JsonSerializer.Serialize(data);
        var widgetSection = new WidgetLocalSection
        {
            Key = key,
            WidgetId = widgetId,
            Indicator = indicator,
            Data = serializedData
        };

        freeSql.InsertOrUpdate<WidgetLocalSection>().SetSource(widgetSection).ExecuteAffrows();
    }

    public string[] GetInstanceTags(string key) =>
    [
        .. freeSql.Select<InstanceTag>().Where(x => x.Key == key).ToList(x => x.Tag)
    ];

    public void SetInstanceTags(string key, string[] tags)
    {
        freeSql.Transaction(() =>
        {
            freeSql.Delete<InstanceTag>().Where(x => x.Key == key).ExecuteAffrows();
            if (tags.Length > 0)
            {
                freeSql.Insert(tags.Select(tag => new InstanceTag { Key = key, Tag = tag }).ToList())
                       .ExecuteAffrows();
            }
        });
    }

    public void RemoveInstanceTags(string key) =>
        freeSql.Delete<InstanceTag>().Where(x => x.Key == key).ExecuteAffrows();

    #endregion

    #region ViewStates

    public object? GetViewState(string key, Type type)
    {
        var data = freeSql.Select<ViewState>().Where(x => x.Key == key).First();
        return data == null ? default : JsonSerializer.Deserialize(data.Data, type);
    }

    public void SetViewState(string key, object data)
    {
        var serializedData = JsonSerializer.Serialize(data);
        var state = new ViewState { Key = key, Data = serializedData };
        freeSql.InsertOrUpdate<ViewState>().SetSource(state).ExecuteAffrows();
    }

    #endregion

    #region Favorites

    public bool IsFavoriteProject(string label, string? ns, string projectId) =>
        freeSql
           .Select<FavoriteProject>()
           .Where(x => x.Label == label && x.Namespace == (ns ?? string.Empty) && x.ProjectId == projectId)
           .Any();

    public void AddFavoriteProject(Project project) =>
        AddFavoriteProject(project.Label,
                           project.Namespace,
                           project.ProjectId,
                           project.ProjectName,
                           project.Author,
                           project.Summary,
                           project.Reference,
                           project.Thumbnail,
                           project.Kind,
                           project.DownloadCount,
                           project.Tags,
                           project.CreatedAt,
                           project.UpdatedAt);

    public void AddFavoriteProject(
        string label,
        string? ns,
        string projectId,
        string projectName,
        string author,
        string summary,
        Uri reference,
        Uri? thumbnail,
        ResourceKind kind,
        ulong downloadCount,
        IReadOnlyList<string> tags,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        var existing = freeSql
                      .Select<FavoriteProject>()
                      .Where(x => x.Label == label && x.Namespace == (ns ?? string.Empty) && x.ProjectId == projectId)
                      .First();
        var favorite = new FavoriteProject
        {
            Label = label,
            Namespace = ns ?? string.Empty,
            ProjectId = projectId,
            ProjectName = projectName,
            Author = author,
            Summary = summary,
            Reference = reference.AbsoluteUri,
            Thumbnail = thumbnail?.AbsoluteUri,
            Kind = kind,
            DownloadCount = downloadCount,
            CreatedAt = DateTimeHelper.ToPersistedLocalDateTime(createdAt),
            UpdatedAt = DateTimeHelper.ToPersistedLocalDateTime(updatedAt),
            AddedAt = existing?.AddedAt ?? DateTime.Now,
            Tags = JsonSerializer.Serialize(tags)
        };

        freeSql.InsertOrUpdate<FavoriteProject>().SetSource(favorite).ExecuteAffrows();
    }

    public int RemoveFavoriteProject(string label, string? ns, string projectId) =>
        freeSql
           .Delete<FavoriteProject>()
           .Where(x => x.Label == label && x.Namespace == (ns ?? string.Empty) && x.ProjectId == projectId)
           .ExecuteAffrows();

    public IReadOnlyList<FavoriteProject> SearchFavoriteProjects(
        string query,
        Filter filter,
        uint pageIndex,
        uint pageSize,
        out int totalCount)
    {
        var normalizedQuery = query.Trim();
        var select = freeSql.Select<FavoriteProject>();

        if (filter.Kind is { } kind)
        {
            select = select.Where(x => x.Kind == kind);
        }

        // 关键字匹配依赖 OrdinalIgnoreCase，SQLite LIKE 只对 ASCII 不区分大小写，无法安全下推：
        // 有关键字时取回内存过滤，无关键字路径全 SQL 化（计数 + 排序分页）
        if (normalizedQuery.Length > 0)
        {
            var filtered = select
                          .ToList()
                          .Where(x => IsFavoriteQueryMatched(x, normalizedQuery))
                          .OrderByDescending(x => x.AddedAt)
                          .ThenByDescending(x => x.UpdatedAt)
                          .ToList();

            totalCount = filtered.Count;
            return [.. filtered.Skip((int)(pageIndex * pageSize)).Take((int)pageSize)];
        }

        // 排序列没有唯一 tiebreaker：AddedAt/UpdatedAt 完全并列的行跨页边界时翻页顺序不保证稳定，
        //  若真出现跨页重复/丢行，把复合主键 (Label, Namespace, ProjectId) 追加为末位排序列即可
        totalCount = (int)select.Count();
        return select
              .OrderByDescending(x => x.AddedAt)
              .OrderByDescending(x => x.UpdatedAt)
              .Skip((int)(pageIndex * pageSize))
              .Take((int)pageSize)
              .ToList();
    }

    public static string? NormalizeNamespace(string? ns) => string.IsNullOrEmpty(ns) ? null : ns;

    public static IReadOnlyList<string> DeserializeFavoriteTags(string tags) =>
        JsonSerializer.Deserialize<IReadOnlyList<string>>(tags) ?? [];

    private static bool IsFavoriteQueryMatched(FavoriteProject favorite, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return PinyinSearchHelper.Matches(favorite.ProjectName, query)
            || PinyinSearchHelper.Matches(favorite.Author, query)
            || PinyinSearchHelper.Matches(favorite.Summary, query)
            || DeserializeFavoriteTags(favorite.Tags).Any(x => PinyinSearchHelper.Matches(x, query));
    }

    #endregion

    #region UpdateBlacklist

    public IReadOnlyList<UpdateBlacklist> GetUpdateBlacklist(string key) =>
        freeSql.Select<UpdateBlacklist>().Where(x => x.Key == key).ToList();

    public UpdateBlacklist? FindUpdateBlacklist(string key, string label, string? ns, string projectId) =>
        freeSql
           .Select<UpdateBlacklist>()
           .Where(x => x.Key == key
                   && x.Label == label
                   && x.Namespace == (ns ?? string.Empty)
                   && x.ProjectId == projectId)
           .First();

    public void SetUpdateBlacklist(string key, string label, string? ns, string projectId, string? versionId) =>
        freeSql
           .InsertOrUpdate<UpdateBlacklist>()
           .SetSource(new()
           {
               Key = key,
               Label = label,
               Namespace = ns ?? string.Empty,
               ProjectId = projectId,
               VersionId = versionId
           })
           .ExecuteAffrows();

    public int RemoveUpdateBlacklist(string key, string label, string? ns, string projectId) =>
        freeSql
           .Delete<UpdateBlacklist>()
           .Where(x => x.Key == key
                   && x.Label == label
                   && x.Namespace == (ns ?? string.Empty)
                   && x.ProjectId == projectId)
           .ExecuteAffrows();

    #endregion

    #region Recipes

    public IReadOnlyList<Recipe> GetRecipes() => freeSql.Select<Recipe>().OrderByDescending(x => x.UpdatedAt).ToList();

    public Recipe? GetRecipe(string id) => freeSql.Select<Recipe>().Where(x => x.Id == id).First();

    public IReadOnlyList<RecipeItem> GetRecipeItems(string recipeId) =>
        freeSql.Select<RecipeItem>().Where(x => x.RecipeId == recipeId).ToList();

    public int CountRecipeItems(string recipeId) =>
        (int)freeSql.Select<RecipeItem>().Where(x => x.RecipeId == recipeId).Count();

    public Recipe InsertRecipe(string name, string? description)
    {
        var now = DateTime.Now;
        var recipe = new Recipe
        {
            Id = Nanoid.Generate(Nanoid.Alphabets.Default, 12),
            Name = name,
            Description = description,
            CreatedAt = now,
            UpdatedAt = now
        };
        freeSql.Insert(recipe).ExecuteAffrows();
        return recipe;
    }

    public void UpdateRecipe(string id, string name, string? description) =>
        freeSql
           .Update<Recipe>()
           .Where(x => x.Id == id)
           .Set(x => x.Name, name)
           .Set(x => x.Description, description)
           .Set(x => x.UpdatedAt, DateTime.Now)
           .ExecuteAffrows();

    public void DeleteRecipe(string id) =>
        freeSql.Transaction(() =>
        {
            freeSql.Delete<RecipeItem>().Where(x => x.RecipeId == id).ExecuteAffrows();
            freeSql.Delete<Recipe>().Where(x => x.Id == id).ExecuteAffrows();
        });

    public void AddRecipeItem(string recipeId, ProjectIdentifier project, IReadOnlyList<string> tags, string? note)
    {
        freeSql
           .Insert(new RecipeItem
           {
               RecipeId = recipeId,
               Label = project.Repository,
               Namespace = project.Namespace ?? string.Empty,
               ProjectId = project.Identity,
               Tags = JsonSerializer.Serialize(tags),
               Note = note
           })
           .ExecuteAffrows();
        TouchRecipe(recipeId);
    }

    public void RemoveRecipeItem(string recipeId, ProjectIdentifier project)
    {
        var ns = project.Namespace ?? string.Empty;
        freeSql
           .Delete<RecipeItem>()
           .Where(x => x.RecipeId == recipeId
                    && x.Label == project.Repository
                    && x.Namespace == ns
                    && x.ProjectId == project.Identity)
           .ExecuteAffrows();
        TouchRecipe(recipeId);
    }

    public void UpdateRecipeItem(string recipeId, ProjectIdentifier project, IReadOnlyList<string> tags, string? note)
    {
        var ns = project.Namespace ?? string.Empty;
        freeSql
           .Update<RecipeItem>()
           .Where(x => x.RecipeId == recipeId
                    && x.Label == project.Repository
                    && x.Namespace == ns
                    && x.ProjectId == project.Identity)
           .Set(x => x.Tags, JsonSerializer.Serialize(tags))
           .Set(x => x.Note, note)
           .ExecuteAffrows();
        TouchRecipe(recipeId);
    }

    public void TouchRecipe(string id) =>
        freeSql.Update<Recipe>().Where(x => x.Id == id).Set(x => x.UpdatedAt, DateTime.Now).ExecuteAffrows();

    #endregion
}
