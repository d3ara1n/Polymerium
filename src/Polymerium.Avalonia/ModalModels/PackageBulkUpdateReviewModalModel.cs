using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DynamicData;
using DynamicData.Binding;
using Huskui.Avalonia.Models;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions.Utilities;
using TridentCore.Core.Services;
using GrowlLevel = Huskui.Avalonia.Models.GrowlLevel;

namespace Polymerium.Avalonia.ModalModels;

public partial class PackageBulkUpdateReviewModalModel(
    IViewContext<PackageBulkUpdateReviewModalModel.Parameter> context,
    DataService dataService,
    PersistenceService persistenceService,
    InstanceManager instanceManager,
    NotificationService notificationService) : ViewModelBase
{
    private readonly Parameter _parameter = context.GetRequiredParameter();

    #region Nested type: Parameter

    public sealed record Parameter(string Key, ObservableCollection<PackageBulkUpdateCandidateModel> Candidates);

    #endregion

    #region Direct

    public string Key => _parameter.Key;
    public ObservableCollection<PackageBulkUpdateCandidateModel> Candidates => _parameter.Candidates;

    internal Action? DismissHandler { get; set; }

    private IDisposable? _updateCountSubscription;

    #endregion

    #region Reactive

    [ObservableProperty]
    public partial PackageBulkUpdateCandidateModel? SelectedCandidate { get; set; }

    [ObservableProperty]
    public partial LazyObject? LazyChangelog { get; set; }

    [ObservableProperty]
    public partial int UpdateCount { get; set; }

    [ObservableProperty]
    public partial bool CreateSnapshot { get; set; } = true;

    partial void OnSelectedCandidateChanged(PackageBulkUpdateCandidateModel? value) => LazyChangelog = ConstructChangelog();

    partial void OnLazyChangelogChanged(LazyObject? oldValue, LazyObject? newValue) => oldValue?.Cancel();

    #endregion

    #region Overrides

    protected override Task OnInitializeAsync(CancellationToken token)
    {
        SelectedCandidate = Candidates.FirstOrDefault();
        _updateCountSubscription = Candidates
                                  .ToObservableChangeSet()
                                  .AutoRefresh(x => x.Decision)
                                  .Filter(x => x.Decision == PackageBulkUpdateDecision.Update)
                                  .QueryWhenChanged(query => query.Count)
                                  .Subscribe(count => UpdateCount = count);
        return Task.CompletedTask;
    }

    protected override Task OnDeinitializeAsync()
    {
        _updateCountSubscription?.Dispose();
        LazyChangelog?.Cancel();
        return Task.CompletedTask;
    }

    #endregion

    private LazyObject ConstructChangelog() =>
        new(async t =>
        {
            if (t.IsCancellationRequested)
            {
                return null;
            }

            var candidate = SelectedCandidate;
            if (candidate is null)
            {
                return null;
            }

            var package = candidate.Package;
            return await dataService.ReadChangelogAsync(new(package.Label,
                                                           package.Namespace,
                                                           package.ProjectId,
                                                           candidate.NewVersionId));
        });

    #region Commands

    [RelayCommand]
    private async Task ApplyAsync()
    {
        var language = LanguageManager.Instance;
        var decisions = Candidates.Select(x => (Candidate: x, x.Decision)).ToArray();
        var updates = decisions.Where(x => x.Decision == PackageBulkUpdateDecision.Update).Select(x => x.Candidate).ToArray();
        var changes = updates.Select(x => new InstanceManager.PackageVersionChange(x.Model.Entry, x.OldPref,
            PackageHelper.ToPref(x.Package.Label, x.Package.Namespace, x.Package.ProjectId, x.NewVersionId))).ToArray();
        (string Label, string Remark)? checkpoint = CreateSnapshot && changes.Length > 0
            ? (language.PackageBulkUpdateReviewModal_SnapshotName.Current(),
               string.Format(language.PackageBulkUpdateReviewModal_SnapshotRemark.Current(),
                   string.Join(Environment.NewLine, updates.Select(x =>
                       $"{x.Package.ProjectName}: {x.OldVersionName} → {x.NewVersionName}"))))
            : null;

        try
        {
            if (changes.Length > 0)
            {
                var activity = await instanceManager.UpdatePackagesAsync(Key, changes, checkpoint);
                if (activity.FailureReason is { } failure)
                {
                    notificationService.PopMessage(failure, language.PackageBulkUpdateReviewModal_ApplyFailedTitle.Current());
                    return;
                }
                if (!activity.Applied) return;

                foreach (var change in changes)
                {
                    persistenceService.AppendAction(new()
                    {
                        Key = Key,
                        Kind = PersistenceService.ActionKind.EditPackage,
                        Old = change.OldPref,
                        New = change.NewPref
                    });
                }
            }

            foreach (var (candidate, decision) in decisions)
            {
                if (decision is not (PackageBulkUpdateDecision.SkipVersion or PackageBulkUpdateDecision.Hold)) continue;
                var package = candidate.Package;
                persistenceService.SetUpdateBlacklist(Key, package.Label, package.Namespace, package.ProjectId,
                    decision == PackageBulkUpdateDecision.SkipVersion ? candidate.NewVersionId : null);
                candidate.Model.IsUpdateHeld = decision == PackageBulkUpdateDecision.Hold;
            }

            if (checkpoint is { } created)
            {
                notificationService.PopMessage(
                    string.Format(language.PackageBulkUpdateReviewModal_SnapshotCreatedMessage.Current(), created.Label),
                    language.PackageBulkUpdateReviewModal_SnapshotCreatedTitle.Current(), GrowlLevel.Success);
            }

            DismissHandler?.Invoke();
        }
        catch (Exception ex)
        {
            notificationService.PopMessage(ex, language.PackageBulkUpdateReviewModal_ApplyFailedTitle.Current());
        }
    }

    #endregion
}
