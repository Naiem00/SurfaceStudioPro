using System.Windows.Input;
using SurfaceStudioPro.Core.Localization;

namespace SurfaceStudioPro.App.Services;

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _exec;
    private readonly Func<object?, bool>? _can;

    public RelayCommand(Action<object?> exec, Func<object?, bool>? can = null) { _exec = exec; _can = can; }
    public RelayCommand(Action exec, Func<bool>? can = null)
        : this(_ => exec(), can == null ? null : _ => can()) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
    public bool CanExecute(object? parameter) => _can?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _exec(parameter);
}

/// <summary>Async command that disables itself while running and reports failures instead of crashing.</summary>
public sealed class AsyncCommand : ICommand
{
    private readonly Func<object?, Task> _exec;
    private readonly Func<object?, bool>? _can;
    private bool _running;

    public AsyncCommand(Func<object?, Task> exec, Func<object?, bool>? can = null) { _exec = exec; _can = can; }
    public AsyncCommand(Func<Task> exec, Func<bool>? can = null)
        : this(_ => exec(), can == null ? null : _ => can()) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
    public bool CanExecute(object? parameter) => !_running && (_can?.Invoke(parameter) ?? true);

    public async void Execute(object? parameter)
    {
        _running = true; CommandManager.InvalidateRequerySuggested();
        try { await _exec(parameter); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Dialogs.Error(Loc.F("err_generic", ex.Message)); }
        finally { _running = false; CommandManager.InvalidateRequerySuggested(); }
    }
}
