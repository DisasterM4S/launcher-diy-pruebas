using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Between the session that follows the game and GymWindow: pauses Azahar (melonDS stops whole, MelonGame), shows the window over it and gives it back the keyboard and the controller.
internal sealed class GymScreen(int processId, string executable, bool hisui = false) : IGymScreen
{
    private readonly Dispatcher screen = Application.Current.Dispatcher;
    private GymWindow? window;
    private IntPtr game;

    // The key of Azahar's own shortcut. It only listens to it while it is the window in front.
    public bool PressPause()
    {
        var front = GetForegroundWindow();
        if (PauseKey() is not { } key || GetWindowThreadProcessId(front, out var owner) == 0 || owner != processId) return false;
        game = front;
        var scan = MapVirtualKey(key, 0) << 16;
        return PostMessage(front, 0x100, key, (nint)(1 | scan)) && PostMessage(front, 0x101, key, unchecked((nint)(int)(1 | scan | 0xC0000000)));
    }

    private uint? PauseKey()
    {
        string? name;
        try { name = AzaharConfig.Value(new AzaharConfig(executable).ReadLines(), @"Shortcuts\Main%20Window\Continue\Pause%20Emulation\KeySeq"); }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { name = null; }
        return KeyCode(name ?? "F4");
    }

    // Null for a shortcut of several keys, or none.
    internal static uint? KeyCode(string name) => name switch
    {
        ['F', .. var number] when int.TryParse(number, out var f) && f is >= 1 and <= 24 => (uint)(0x6F + f),
        [>= 'A' and <= 'Z' or >= '0' and <= '9'] => name[0],
        "Pause" => 0x13,
        _ => null,
    };

    private async Task<T> Ask<T>(Func<GymWindow, Task<T>> what, CancellationToken cancellation) => await await screen.InvokeAsync(async () =>
    {
        if (game == IntPtr.Zero && Process.GetProcessById(processId) is { } emulator) game = emulator.MainWindowHandle;
        window ??= new GymWindow(hisui);
        window.ShowOver(game);
        return await what(window).WaitAsync(cancellation);
    });

    public Task<bool> OfferAsync(AzaharGymRun.Offer offer, CancellationToken cancellation) => Ask(one => one.Offer(offer), cancellation);

    public Task SpinAsync(AzaharGymRun.Spin spin, CancellationToken cancellation) => Ask(async one =>
    {
        await one.Spin(spin);
        return true;
    }, cancellation);

    public Task<int?> DealAsync(AzaharGymRun.Hand hand, CancellationToken cancellation) => Ask(one => one.Deal(hand), cancellation);

    public Task<AzaharGymRun.Talent?> AbilityAsync(AzaharGymRun.Talents talents, CancellationToken cancellation) => Ask(one => one.PickAbility(talents), cancellation);

    public Task<string?> AskAsync(AzaharGymRun.Question question, CancellationToken cancellation) => Ask(one => one.Choose(question), cancellation);

    public Task<IReadOnlyList<AzaharGymRun.Choice>> RotateAsync(AzaharGymRun.Plan plan, CancellationToken cancellation) => Ask(one => one.Rotate(plan), cancellation);

    public Task SentBackAsync(IReadOnlyList<AzaharGymRun.Rest> gone, CancellationToken cancellation) => Ask(async one =>
    {
        await one.SentBack(gone);
        return true;
    }, cancellation);

    public Task TellAsync(string title, string words, IReadOnlyList<int> species, CancellationToken cancellation) => Ask(async one =>
    {
        await one.Tell(title, words, species);
        return true;
    }, cancellation);

    public void Notice(string title, string words) => screen.BeginInvoke(() => SaveReminderWindow.ShowNotice(title, words));

    public Task CoverAsync() => Ask(_ => Task.FromResult(true), CancellationToken.None);

    public async Task CloseAsync(Action? resume = null) => await await screen.InvokeAsync(async () =>
    {
        if (window is not { } old)
        {
            resume?.Invoke();
            return;
        }
        window = null;
        await OverGame.Released();
        resume?.Invoke();
        await OverGame.Give(game, old.Leave);
        await Task.Delay(120);
    });

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr window, uint message, nuint first, nint second);

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint code, uint kind);
}
