using System.Diagnostics;
using System.Net.Sockets;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// What GymWatch needs from Omega Ruby and Pokémon Y, through the RPC server of Azahar.
public static partial class AzaharShowdownSession
{
    private const int GymsPoll = 350;

    // With where the save and the party are.
    private sealed record Whereabouts(int Zone, float X, float Z, uint Trainer, byte Medals, int Played, uint Save, uint Party)
        : GymPlace(Zone, X, Z, Trainer, Medals, Played);

    // Both games keep them in the same order; Pokémon Y, 8 bytes before.
    private static uint MoneyOffset(Game game) => game.Hoenn ? 0x3428u : 0x3420u;
    // Changes with every frame of the game: whether it is paused.
    private static uint BeatOffset(Game game) => game.Hoenn ? 0xEC4u : 0xEBCu;

    // What the variant brings to the rules. Caps: the ones by badges, only if the game itself enforces them ("Tope de nivel").
    private sealed record GymVariant(string RomPath, AzaharEvolutions? Species, AzaharMoveReminder? Moves, bool Permadeath, int[]? Caps);

    private sealed class AzaharGymGame(GameLink socket, Game game, GymVariant variant, IGymScreen screen) : GymGame(variant.RomPath, screen)
    {
        public override int[]? Caps => variant.Caps;

        public override async Task<GymPlace?> WhereAsync(CancellationToken cancellation) => await ReadWhereabouts(socket, game, cancellation).ConfigureAwait(false);

        public override async Task<IReadOnlyList<PKHeX.Core.PK6>?> TeamAsync(GymPlace now, CancellationToken cancellation) =>
            await ReadParty(socket, ((Whereabouts)now).Party, cancellation).ConfigureAwait(false) is { } team ? [.. team.Select(record => new PKHeX.Core.PK6(record))] : null;

        public override async Task<bool> ChampionAsync(GymPlace now, CancellationToken cancellation) =>
            await ReadProgress(socket, game, ((Whereabouts)now).Save, cancellation).ConfigureAwait(false) is { HallCount: > 0 };

        public override Task<AzaharGymSave?> ReadAsync(GymPlace now, CancellationToken cancellation) => ReadGymSave(socket, game, variant, (Whereabouts)now, cancellation);

        public override Task<bool> WriteAsync(GymPlace now, AzaharGymSave before, AzaharGymSave after, CancellationToken cancellation) =>
            WriteGymSave(socket, game, variant, (Whereabouts)now, before, after, cancellation);

        // The caps are part of the game, not of the save.
        public override Task SetCapsAsync(AzaharGymRun run, GymPlace now, CancellationToken cancellation) => SetGymCaps(socket, game, variant, run, cancellation);

        public override string StillPaused => "El juego sigue en pausa. Reanúdalo desde Azahar, en el menú Emulación.";

        public override Task<bool> PauseAsync(CancellationToken cancellation) => SetRunning(socket, game, Screen, false, cancellation);

        // Azahar only listens to its key once it is in front again.
        public override async Task<bool> ResumeAsync(bool paused)
        {
            await Screen.CloseAsync().ConfigureAwait(false);
            return !paused || await SetRunning(socket, game, Screen, true, CancellationToken.None).ConfigureAwait(false);
        }
    }

    public static async Task WatchGymsAsync(int processId, string romPath, IGymScreen screen, IProgress<string> status,
                                            CancellationToken cancellation)
    {
        try
        {
            if (AzaharGymRun.Load(romPath) is not { } run) return;
            using var process = Process.GetProcessById(processId);
            // Closing Azahar also closes what was being asked. It is not disposed: the exit may come late.
            var closing = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            _ = process.WaitForExitAsync(cancellation).ContinueWith(_ => closing.Cancel(), TaskScheduler.Default);
            using var socket = new RpcLink();
            uint? target = null;
            GymWatch? watch = null;
            while (!process.HasExited)
            {
                await Task.Delay(GymsPoll, closing.Token).ConfigureAwait(false);
                if (!OwnsRpcPort(processId)) continue;
                try
                {
                    var active = await FindGameProcess(socket, closing.Token).ConfigureAwait(false);
                    if (active?.Id != target)
                    {
                        target = active?.Id;
                        watch = null;
                        if (active is not var (id, game)) continue;
                        await Request(socket, SelectProcessRequest, 1, id, closing.Token).ConfigureAwait(false);
                        var signature = await Request(socket, ReadMemoryRequest, game.RevisionAnchor,
                            (uint)game.RevisionSignature.Length, closing.Token).ConfigureAwait(false);
                        var transfer = await Request(socket, ReadMemoryRequest, game.TransferAddress, 4, closing.Token).ConfigureAwait(false);
                        if (signature is not { Length: > 0 } || transfer is not { Length: 4 })
                        {
                            target = null;
                            continue;
                        }
                        if (signature.AsSpan().SequenceEqual(game.RevisionSignature))
                        {
                            var variant = new GymVariant(romPath, AzaharEvolutions.Load(romPath), AzaharMoveReminder.Load(romPath),
                                ReadUInt32LittleEndian(transfer) == AzaharDeadItems.Signature,
                                run.Cards ? await ReadGymCaps(socket, game, romPath, closing.Token).ConfigureAwait(false) : null);
                            watch = new GymWatch(new AzaharGymGame(socket, game, variant, screen), run, screen, status);
                        }
                    }
                    if (watch is not null) await watch.LookAsync(closing.Token).ConfigureAwait(false);
                }
                catch (SocketException)
                {
                    // The game reboots or the emulator closes.
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (ArgumentException) { } // The emulator exited before the watcher attached.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Report($"El seguimiento de los gimnasios se detuvo. {error.Message}");
        }
    }

    private static async Task<byte[]?> ReadCapTable(GameLink socket, Game game, int[] caps, CancellationToken cancellation)
    {
        var routines = await Request(socket, ReadMemoryRequest, AzaharLeague.CapRoutinesOf(!game.Hoenn), (uint)AzaharLeague.CapSignature.Length, cancellation).ConfigureAwait(false);
        var table = await Request(socket, ReadMemoryRequest, AzaharLeague.CapTableOf(!game.Hoenn), 8, cancellation).ConfigureAwait(false);
        return routines is not null && routines.AsSpan().SequenceEqual(AzaharLeague.CapSignature) && table is { Length: 8 } &&
            AzaharGymRun.Plausible(table, caps) ? table : null;
    }

    private static async Task<int[]?> ReadGymCaps(GameLink socket, Game game, string romPath, CancellationToken cancellation)
    {
        var caps = AzaharLevelCaps.Load(romPath);
        return await ReadCapTable(socket, game, caps, cancellation).ConfigureAwait(false) is null ? null : caps;
    }

    // What the cards have done to the level caps, in the table the game looks at. The last one belongs to the League rules.
    private static async Task SetGymCaps(GameLink socket, Game game, GymVariant variant, AzaharGymRun run, CancellationToken cancellation)
    {
        if (variant.Caps is not { } caps || await ReadCapTable(socket, game, caps, cancellation).ConfigureAwait(false) is not { } table) return;
        for (int badges = 1; badges < 8; badges++)
            if (caps[badges] + run.CapChange(badges) is var wanted && table[badges] != wanted)
                await Write(socket, AzaharLeague.CapTableOf(!game.Hoenn) + (uint)badges, [(byte)wanted], cancellation).ConfigureAwait(false);
    }

    private static async Task<Whereabouts?> ReadWhereabouts(GameLink socket, Game game, CancellationToken cancellation)
    {
        var manager = await ReadPointer(socket, game.SaveManager, cancellation).ConfigureAwait(false);
        var wrapper = manager == 0 ? 0 : await ReadPointer(socket, manager + 0x1C, cancellation).ConfigureAwait(false);
        if (wrapper == 0 || await Request(socket, ReadMemoryRequest, wrapper, 0x5C, cancellation).ConfigureAwait(false) is not { Length: 0x5C } world)
            return null;
        uint save = ReadUInt32LittleEndian(world), party = ReadUInt32LittleEndian(world.AsSpan(0x14)), clock = ReadUInt32LittleEndian(world.AsSpan(0x18));
        if (!IsHeapAddress(save) || !IsHeapAddress(party) || !IsHeapAddress(clock)) return null;
        var trainer = await Request(socket, ReadMemoryRequest, save + (game.Hoenn ? TrainerOffset : KalosTrainerOffset), 4, cancellation).ConfigureAwait(false);
        var badges = await Request(socket, ReadMemoryRequest, save + game.BadgeOffset, 1, cancellation).ConfigureAwait(false);
        var played = await Request(socket, ReadMemoryRequest, clock + 4, 4, cancellation).ConfigureAwait(false);
        if (trainer is not { Length: 4 } || badges is not { Length: 1 } || played is not { Length: 4 }) return null;
        return new Whereabouts(ReadUInt16LittleEndian(world.AsSpan(0x42)), ReadSingleLittleEndian(world.AsSpan(0x50)), ReadSingleLittleEndian(world.AsSpan(0x58)),
            ReadUInt32LittleEndian(trainer), badges[0], (ReadUInt16LittleEndian(played) * 60 + played[2]) * 60 + played[3], save, party);
    }

    private static async Task<List<byte[]>?> ReadParty(GameLink socket, uint party, CancellationToken cancellation)
    {
        var header = await Request(socket, ReadMemoryRequest, party, 0x19, cancellation).ConfigureAwait(false);
        if (header is not { Length: 0x19 } || header[0x18] is < 1 or > 6) return null;
        return await ReadTeam(socket, header, cancellation).ConfigureAwait(false) is { } team ? [.. team] : null;
    }

    // Pauses or resumes the emulator and makes sure of it. The game's clock changes with every frame.
    private static async Task<bool> SetRunning(GameLink socket, Game game, IGymScreen screen, bool running, CancellationToken cancellation)
    {
        for (int tries = 0; tries < 3; tries++)
        {
            if (await IsRunning(socket, game, cancellation).ConfigureAwait(false) == running) return true;
            if (!screen.PressPause()) return false;
            // The key does both things: pressing it again before it has worked would undo it.
            for (var waited = Stopwatch.StartNew(); waited.Elapsed < TimeSpan.FromSeconds(2);)
            {
                await Task.Delay(100, cancellation).ConfigureAwait(false);
                if (await IsRunning(socket, game, cancellation).ConfigureAwait(false) == running) return true;
            }
        }
        return false;
    }

    private static async Task<bool?> IsRunning(GameLink socket, Game game, CancellationToken cancellation)
    {
        if (await ReadWhereabouts(socket, game, cancellation).ConfigureAwait(false) is not { } place) return null;
        byte[]? first = null;
        for (int look = 0; look < 6; look++)
        {
            var beat = await Request(socket, ReadMemoryRequest, place.Save + BeatOffset(game), 4, cancellation).ConfigureAwait(false);
            if (beat is not { Length: 4 }) return null;
            if (first is not null && !first.AsSpan().SequenceEqual(beat)) return true;
            first ??= beat;
            await Task.Delay(50, cancellation).ConfigureAwait(false);
        }
        return false;
    }

    private static async Task<AzaharGymSave?> ReadGymSave(GameLink socket, Game game, GymVariant variant, Whereabouts now, CancellationToken cancellation)
    {
        Task<byte[]?> Read(uint offset, int length) => Request(socket, ReadMemoryRequest, now.Save + offset, (uint)length, cancellation);
        if (await ReadParty(socket, now.Party, cancellation).ConfigureAwait(false) is not { } party) return null;
        var boxes = new byte[AzaharGymSave.BoxesLength];
        for (int box = 0; box < AzaharGymSave.BoxCount; box++)
        {
            var data = await Read(game.BoxesOffset + (uint)(box * AzaharDeadItems.BoxLength), AzaharDeadItems.BoxLength).ConfigureAwait(false);
            if (data is not { Length: AzaharDeadItems.BoxLength }) return null;
            data.CopyTo(boxes, box * AzaharDeadItems.BoxLength);
        }
        var layout = await Read(game.BoxNamesOffset, AzaharGymSave.LayoutLength).ConfigureAwait(false);
        var bag = await Read(AzaharDeadItems.BagOffset, AzaharDeadItems.BagLength).ConfigureAwait(false);
        var trainer = await Read(game.Hoenn ? TrainerOffset : KalosTrainerOffset, AzaharGymSave.TrainerLength).ConfigureAwait(false);
        var money = await Read(MoneyOffset(game), 4).ConfigureAwait(false);
        if (layout is not { Length: AzaharGymSave.LayoutLength } || bag is not { Length: AzaharDeadItems.BagLength } ||
            trainer is not { Length: AzaharGymSave.TrainerLength } || money is not { Length: 4 }) return null;
        return new AzaharGymSave
        {
            Kalos = !game.Hoenn, Party = party, Boxes = boxes, Layout = layout, Bag = bag, Trainer = trainer,
            Money = ReadUInt32LittleEndian(money), Permadeath = variant.Permadeath, Species = variant.Species, Moves = variant.Moves,
        };
    }

    // Writes what is different, unless the game changed something meanwhile, and reads it again to be sure.
    private static async Task<bool> WriteGymSave(GameLink socket, Game game, GymVariant variant, Whereabouts now, AzaharGymSave before, AzaharGymSave after,
        CancellationToken cancellation)
    {
        if (await ReadGymSave(socket, game, variant, now, cancellation).ConfigureAwait(false) is not { } current || !current.Same(before)) return false;
        for (int tries = 0; tries < 3; tries++)
        {
            // What comes in goes before what goes out: interrupted halfway, something is repeated rather than lost.
            foreach (var (offset, length) in AzaharGymSave.Changes(current.Boxes, after.Boxes, StoredSize))
                await Write(socket, now.Save + game.BoxesOffset + (uint)offset, after.Boxes.AsSpan(offset, length).ToArray(), cancellation).ConfigureAwait(false);
            foreach (var (offset, length) in AzaharGymSave.Changes(current.Layout, after.Layout, 2))
                await Write(socket, now.Save + game.BoxNamesOffset + (uint)offset, after.Layout.AsSpan(offset, length).ToArray(), cancellation).ConfigureAwait(false);
            foreach (var (offset, length) in AzaharGymSave.Changes(current.Bag, after.Bag, 4))
                await Write(socket, now.Save + AzaharDeadItems.BagOffset + (uint)offset, after.Bag.AsSpan(offset, length).ToArray(), cancellation).ConfigureAwait(false);
            if (current.Money != after.Money)
            {
                var money = new byte[4];
                WriteUInt32LittleEndian(money, after.Money);
                await Write(socket, now.Save + MoneyOffset(game), money, cancellation).ConfigureAwait(false);
            }
            await WriteParty(socket, now.Party, current.Party, after, cancellation).ConfigureAwait(false);
            if (await ReadGymSave(socket, game, variant, now, cancellation).ConfigureAwait(false) is not { } written) continue;
            if (written.Same(after)) return true;
            current = written;
        }
        return false;
    }

    // Each place of the team keeps its object: whoever moves is written over the one before, as the game's own removal
    // leaves it, with the places left over blank.
    private static async Task WriteParty(GameLink socket, uint party, List<byte[]> current, AzaharGymSave after, CancellationToken cancellation)
    {
        if (await Request(socket, ReadMemoryRequest, party, 0x1C, cancellation).ConfigureAwait(false) is not { Length: 0x1C } header) return;
        bool changed = false;
        for (int slot = 0; slot < Math.Max(current.Count, after.Party.Count); slot++)
        {
            var record = slot < after.Party.Count ? after.Party[slot] : AzaharGymSave.Blank;
            if (slot < current.Count && record.AsSpan().SequenceEqual(current[slot])) continue;
            var pokemon = ReadUInt32LittleEndian(header.AsSpan(slot * 4));
            if (!IsHeapAddress(pokemon)) return;
            var stored = await ReadPointer(socket, pokemon + 4, cancellation).ConfigureAwait(false);
            var stats = await ReadPointer(socket, pokemon + 0xC, cancellation).ConfigureAwait(false);
            var tail = stats == 0 ? 0 : await ReadPointer(socket, stats + 4, cancellation).ConfigureAwait(false);
            if (stored == 0 || tail == 0) return;
            await Write(socket, stored, record[..StoredSize], cancellation).ConfigureAwait(false);
            await Write(socket, tail, record[StoredSize..], cancellation).ConfigureAwait(false);
            changed = true;
        }
        if (!changed) return;
        // How many there are and which is the first that can fight.
        await Write(socket, party + 0x18, [(byte)after.Party.Count, (byte)after.FirstFighter], cancellation).ConfigureAwait(false);
    }
}
