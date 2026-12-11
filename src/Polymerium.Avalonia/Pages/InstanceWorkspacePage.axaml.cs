using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Huskui.Avalonia.Controls;
using Polymerium.Avalonia.Controls;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.PageModels;

namespace Polymerium.Avalonia.Pages;

public partial class InstanceWorkspacePage : Subpage
{
    private bool _isShiftHeld;

    public InstanceWorkspacePage()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnTunnelPointerPressed, RoutingStrategies.Tunnel, true);
    }

    private void OnTunnelPointerPressed(object? sender, PointerPressedEventArgs e) =>
        _isShiftHeld = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

    private static bool IsClickInsideCheckBox(object? source, Control stopAt)
    {
        for (var current = source as Visual;
             current is not null && !ReferenceEquals(current, stopAt);
             current = current.GetVisualParent())
        {
            if (current is CheckBox)
            {
                return true;
            }
        }

        return false;
    }

    private void FolderRow_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
         && sender is Control { DataContext: WorkspaceChangeListItem.FolderGroup folder } control
         && !IsClickInsideCheckBox(e.Source, control)
         && DataContext is InstanceWorkspacePageModel vm)
        {
            vm.ToggleFolderExpandCommand.Execute(folder);
        }
    }

    private void FolderCheckBox_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: WorkspaceChangeListItem.FolderGroup folder }
         && DataContext is InstanceWorkspacePageModel vm)
        {
            vm.ToggleFolderCheckCommand.Execute(folder);
        }
    }

    private void ChangeRow_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: WorkspaceChangeModel change } control
         && !IsClickInsideCheckBox(e.Source, control)
         && DataContext is InstanceWorkspacePageModel vm)
        {
            vm.SelectedChange = change;
        }
    }

    private void ChangeCheckBox_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: WorkspaceChangeModel change }
         && DataContext is InstanceWorkspacePageModel vm)
        {
            vm.ToggleChangeCheck(change, _isShiftHeld);
        }
    }

    private void UntrackedRow_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: WorkspaceUntrackedModel model } control
         && !IsClickInsideCheckBox(e.Source, control)
         && DataContext is InstanceWorkspacePageModel vm)
        {
            vm.SelectedUntracked = model;
        }
    }

    private void UntrackedCheckBox_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: WorkspaceUntrackedModel model }
         && DataContext is InstanceWorkspacePageModel vm)
        {
            vm.ToggleUntrackedCheck(model, _isShiftHeld);
        }
    }

    private void LayerEntry_OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ImportBrowserEntryModel { IsDirectory: true } entry }
         && DataContext is InstanceWorkspacePageModel vm
         && vm.EnterLayerDirectoryCommand.CanExecute(entry))
        {
            vm.EnterLayerDirectoryCommand.Execute(entry);
        }
    }

    private void LayerDropContainer_OnDragOver(object? sender, DropContainer.DragOverEventArgs e)
    {
        if (DataContext is not InstanceWorkspacePageModel { CanModifyCurrentLayer: true })
        {
            return;
        }

        if (e.Data.Contains(DataFormat.File))
        {
            e.IsValid = true;
            e.Handled = true;
        }
    }

    private async void LayerDropContainer_OnDrop(object? sender, DropContainer.DropEventArgs e)
    {
        if (DataContext is not InstanceWorkspacePageModel { CanModifyCurrentLayer: true } vm)
        {
            return;
        }

        if (!e.Data.Contains(DataFormat.File))
        {
            return;
        }

        var items = e.Data.TryGetFiles();
        var paths = new List<string>();
        if (items is not null)
        {
            foreach (var item in items)
            {
                var localPath = item.TryGetLocalPath();
                if (!string.IsNullOrEmpty(localPath) && (File.Exists(localPath) || Directory.Exists(localPath)))
                {
                    paths.Add(localPath);
                }
            }
        }
        else if (e.Data.TryGetFile()?.TryGetLocalPath() is { } singlePath
              && (File.Exists(singlePath) || Directory.Exists(singlePath)))
        {
            paths.Add(singlePath);
        }

        if (paths.Count > 0)
        {
            e.Handled = true;
            await vm.ImportExternalPathsAsync(paths.Distinct().ToList());
        }
    }
}
