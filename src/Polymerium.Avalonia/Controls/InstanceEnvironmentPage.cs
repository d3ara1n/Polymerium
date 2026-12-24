using System;
using System.Linq;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using CommunityToolkit.Mvvm.Input;
using Huskui.Avalonia.Controls;
using Huskui.Avalonia.Mvvm.Activation;
using Huskui.Avalonia.Mvvm.Mixins;
using Microsoft.Extensions.DependencyInjection;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.PageModels;

namespace Polymerium.Avalonia.Controls;

public abstract class InstanceEnvironmentPage : Subpage
{
    private SelectingItemsControl _selector = null!;
    private Frame _frame = null!;

    public ICommand NavigateCommand { get; private set; } = null!;

    protected void InitializeNavigation(SelectingItemsControl selector, Frame frame)
    {
        if (Design.IsDesignMode)
        {
            return;
        }

        _selector = selector;
        _frame = frame;
        FrameActivationMixin.Install(frame, Program.Services!.GetRequiredService<IViewActivator>());
        NavigateCommand = new RelayCommand<Type>(type => NavigateTo(type));

        DataContextChanged += (_, _) =>
        {
            _selector.SelectionChanged -= OnSelectionChanged;
            if (DataContext is InstanceEnvironmentPageModel model)
            {
                _selector.ItemsSource = model.Pages;
                NavigateTo(model.InitialPage.Page);
            }
        };
    }

    protected void NavigateTo(Type? type, InstancePageModelBase.InstanceContextParameter? parameter = null)
    {
        if (DataContext is not InstanceEnvironmentPageModel model
            || model.Pages.FirstOrDefault(x => x.Page == type) is not { } entry)
        {
            return;
        }

        _selector.SelectionChanged -= OnSelectionChanged;
        _selector.SelectedItem = entry;
        _selector.SelectionChanged += OnSelectionChanged;
        Navigate(model, entry, parameter ?? model.Context);
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.Source, _selector) && _selector.SelectedItem is InstanceSubpageEntryModel entry
            && DataContext is InstanceEnvironmentPageModel model)
        {
            Navigate(model, entry, model.Context);
        }
    }

    private void Navigate(InstanceEnvironmentPageModel model, InstanceSubpageEntryModel entry,
                          InstancePageModelBase.InstanceContextParameter parameter)
    {
        model.Remember(entry);
        _frame.Navigate(entry.Page, parameter);
        _frame.ClearHistory();
    }
}
