using Pockit.App.ViewModels;
using Pockit.Core.Updates;

namespace Pockit.App.Tests;

public sealed class UpdateInstallTests : IDisposable
{
    private readonly UpdateTestEnvironment _env = new();
    private int _dialogs;

    public UpdateInstallTests() => Vm.Attach(ConfirmAsync);

    private UpdateViewModel Vm => _env.Updates;

    public void Dispose() => _env.Dispose();

    private Task<bool> ConfirmAsync(string title, string message, string action)
    {
        _dialogs++;
        return Task.FromResult(true);
    }

    [Fact]
    public async Task Update_WaitsForTheRestart()
    {
        await Vm.CheckInBackgroundAsync();

        await Vm.UpdateCommand.ExecuteAsync(null);

        Assert.True(Vm.ShowRestart);
        Assert.Empty(_env.Restarts);
        Assert.Equal("old app", File.ReadAllText(_env.AppPath));

        await Vm.RestartCommand.ExecuteAsync(null);

        Assert.Equal(_env.AppPath, Assert.Single(_env.Restarts).FileName);
        Assert.Equal("new app", File.ReadAllText(_env.AppPath));
    }

    [Fact]
    public async Task UpdateAndRestart_DoesBoth()
    {
        await Vm.CheckInBackgroundAsync();

        await Vm.UpdateAndRestartCommand.ExecuteAsync(null);

        Assert.Single(_env.Restarts);
        Assert.Equal(0, _dialogs);
    }

    [Fact]
    public async Task OpeningACardDuringTheDownload_KeepsPockitOpen()
    {
        await Vm.CheckInBackgroundAsync();
        _env.Downloading = () => Vm.Attach((_, _, _) => Task.FromResult(false));

        await Vm.UpdateAndRestartCommand.ExecuteAsync(null);

        Assert.Empty(_env.Restarts);
        Assert.True(Vm.ShowRestart);
    }

    [Fact]
    public async Task Restart_WaitsForTheCard()
    {
        await Vm.CheckInBackgroundAsync();
        await Vm.UpdateCommand.ExecuteAsync(null);

        Vm.SetCardBusy(this, true);
        Assert.False(Vm.RestartCommand.CanExecute(null));

        Vm.SetCardBusy(this, false);
        Assert.True(Vm.RestartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Restart_AsksAboutUnsavedChanges()
    {
        await Vm.CheckInBackgroundAsync();
        await Vm.UpdateCommand.ExecuteAsync(null);
        Vm.Attach((_, _, _) => Task.FromResult(false), () => Task.FromResult(false));

        await Vm.RestartCommand.ExecuteAsync(null);

        Assert.Empty(_env.Restarts);
        Assert.True(Vm.ShowRestart);
    }

    [Fact]
    public async Task Cancel_OffersTheUpdateAgain()
    {
        await Vm.CheckInBackgroundAsync();
        _env.Downloading = () => Vm.CancelDownloadCommand.Execute(null);

        await Vm.UpdateCommand.ExecuteAsync(null);

        Assert.True(Vm.ShowUpdate);
        Assert.False(Vm.IsErrorOpen);
    }

    [Fact]
    public async Task DamagedDownload_CanBeTriedAgain()
    {
        await Vm.CheckInBackgroundAsync();
        _env.IsDamaged = true;
        await Vm.UpdateCommand.ExecuteAsync(null);
        Assert.Equal("The update is damaged", Vm.ErrorTitle);
        Assert.True(Vm.ShowUpdate);

        _env.IsDamaged = false;
        await Vm.RetryCommand.ExecuteAsync(null);

        Assert.True(Vm.ShowRestart);
        Assert.False(Vm.IsErrorOpen);
    }

    [Fact]
    public async Task LockedFolder_KeepsTheDownload()
    {
        await Vm.CheckInBackgroundAsync();
        await Vm.UpdateCommand.ExecuteAsync(null);
        Directory.CreateDirectory(_env.AppPath + ".new");

        await Vm.RestartCommand.ExecuteAsync(null);

        Assert.True(Vm.IsErrorOpen);
        Assert.True(Vm.ShowRestart);
        Assert.Empty(_env.Restarts);
        Assert.Equal("old app", File.ReadAllText(_env.AppPath));
    }

    [Fact]
    public async Task Flatpak_AsksInADialog()
    {
        using var env = new UpdateTestEnvironment(PackageKind.Flatpak);
        env.Updates.Attach(ConfirmAsync);
        await env.Updates.CheckInBackgroundAsync();

        await env.Updates.UpdateAndRestartCommand.ExecuteAsync(null);

        Assert.Equal(1, _dialogs);
        Assert.Equal(["https://github.com/LauraWebdev/Pockit/releases/tag/v1.1.0"], env.Opened);
        Assert.Empty(env.Restarts);
    }
}
