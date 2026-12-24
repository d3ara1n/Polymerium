using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Huskui.Avalonia.Controls;
using Huskui.Avalonia.Mvvm.Activation;
using Huskui.Avalonia.Mvvm.Mixins;
using Microsoft.Extensions.DependencyInjection;
using Polymerium.Avalonia.Controls;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.PageModels;

namespace Polymerium.Avalonia.Pages;

public partial class InstanceShellPage : ScopedPage
{
    public InstanceShellPage()
    {
        InitializeComponent();
        if (!Design.IsDesignMode)
        {
            FrameActivationMixin.Install(Workspace, Program.Services!.GetRequiredService<IViewActivator>());
        }

        DataContextChanged += (_, _) =>
        {
            if (DataContext is InstanceShellPageModel model)
            {
                Environments.SelectionChanged -= OnEnvironmentChanged;
                Environments.ItemsSource = model.Environments;
                Environments.SelectedItem = model.Environments.Single(x => x.Page == model.Initial.Environment);
                Environments.SelectionChanged += OnEnvironmentChanged;
                OpenEnvironment(model, model.Initial.Environment, model.Initial.Subpage);
            }
        };
    }

    private void OnEnvironmentChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.Source, Environments) && Environments.SelectedItem is InstanceSubpageEntryModel entry
            && DataContext is InstanceShellPageModel model)
        {
            OpenEnvironment(model, entry.Page, null);
        }
    }

    private void OpenEnvironment(InstanceShellPageModel model, Type environment, Type? subpage)
    {
        Workspace.Navigate(environment, new InstanceEnvironmentPageModel.Parameter(model.Basic, model.Session, subpage));
        Workspace.ClearHistory();
    }

    private void DropContainer_OnDragOver(object? sender, DropContainer.DragOverEventArgs e)
    {
        if (e.Data.Contains(DataFormat.File))
        {
            var path = e.Data.TryGetFile()?.TryGetLocalPath();
            if (path != null && File.Exists(path))
            {
                e.IsValid = true;
            }
        }
    }

    private async void DropContainer_OnDrop(object? sender, DropContainer.DropEventArgs e)
    {
        if (e.Data.Contains(DataFormat.File))
        {
            var path = e.Data.TryGetFile()?.TryGetLocalPath();
            if (path != null && File.Exists(path) && DataContext is InstanceShellPageModel viewModel)
            {
                await viewModel.ImportFromFileAsync(path);
            }
        }
    }
}
