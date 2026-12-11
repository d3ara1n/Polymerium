using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Utilities;

namespace Polymerium.Avalonia.ModalModels;

public partial class WorkspaceDiffModalModel(IViewContext<WorkspaceChangeModel> context) : ViewModelBase
{
    #region Direct

    public WorkspaceChangeModel Model { get; } = context.GetRequiredParameter();

    #endregion

    #region Reactive

    [ObservableProperty]
    public partial WorkspacePreviewResult? Preview { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    #endregion

    #region Overrides

    protected override async Task OnInitializeAsync(CancellationToken token) =>
        await LoadPreviewAsync(false, token);

    protected override Task OnDeinitializeAsync()
    {
        Preview?.Dispose();
        Preview = null;
        return Task.CompletedTask;
    }

    #endregion

    #region Commands

    [RelayCommand]
    private Task ForceLoadAsync() => LoadPreviewAsync(true, CancellationToken.None);

    #endregion

    private async Task LoadPreviewAsync(bool forceLargeText, CancellationToken token)
    {
        IsLoading = true;
        try
        {
            var result = await WorkspacePreviewHelper.LoadDiffAsync(Model.LivePath, Model.ImportPath, forceLargeText, token);
            Preview?.Dispose();
            Preview = result;
        }
        finally
        {
            IsLoading = false;
        }
    }
}
