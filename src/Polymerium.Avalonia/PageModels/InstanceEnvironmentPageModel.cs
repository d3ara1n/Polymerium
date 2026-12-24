using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;

namespace Polymerium.Avalonia.PageModels;

public abstract class InstanceEnvironmentPageModel : ViewModelBase
{
    public sealed record Parameter(InstanceBasicModel Basic, InstanceSession Session, Type? Subpage);

    public InstanceSession Session { get; }

    protected InstanceEnvironmentPageModel(
        IViewContext<Parameter> context,
        WidgetHostService widgetHost,
        InstanceSubpageEntryModel[] pages,
        params Type[] widgetTypes)
    {
        var parameter = context.GetRequiredParameter();
        Session = parameter.Session;
        Context = new(parameter.Basic, widgetHost.CreateWidgets(parameter.Basic.Key, widgetTypes), Session);
        Pages = pages;
        var initial = parameter.Subpage ?? Session.Positions.GetValueOrDefault(GetType());
        InitialPage = pages.FirstOrDefault(x => x.Page == initial) ?? pages[0];
    }

    public InstancePageModelBase.InstanceContextParameter Context { get; }
    public InstanceSubpageEntryModel[] Pages { get; }
    public InstanceSubpageEntryModel InitialPage { get; }

    public void Remember(InstanceSubpageEntryModel entry) => Session.Positions[GetType()] = entry.Page;

    protected override async Task OnInitializeAsync(CancellationToken token)
    {
        foreach (var widget in Context.Widgets)
        {
            await widget.InitializeAsync();
        }
    }

    protected override async Task OnDeinitializeAsync()
    {
        foreach (var widget in Context.Widgets)
        {
            await widget.DeinitializeAsync();
        }
    }
}
