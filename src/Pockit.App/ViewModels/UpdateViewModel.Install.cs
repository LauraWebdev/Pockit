using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Pockit.Core.Net;

namespace Pockit.App.ViewModels;

/// <summary>Downloads and installs the update</summary>
public sealed partial class UpdateViewModel
{
    private CancellationTokenSource? _downloadCancel;
    private string? _downloadedFile;
    private Func<string, string, string, Task<bool>>? _confirm;
    private Func<Task<bool>>? _canClose;

    public void Attach(Func<string, string, string, Task<bool>> confirm, Func<Task<bool>>? canClose = null)
    {
        _confirm = confirm;
        _canClose = canClose;
    }

    public void SetCardBusy(object writer, bool isBusy)
    {
        if (isBusy ? _writers.Add(writer) : _writers.Remove(writer))
        {
            OnPropertyChanged(nameof(IsCardBusy));
            OnPropertyChanged(nameof(Description));
            NotifyInstallCommands();
        }
    }

    partial void OnStateChanged(UpdateState value) => NotifyInstallCommands();

    private void NotifyInstallCommands()
    {
        UpdateCommand.NotifyCanExecuteChanged();
        UpdateAndRestartCommand.NotifyCanExecuteChanged();
        RestartCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(ShowUpdate))]
    private Task UpdateAsync() => DownloadAsync(UpdateAsync);

    [RelayCommand(CanExecute = nameof(CanUpdateAndRestart))]
    private async Task UpdateAndRestartAsync()
    {
        if (!CanInstall)
        {
            if (_confirm is not null && await _confirm(Title, $"{ManualText}.", "Open download page"))
            {
                await OpenDownloadPageAsync();
            }

            return;
        }

        var window = _confirm;
        if (State == UpdateState.Available)
        {
            await DownloadAsync(UpdateAndRestartAsync);
        }

        if (window == _confirm && RestartCommand.CanExecute(null))
        {
            await RestartAsync();
        }
    }

    private bool CanUpdateAndRestart() => ShowStartUpdate && !IsCardBusy;

    private async Task DownloadAsync(Func<Task> retry)
    {
        if (!ShowUpdate)
        {
            return;
        }

        IsErrorOpen = false;
        Download.Reset();
        State = UpdateState.Downloading;
        using var cancel = new CancellationTokenSource();
        _downloadCancel = cancel;
        try
        {
            var progress = new Progress<DownloadProgress>(p =>
            {
                if (_downloadCancel == cancel)
                {
                    Download.Report(p);
                }
            });
            _downloadedFile = await _services.Updater.DownloadAsync(Update!, progress, cancel.Token);
            State = UpdateState.Ready;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
        }
        catch (ChecksumMismatchException)
        {
            ShowError("The update is damaged", "Its checksum doesn't match the one on GitHub.", retry);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            ShowError("Can't download the update", "Check your internet connection and try again.", retry);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("Can't save the update", "Check that this computer has enough free space and try again.", retry);
        }
        finally
        {
            _downloadCancel = null;
            if (State == UpdateState.Downloading)
            {
                State = UpdateState.Available;
            }
        }
    }

    [RelayCommand]
    private void CancelDownload() => _downloadCancel?.Cancel();

    [RelayCommand(CanExecute = nameof(CanRestart))]
    private async Task RestartAsync()
    {
        if (_canClose is not null && !await _canClose() || !CanRestart())
        {
            return;
        }

        IsErrorOpen = false;
        State = UpdateState.Installing;
        try
        {
            var start = await Task.Run(() => _services.Updater.Install(_downloadedFile!));
            _services.Restart(start);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception)
        {
            Trace.TraceWarning($"Couldn't install {_downloadedFile}: {e.Message}");
            State = UpdateState.Ready;
            if (e is UnauthorizedAccessException)
            {
                ShowError("Can't replace Pockit in this folder", "Pockit has no permission to write here. Move it to another folder, or download the new version yourself.", RestartAsync);
            }
            else
            {
                ShowError("Can't install the update", "Try again, or download the new version yourself.", RestartAsync);
            }
        }
    }

    private bool CanRestart() => ShowRestart && !IsCardBusy;
}
