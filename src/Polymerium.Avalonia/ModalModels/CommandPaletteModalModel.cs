using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;

namespace Polymerium.Avalonia.ModalModels;

public partial class CommandPaletteModalModel(CommandPaletteService commandPaletteService) : ViewModelBase
{
    private IReadOnlyList<CommandPaletteItemModel> _allItems = [];
    private List<CommandPaletteItemModel> _flatItems = [];
    private int _selectedIndex = -1;

    public Action? DismissHandler { get; set; }

    public event Action<CommandPaletteItemModel>? SelectionChanged;

    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<CommandPaletteGroupModel> Groups { get; set; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    partial void OnQueryChanged(string value) => ApplyFilter();

    protected override async Task OnInitializeAsync(CancellationToken token)
    {
        if (DismissHandler is not null)
        {
            commandPaletteService.RegisterActive(DismissHandler);
        }

        _allItems = await commandPaletteService.CollectAsync(token);
        ApplyFilter();
        await base.OnInitializeAsync(token);
    }

    protected override Task OnDeinitializeAsync()
    {
        if (DismissHandler is not null)
        {
            commandPaletteService.UnregisterActive(DismissHandler);
        }

        return base.OnDeinitializeAsync();
    }

    public void MoveSelection(int delta)
    {
        if (_flatItems.Count == 0)
        {
            return;
        }

        var next = _selectedIndex < 0
                       ? 0
                       : (_selectedIndex + delta + _flatItems.Count) % _flatItems.Count;
        SetSelectedIndex(next);
    }

    [RelayCommand]
    private void ExecuteItem(CommandPaletteItemModel? item)
    {
        if (item is null)
        {
            return;
        }

        if (DismissHandler is { } dismiss)
        {
            commandPaletteService.UnregisterActive(dismiss);
            dismiss();
        }

        item.Execute();
    }

    [RelayCommand]
    private void ExecuteSelected()
    {
        if (_selectedIndex >= 0 && _selectedIndex < _flatItems.Count)
        {
            ExecuteItem(_flatItems[_selectedIndex]);
        }
    }

    [RelayCommand]
    private void ClearQuery() => Query = string.Empty;

    private void ApplyFilter()
    {
        foreach (var item in _flatItems)
        {
            item.IsSelected = false;
        }

        var groups = commandPaletteService.FilterAndGroup(_allItems, Query);
        var flat = new List<CommandPaletteItemModel>();
        foreach (var group in groups)
        {
            flat.AddRange(group.Items);
        }

        _flatItems = flat;
        Groups = groups;
        IsEmpty = flat.Count == 0;
        _selectedIndex = -1;

        if (flat.Count > 0)
        {
            SetSelectedIndex(0);
        }
    }

    private void SetSelectedIndex(int index)
    {
        if (_selectedIndex >= 0 && _selectedIndex < _flatItems.Count)
        {
            _flatItems[_selectedIndex].IsSelected = false;
        }

        _selectedIndex = index;
        var current = _flatItems[index];
        current.IsSelected = true;
        SelectionChanged?.Invoke(current);
    }
}
