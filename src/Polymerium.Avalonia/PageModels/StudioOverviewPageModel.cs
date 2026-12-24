using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Widgets;
using TridentCore.Abstractions.FileModels;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.PageModels;

public partial class StudioOverviewPageModel : InstancePageModelBase
{
    public StudioOverviewPageModel(
        IViewContext<InstancePageModelBase.InstanceContextParameter> context,
        InstanceStateAggregator aggregator,
        InstanceManager instanceManager,
        ProfileManager profileManager) : base(context, aggregator, instanceManager, profileManager)
    {
        Overview = Widgets.OfType<DevelopmentOverviewWidget>().Single();
        Toolbox = Widgets.OfType<DeveloperToolboxWidget>().Single();
    }

    public DevelopmentOverviewWidget Overview { get; }

    public DeveloperToolboxWidget Toolbox { get; }

    [ObservableProperty]
    public partial int PackageCount { get; set; }

    protected override void OnModelUpdated(string key, Profile profile)
    {
        base.OnModelUpdated(key, profile);
        PackageCount = profile.Setup.Packages.Count;
    }
}
