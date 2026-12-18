using CommunityToolkit.Mvvm.ComponentModel;
using LandAdmin.Client;

namespace LandAdmin.Mobile.ViewModels;

public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    public bool IsNotBusy => !IsBusy;
    public bool HasError => !string.IsNullOrEmpty(Error);

    /// <summary>Runs an API call with the busy flag set, turning failures into a message on screen.</summary>
    protected async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        Error = null;
        try
        {
            await action();
        }
        catch (ApiException e)
        {
            Error = e.Message;
        }
        catch (HttpRequestException)
        {
            Error = "No connection to the land administration service. Check your internet and try again.";
        }
        catch (TaskCanceledException)
        {
            Error = "The service took too long to answer. Try again.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
