using CommunityToolkit.Mvvm.ComponentModel;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;
using TridentCore.Core.Igniters;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.DialogModels;

public partial class StudioRunDialogModel : ViewModelBase
{
    public StudioRunDialogModel(
        IViewContext<string> context,
        ProfileManager profileManager,
        ConfigurationService configurationService)
    {
        var profile = profileManager.GetImmutable(context.GetRequiredParameter());
        var options = InstanceService.CreateLaunchOptions(profile, configurationService.Value, null, LaunchMode.Managed);
        InstanceName = profile.Name;
        MaxMemory = options.MaxMemory.ToString();
        JavaArguments = options.AdditionalArguments;
        QuickConnect = options.QuickConnectAddress;
    }

    public string InstanceName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Result))]
    public partial string? MaxMemory { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Result))]
    public partial string? JavaArguments { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Result))]
    public partial string? QuickConnect { get; set; }

    public StudioRunOptions? Result => uint.TryParse(MaxMemory, out var memory) && memory > 0
        ? new(memory, JavaArguments ?? string.Empty, string.IsNullOrWhiteSpace(QuickConnect) ? null : QuickConnect.Trim())
        : null;
}
