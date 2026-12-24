using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using Polymerium.Avalonia.Facilities;

namespace Polymerium.Avalonia.Models;

public partial class InstanceSession(string key) : ModelBase
{
    public string Key { get; } = key;
    public Dictionary<Type, Type> Positions { get; } = [];

    [ObservableProperty]
    public partial bool IsStudioSidebarExpanded { get; set; } = true;

    [ObservableProperty]
    public partial StudioBuildModel? LastBuild { get; set; }

    [ObservableProperty]
    public partial bool IsExporting { get; set; }

    [ObservableProperty]
    public partial ModpackReleaseDraft? ReleaseDraft { get; set; }

    [ObservableProperty]
    public partial bool IsStudioLogOpen { get; set; }
}
