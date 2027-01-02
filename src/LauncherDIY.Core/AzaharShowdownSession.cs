using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

public static partial class AzaharShowdownSession
{
    private const int Port = 45987;
    private const ulong OmegaRubyTitle = 0x000400000011C400;
    private const ulong AlphaSapphireTitle = 0x000400000011C500;
    private const ulong PokemonXTitle = 0x0004000000055D00;
    private const ulong PokemonYTitle = 0x0004000000055E00;
    // Live trainer status: TID, then SID.
    private const uint TrainerOffset = 0x129A8;
    private const uint KalosTrainerOffset = 0x129B0;

    // What Launcher DIY reads in each game: the save manager, a code signature of the supported revision and the
    // live save blocks (badges, Hall of Fame, boxes and their names). Pokémon Y only gets the read-only features
    // (Showdown export, statistics, Mega Stones by gender and the Evolutions panel).
    // Permadeath variants carry their transfer routine at TransferAddress (AzaharDeadItems.Signature), and ResetFlag
    // is the game's own reset request, which the patch raises when the whole team faints.
    internal sealed record Game(ulong Title, uint SaveManager, uint RevisionAnchor, byte[] RevisionSignature,
                                uint BadgeOffset, uint HallOfFameOffset, uint BoxesOffset, uint BoxNamesOffset,
                                uint TransferAddress, uint ResetFlag)
    {
        // Omega Ruby and Alpha Sapphire, whose memory is the same.
        public bool Hoenn => Title is OmegaRubyTitle or AlphaSapphireTitle;
        // Box 8 (Muertos) and its name.
        public uint DeadBoxOffset => BoxesOffset + 7 * (uint)AzaharDeadItems.BoxLength;
        public uint DeadBoxNameOffset => BoxNamesOffset + (uint)(7 * BoxNameSize);
    }

    internal static readonly Game OmegaRuby = new(OmegaRubyTitle, 0x0062F7C4, 0x003E8B54,
        Convert.FromHexString("000050E30100A01328008D15015085E2080055E1DAFFFF3A"),
        0x342C, // Live trainer block + 0x0C. The serialized save uses 0x420C.
        0x17AA0, AzaharDeadItems.BoxOffset - 7 * (uint)AzaharDeadItems.BoxLength, 0x3554, 0x00579A00, 0x006310E1);

    // Alpha Sapphire: the same data at the same addresses. Only some of its original code sits 4 bytes earlier.
    internal static readonly Game AlphaSapphire = OmegaRuby with { Title = AlphaSapphireTitle, RevisionAnchor = 0x003E8B50 };

    // Live blocks of Pokémon Y (USA): each one follows its object's vtable pointer. Matched byte for byte against
    // the save file (status 0x4200, box names 0x4400, Hall of Fame 0x19400) and, for the boxes (0x22600), with a
    // Pokémon placed in box 1.
    internal static readonly Game PokemonY = new(PokemonYTitle, 0x005E9E90, 0x004AF4E0,
        Convert.FromHexString("0008A0E1A00FA0E11EFF2FE1040090E5010800E22008A0E1"),
        0x3424, 0x16F78, 0x1EF3C, 0x355C, 0x0013C760, 0x005EB581);

    // Pokémon X has the same code and data at the same addresses: only its title changes.
    internal static readonly Game PokemonX = PokemonY with { Title = PokemonXTitle };

    private static readonly Game[] Games = [OmegaRuby, AlphaSapphire, PokemonY, PokemonX];
    private const int HallEntrySize = 0x1B4;
    private const int HallEntryCount = 16;
    private const int StoredSize = 232;
    private const int HeaderSize = 16;
    private const uint RpcVersion = 2;
    private const uint ReadMemoryRequest = 1;
    private const uint ProcessListRequest = 3;
    private const uint SelectProcessRequest = 4;
    private const uint WriteMemoryRequest = 2;
    // Variants whose zone banner reads the capture map carry this word (and the BSS that holds the map).
    private const uint ZoneBannerSignatureAddress = 0x00579DF0;
    private const uint ZoneBannerSignature = 0x4E5A4231;
    // Rustboro in-game trade (first entry of the table in code memory) and its "already traded" flag.
    private const uint TradeEntry = 0x00586AE4;
    // Pokémon Y: the trade of the house in the northwest of Santalune (third entry) and its script's "already traded" event flag, 426 (zone 60).
    // The live event works start at save + 0x1314C (file offset 0x14A00) and the flags follow the 0x178 works.
    private const uint KalosTradeEntry = 0x005450C0;
    private const int KalosTradeFlag = 426;
    internal const uint KalosTradeFlagOffset = 0x1314C + 0x178 * 2 + KalosTradeFlag / 8;
    internal const byte KalosTradeFlagBit = 1 << KalosTradeFlag % 8;
    private static uint TradeEntryOf(Game game) => game.Hoenn ? TradeEntry : KalosTradeEntry;
    // From 0.3.92 the game itself counts the trades already made (PokemonYWonderTrade.c), in event flags nothing else uses,
    // and answers whether the trade is open: Launcher DIY only chooses what it gives.
    private const uint KalosTradeCounterRoutine = 0x35E108;
    private const uint KalosTradeCounterSignature = 0xE52DE004;
    internal const uint KalosTradeCounterOffset = 0x1314C + 0x178 * 2 + 3320 / 8;
    private const uint TradeFlagOffset = 0x13448;
    private const byte TradeFlagBit = 0x40;

    public static string ExportDirectory(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Showdown");

    public static async Task WatchAsync(int processId, string romPath, IProgress<string> status,
                                        CancellationToken cancellation, bool exportShowdown = true,
                                        bool nuzlockeAssist = false, bool nuzlockeDuplicates = false,
                                        bool wonderTrades = false, bool bothBikes = false)
    {
        using var link = new RpcLink();
        await WatchAsync(link, processId, romPath, status, cancellation, exportShowdown, nuzlockeAssist, nuzlockeDuplicates, wonderTrades, bothBikes).ConfigureAwait(false);
    }

    // The game in SS Link: its statistics, the team for Showdown and the Nuzlocke that only tells, which only need to look at it, and
    // the Vials, the only thing that changes it.
    public static async Task WatchSsLinkAsync(int processId, string romPath, IProgress<string> status, bool exportShowdown, Action<string, string>? nuzlocke, bool nuzlockeDuplicates, CancellationToken cancellation)
    {
        using var link = new SsLinkGame(romPath, swaps: AzaharVials.Load(romPath) is not null);
        await WatchAsync(link, processId, romPath, status, cancellation, exportShowdown, false, nuzlockeDuplicates, false, false, nuzlocke).ConfigureAwait(false);
    }

    internal static async Task WatchAsync(GameLink socket, int processId, string romPath, IProgress<string> status, CancellationToken cancellation,
                                          bool exportShowdown, bool nuzlockeAssist, bool nuzlockeDuplicates, bool wonderTrades, bool bothBikes,
                                          Action<string, string>? tell = null)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            var directory = ExportDirectory(romPath);
            var tracker = nuzlockeAssist ? new AzaharNuzlockeTracker(romPath, nuzlockeDuplicates) : null;
            var wonder = wonderTrades ? AzaharWonderTrades.Load(romPath) : null;
            var megaStones = socket.Writes ? AzaharMegaStones.Load(romPath) : null;
            int stoneCheck = 0;
            var league = socket.Writes ? AzaharLeague.Load(romPath) : null;
            var leagueState = new LeagueState();
            var vials = AzaharVials.Load(romPath);
            var vialState = new VialState();
            var vialMoves = vials is null ? null : AzaharMoveReminder.Load(romPath);
            var quietVials = socket.Writes || vials is null ? null : new QuietVials(vials, vialMoves, status);
            var stats = new AzaharStats(romPath);
            var watch = tell is null ? null : new NuzlockeWatch(romPath, nuzlockeDuplicates, stats, tell);
            var tick = Stopwatch.StartNew();
            int bikeCheck = 0;
            int statsCheck = 0;
            (int Species, int Level)? armed = null;
            bool wonderTable = false;
            bool tradeCounter = false;
            bool revisionMessage = false;
            var recheck = Stopwatch.StartNew();
            // Species the player has (party and boxes), so a surprise trade never brings one of them again.
            IReadOnlySet<int>? ownedSpecies = null;
            var ownedAge = Stopwatch.StartNew();
            var started = Stopwatch.StartNew();
            var pending = new Queue<(string Checkpoint, byte[][] Team)>();
            (byte Badges, int HallCount)? previous = null;
            var battles = new BattleStartTeam();
            uint? target = null;
            Game game = OmegaRuby;
            bool setupMessage = false;
            bool writeMessage = false;
            bool matchingRevision = false;
            bool zoneBanner = false;
            uint bannerWrapper = 0;
            bool kalosNuzlocke = false;
            bool permadeath = false;
            int deadCheck = 0;
            // With only Permadeath there is nothing to announce: stay silent unless an item is recovered.
            bool quiet = !exportShowdown && !nuzlockeAssist && !wonderTrades;
            while (!process.HasExited)
            {
                // The banner comes out right after the map loads, sooner still in fast mode: its zone cannot wait a whole round.
                for (int wait = 0; wait < 4; wait++)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(88), cancellation).ConfigureAwait(false);
                    if (bannerWrapper == 0) continue;
                    try
                    {
                        await SyncBannerZone(socket, tracker!, bannerWrapper, cancellation).ConfigureAwait(false);
                    }
                    catch (SocketException)
                    {
                        bannerWrapper = 0;
                    }
                }
                bannerWrapper = 0;
                if (!socket.Ready(processId))
                {
                    if (!quiet && !setupMessage && started.Elapsed > TimeSpan.FromSeconds(10))
                    {
                        status.Report("Azahar no deja seguir la partida, así que faltan opciones de este randomizado. Ciérralo y pulsa «Activar» en la ficha del juego.");
                        setupMessage = true;
                    }
                    continue;
                }

                try
                {
                    var active = await FindGameProcess(socket, cancellation).ConfigureAwait(false);
                    var activeProcess = active?.Id;
                    // A game still starting may answer with code it has not finished loading: look again instead of giving it up.
                    if (target != activeProcess || !matchingRevision && target is not null && recheck.Elapsed > TimeSpan.FromSeconds(3))
                    {
                        // Only a game that answered everything counts as followed: with one answer lost, the next round asks again.
                        // Taking it for good left the whole run without trades, Nuzlocke or permadeath.
                        target = null;
                        previous = null;
                        matchingRevision = false;
                        armed = null;
                        recheck.Restart();
                        if (active is { Id: var id })
                        {
                            game = active.Value.Game;
                            await Request(socket, SelectProcessRequest, 1, id, cancellation).ConfigureAwait(false);
                            var signature = await Request(socket, ReadMemoryRequest, game.RevisionAnchor,
                                (uint)game.RevisionSignature.Length, cancellation).ConfigureAwait(false);
                            var banner = await Request(socket, ReadMemoryRequest, ZoneBannerSignatureAddress, 4,
                                cancellation).ConfigureAwait(false);
                            // Pokémon Y: the battle observer and ball lock, without a banner.
                            var observer = await Request(socket, ReadMemoryRequest,
                                AzaharNuzlockeTracker.KalosSignatureAddress, 4, cancellation).ConfigureAwait(false);
                            var transfer = await Request(socket, ReadMemoryRequest, game.TransferAddress, 4,
                                cancellation).ConfigureAwait(false);
                            var request = await Request(socket, ReadMemoryRequest, TradeEntryOf(game) + 0x20, 2,
                                cancellation).ConfigureAwait(false);
                            var counter = await Request(socket, ReadMemoryRequest, KalosTradeCounterRoutine, 4,
                                cancellation).ConfigureAwait(false);
                            if (signature is null || signature.Length != game.RevisionSignature.Length || request is not { Length: 2 } ||
                                banner is null || observer is null || transfer is null || counter is null)
                                continue;
                            target = id;
                            matchingRevision = signature.AsSpan().SequenceEqual(game.RevisionSignature);
                            zoneBanner = game.Hoenn && Word(banner) == ZoneBannerSignature;
                            kalosNuzlocke = matchingRevision && !game.Hoenn && Word(observer) == ZoneBannerSignature;
                            if (tracker is not null) tracker.Kalos = !game.Hoenn;
                            permadeath = matchingRevision && Word(transfer) == AzaharDeadItems.Signature;
                            wonderTable = ReadUInt16LittleEndian(request) == 0;
                            tradeCounter = !game.Hoenn && Word(counter) == KalosTradeCounterSignature;
                            if (!quiet && (matchingRevision || !revisionMessage)) status.Report(matchingRevision
                                ? (exportShowdown ? $"Exportación de Showdown activa · {directory}"
                                    : nuzlockeAssist ? "Nuzlocke asistido activo."
                                    : wonderTrades ? "Intercambios prodigiosos activos." : "Aviso de guardado activo.")
                                : "El seguimiento requiere Rubí Omega o Zafiro Alfa (EE. UU., rev. 2), Pokémon X o Pokémon Y (EE. UU.), con la misma revisión cargada en Azahar.");
                            revisionMessage = !matchingRevision;
                        }
                    }
                    if (!matchingRevision)
                        continue;

                    var manager = await ReadPointer(socket, game.SaveManager, cancellation).ConfigureAwait(false);
                    if (manager == 0) continue;
                    var wrapper = await ReadPointer(socket, manager + 0x1C, cancellation).ConfigureAwait(false);
                    if (wrapper == 0) continue;
                    var save = await ReadPointer(socket, wrapper, cancellation).ConfigureAwait(false);
                    var party = await ReadPointer(socket, wrapper + 0x14, cancellation).ConfigureAwait(false);
                    if (save == 0 || party == 0) continue;
                    var partyHeader = await Request(socket, ReadMemoryRequest, party, 0x19, cancellation).ConfigureAwait(false);
                    if (partyHeader is not { Length: 0x19 } || partyHeader[0x18] is < 1 or > 6)
                    {
                        previous = null;
                        battles.Forget();
                        continue;
                    }

                    stats.AddTime(tick.Elapsed);
                    tick.Restart();
                    if (++statsCheck % 10 == 0)
                        await UpdateStats(socket, game, stats, partyHeader, save, wrapper, permadeath, status, cancellation)
                            .ConfigureAwait(false);
                    if (megaStones is not null && ++stoneCheck % 3 == 0)
                        await FixMegaStones(socket, partyHeader, megaStones, status, cancellation).ConfigureAwait(false);
                    if (bothBikes && game.Hoenn && ++bikeCheck % 4 == 0)
                        await CompleteBikes(socket, save, status, cancellation).ConfigureAwait(false);
                    if (permadeath && socket.Writes && ++deadCheck % 4 == 0)
                        await RecoverDeadItems(socket, game, save, status, cancellation).ConfigureAwait(false);
                    if (quietVials is not null)
                    {
                        if (!game.Hoenn) await quietVials.LookAsync(socket, save, wrapper, party, cancellation).ConfigureAwait(false);
                    }
                    else if (vials is not null)
                        await SyncVials(socket, game, vials, vialState, vialMoves, save, partyHeader, status, cancellation)
                            .ConfigureAwait(false);
                    if (league is not null && ++leagueState.Check % 3 == 0)
                        await SyncLeague(socket, league, leagueState, romPath, game, save, wrapper, status, cancellation)
                            .ConfigureAwait(false);
                    if (watch is not null && !game.Hoenn)
                        await LookNuzlocke(socket, game, watch, stats, save, wrapper, partyHeader, permadeath, cancellation).ConfigureAwait(false);
                    if (tracker is not null && (game.Hoenn || kalosNuzlocke))
                    {
                        if (tracker.NeedsBalls && await Request(socket, ReadMemoryRequest,
                                save + AzaharNuzlockeTracker.BallPocketOffset, AzaharNuzlockeTracker.BallPocketLength,
                                cancellation).ConfigureAwait(false) is { } ballPocket)
                            tracker.ObserveBag(ballPocket);
                        if (tracker.NeedsOwned &&
                            await ReadTeam(socket, partyHeader, cancellation).ConfigureAwait(false) is { } owned)
                            tracker.RegisterOwned(owned);
                        var encounters = await Request(socket, ReadMemoryRequest, tracker.MailboxAddress,
                            AzaharNuzlockeTracker.Length, cancellation).ConfigureAwait(false);
                        if (encounters is not null)
                            tracker.Observe(encounters, status);
                        if (zoneBanner)
                        {
                            bannerWrapper = wrapper;
                            await SyncZoneMap(socket, tracker.ZoneMap(), cancellation).ConfigureAwait(false);
                        }
                        if (zoneBanner || kalosNuzlocke)
                            await SyncBallLock(socket, tracker, save, wrapper, status, cancellation).ConfigureAwait(false);
                    }
                    if (wonder is not null && wonderTable)
                    {
                        if (ownedSpecies is null || ownedAge.Elapsed > TimeSpan.FromSeconds(20))
                        {
                            ownedSpecies = await ReadOwnedSpecies(socket, game, save, partyHeader, armed?.Species ?? 0, cancellation).ConfigureAwait(false) ?? ownedSpecies;
                            ownedAge.Restart();
                        }
                        armed = await SyncWonderTrade(socket, game, wonder, megaStones, save, armed, tradeCounter, ownedSpecies, status, cancellation)
                            .ConfigureAwait(false);
                    }
                    if (!exportShowdown) continue;

                    if (await ReadTeam(socket, partyHeader, cancellation).ConfigureAwait(false) is { } present) battles.Look(present);
                    var progress = await ReadProgress(socket, game, save, cancellation).ConfigureAwait(false);
                    if (progress is null) continue;
                    if (previous is { } before)
                    {
                        var checkpoints = CompletedCheckpoints(before, progress.Value);
                        if (checkpoints.Count > 0)
                        {
                            var team = await ReadTeam(socket, partyHeader, cancellation).ConfigureAwait(false);
                            var confirmed = await ReadProgress(socket, game, save, cancellation).ConfigureAwait(false);
                            var confirmedParty = await Request(socket, ReadMemoryRequest, party, 0x19, cancellation)
                                .ConfigureAwait(false);
                            if (team is null || confirmed != progress || !partyHeader.AsSpan().SequenceEqual(confirmedParty))
                                continue;
                            foreach (var checkpoint in checkpoints)
                                pending.Enqueue((checkpoint, battles.Take(team)));
                        }
                    }
                    previous = progress;
                }
                catch (Exception error) when (error is SocketException or InvalidDataException)
                {
                    // The emulator may be changing scenes or shutting down, or the game writing the Pokémon just read.
                }

                while (pending.TryPeek(out var item))
                {
                    try
                    {
                        var exported = PokemonShowdownExport.WriteCheckpoint(directory, item.Checkpoint, item.Team);
                        pending.Dequeue();
                        status.Report($"Equipo guardado para Showdown · {exported}");
                        writeMessage = false;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        if (!writeMessage)
                        {
                            status.Report($"No se pudo guardar el equipo para Showdown. {error.Message}");
                            writeMessage = true;
                        }
                        break;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (ArgumentException) { } // The emulator exited before the watcher attached.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            status.Report($"El seguimiento se detuvo. {error.Message}");
        }
    }

    // Watches for a team wipe in a Permadeath variant (see AzaharTeamWipe). It polls a single byte every 20 ms
    // because the fallen team is only in memory for a moment before the reboot.
    public static async Task WatchWipesAsync(int processId, string saveFile, string backups, IProgress<string> status,
                                             CancellationToken cancellation)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            using var socket = new RpcLink();
            uint? target = null;
            var game = OmegaRuby;
            bool permadeath = false;
            uint party = 0;
            bool handled = false;
            // After a wipe: the party the edited save must bring, until the reloaded game shows it.
            IReadOnlyList<uint>? expected = null;
            bool reloaded = false;
            var expires = Stopwatch.StartNew();
            var refresh = Stopwatch.StartNew();
            while (!process.HasExited)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), cancellation).ConfigureAwait(false);
                try
                {
                    if (refresh.Elapsed > TimeSpan.FromSeconds(1))
                    {
                        refresh.Restart();
                        if (!OwnsRpcPort(processId))
                        {
                            target = null;
                            continue;
                        }
                        var active = await FindGameProcess(socket, cancellation).ConfigureAwait(false);
                        if (active?.Id != target)
                        {
                            target = active?.Id;
                            party = 0;
                            if (active is not var (id, found)) continue;
                            game = found;
                            await Request(socket, SelectProcessRequest, 1, id, cancellation).ConfigureAwait(false);
                            var signature = await Request(socket, ReadMemoryRequest, game.RevisionAnchor,
                                (uint)game.RevisionSignature.Length, cancellation).ConfigureAwait(false);
                            var transfer = await Request(socket, ReadMemoryRequest, game.TransferAddress, 4,
                                cancellation).ConfigureAwait(false);
                            permadeath = signature is not null && signature.AsSpan().SequenceEqual(game.RevisionSignature) &&
                                transfer is { Length: 4 } && ReadUInt32LittleEndian(transfer) == AzaharDeadItems.Signature;
                        }
                        if (!permadeath) continue;
                        var manager = await ReadPointer(socket, game.SaveManager, cancellation).ConfigureAwait(false);
                        var wrapper = manager == 0 ? 0 : await ReadPointer(socket, manager + 0x1C, cancellation).ConfigureAwait(false);
                        party = wrapper == 0 ? 0 : await ReadPointer(socket, wrapper + 0x14, cancellation).ConfigureAwait(false);
                        if (expected is { } waiting && party != 0)
                            (expected, reloaded) = await CheckReload(socket, game, party, waiting, reloaded, status,
                                cancellation).ConfigureAwait(false);
                        if (expected is not null && expires.Elapsed > TimeSpan.FromMinutes(2)) expected = null;
                    }
                    if (target is null || !permadeath || party == 0) continue;

                    var flag = await Request(socket, ReadMemoryRequest, game.ResetFlag, 1, cancellation).ConfigureAwait(false);
                    if (flag is not { Length: 1 }) continue;
                    if (flag[0] == 0)
                    {
                        handled = false;
                        continue;
                    }
                    if (handled) continue;
                    handled = true;

                    var header = await Request(socket, ReadMemoryRequest, party, 0x19, cancellation).ConfigureAwait(false);
                    if (header is not { Length: 0x19 } || header[0x18] is < 1 or > 6) continue;
                    var records = await ReadTeam(socket, header, cancellation).ConfigureAwait(false);
                    if (records is null) continue;
                    var team = records.Select(PokemonShowdownExport.ReadPokemon).ToList();
                    // A soft reset also raises the flag: only a team with nobody standing is a wipe.
                    if (team.Any(pokemon => !pokemon.IsEgg && pokemon.Stat_HPCurrent > 0)) continue;

                    var manager2 = await ReadPointer(socket, game.SaveManager, cancellation).ConfigureAwait(false);
                    var wrapper2 = manager2 == 0 ? 0 : await ReadPointer(socket, manager2 + 0x1C, cancellation).ConfigureAwait(false);
                    var save = wrapper2 == 0 ? 0 : await ReadPointer(socket, wrapper2, cancellation).ConfigureAwait(false);
                    var dead = new List<PKHeX.Core.PK6>();
                    var box = save == 0 ? null : await Request(socket, ReadMemoryRequest, save + game.DeadBoxOffset,
                        AzaharDeadItems.BoxLength, cancellation).ConfigureAwait(false);
                    if (box is { Length: AzaharDeadItems.BoxLength })
                    {
                        for (int slot = 0; slot < AzaharDeadItems.Slots; slot++)
                        {
                            var record = box.AsSpan(slot * AzaharDeadItems.RecordSize, AzaharDeadItems.RecordSize);
                            if (ReadUInt32LittleEndian(record) == 0 && ReadUInt16LittleEndian(record[8..]) == 0) continue;
                            var pokemon = new PKHeX.Core.PK6(record.ToArray());
                            if (pokemon.ChecksumValid) dead.Add(pokemon);
                        }
                    }

                    try
                    {
                        var outcome = AzaharTeamWipe.Apply(File.ReadAllBytes(saveFile), team, dead);
                        AzaharTeamWipe.Replace(saveFile, outcome.Save, backups);
                        expected = outcome.Party;
                        reloaded = false;
                        expires.Restart();
                        status.Report(outcome.Survivor is null
                            ? "Equipo debilitado · La partida vuelve al último guardado."
                            : $"Equipo debilitado · Vuelves al último guardado solo con {outcome.Survivor}." +
                              (outcome.Dead.Count > 0 ? $" A Muertos: {string.Join(", ", outcome.Dead)}." : "") +
                              (outcome.WithoutRoom > 0 ? $" No cabían {outcome.WithoutRoom} en Muertos." : ""));
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
                                                     or InvalidOperationException)
                    {
                        status.Report($"Equipo debilitado, pero no se pudo preparar la partida. {error.Message}");
                    }
                }
                catch (Exception error) when (error is SocketException or InvalidDataException)
                {
                    // The game reboots or the emulator closes.
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (ArgumentException) { } // The emulator exited before the watcher attached.
    }

    // The game may have read the save before it was replaced: if the reloaded party is not the expected one,
    // reboot once more (the title screen reloads the save from disk).
    private static async Task<(IReadOnlyList<uint>? Expected, bool Reloaded)> CheckReload(GameLink socket, Game game, uint party,
        IReadOnlyList<uint> expected, bool reloaded, IProgress<string> status, CancellationToken cancellation)
    {
        var header = await Request(socket, ReadMemoryRequest, party, 0x19, cancellation).ConfigureAwait(false);
        if (header is not { Length: 0x19 } || header[0x18] is < 1 or > 6) return (expected, reloaded);
        var records = await ReadTeam(socket, header, cancellation).ConfigureAwait(false);
        if (records is null) return (expected, reloaded);
        List<PKHeX.Core.PK6> team;
        try
        {
            team = records.Select(PokemonShowdownExport.ReadPokemon).ToList();
        }
        catch (InvalidDataException)
        {
            return (expected, reloaded);
        }
        if (team.Select(pokemon => pokemon.PID).SequenceEqual(expected)) return (null, false);
        // The fallen team is still in memory (the game has not rebooted yet): wait.
        if (team.All(pokemon => pokemon.IsEgg || pokemon.Stat_HPCurrent == 0)) return (expected, reloaded);
        if (reloaded) return (null, false);
        await Write(socket, game.ResetFlag, [1], cancellation).ConfigureAwait(false);
        status.Report("Recargando el último guardado con los Pokémon muertos en su caja…");
        return (expected, true);
    }

    // Every 3.5 s: team members, new deaths in Muertos and League victories (which write the summary).
    private static async Task UpdateStats(GameLink socket, Game game, AzaharStats stats, byte[] header, uint save, uint wrapper,
        bool permadeath, IProgress<string> status, CancellationToken cancellation)
    {
        var records = await ReadTeam(socket, header, cancellation).ConfigureAwait(false);
        if (records is null) return;
        var team = records.Select(PokemonShowdownExport.ReadPokemon).ToList();
        stats.SeeTeam(team);
        if (permadeath)
        {
            var box = await Request(socket, ReadMemoryRequest, save + game.DeadBoxOffset,
                AzaharDeadItems.BoxLength, cancellation).ConfigureAwait(false);
            var name = await Request(socket, ReadMemoryRequest, save + game.DeadBoxNameOffset,
                (uint)AzaharDeadItems.BoxName.Length, cancellation).ConfigureAwait(false);
            var zone = await Request(socket, ReadMemoryRequest, wrapper + 0x42, 2, cancellation).ConfigureAwait(false);
            if (box is { Length: AzaharDeadItems.BoxLength } && name is not null &&
                name.AsSpan().SequenceEqual(AzaharDeadItems.BoxName) && zone is { Length: 2 })
            {
                var dead = new List<PKHeX.Core.PK6>();
                for (int slot = 0; slot < AzaharDeadItems.Slots; slot++)
                {
                    var record = box.AsSpan(slot * AzaharDeadItems.RecordSize, AzaharDeadItems.RecordSize);
                    if (ReadUInt32LittleEndian(record) == 0 && ReadUInt16LittleEndian(record[8..]) == 0) continue;
                    var pokemon = new PKHeX.Core.PK6(record.ToArray());
                    if (pokemon.ChecksumValid) dead.Add(pokemon);
                }
                stats.SeeDead(dead, game.Hoenn ? AzaharNuzlockeTracker.Locate(ReadUInt16LittleEndian(zone)).Label
                    : AzaharNuzlockeTracker.LocateKalos(ReadUInt16LittleEndian(zone)).Label);
            }
        }
        var progress = await ReadProgress(socket, game, save, cancellation).ConfigureAwait(false);
        try
        {
            if (progress is { } read && stats.ObserveHall(read.HallCount, team) is { } summary)
                status.Report($"¡Campeón! Resumen de la partida guardado en {summary}");
            stats.Save();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // A party Pokémon holding the Mega Stone of the other gender gets its own.
    private static async Task FixMegaStones(GameLink socket, byte[] header, AzaharMegaStones stones,
        IProgress<string> status, CancellationToken cancellation)
    {
        for (int slot = 0; slot < header[0x18]; slot++)
        {
            var pokemon = ReadUInt32LittleEndian(header.AsSpan(slot * 4));
            if (!IsHeapAddress(pokemon)) return;
            var stored = await ReadPointer(socket, pokemon + 4, cancellation).ConfigureAwait(false);
            if (stored == 0) return;
            var data = await Request(socket, ReadMemoryRequest, stored, StoredSize, cancellation).ConfigureAwait(false);
            if (data is not { Length: StoredSize } || stones.Fix(data) is not { } item) continue;
            await Write(socket, stored, data, cancellation).ConfigureAwait(false);
            status.Report($"Megapiedra según el sexo · Ahora lleva {AzaharDeadItems.Name(item)}.");
        }
    }

    // With one bike in the bag, add the other one. The entry is read again just before writing so an item the game
    // has just put there is never overwritten.
    private static async Task CompleteBikes(GameLink socket, uint save, IProgress<string> status,
        CancellationToken cancellation)
    {
        var pocket = await Request(socket, ReadMemoryRequest, save + AzaharBikes.KeyPocketOffset,
            (uint)AzaharBikes.KeyPocketLength, cancellation).ConfigureAwait(false);
        if (pocket is not { Length: AzaharBikes.KeyPocketLength }) return;
        int entry = AzaharBikes.Complete(pocket);
        if (entry < 0) return;
        var current = await Request(socket, ReadMemoryRequest, save + AzaharBikes.KeyPocketOffset + (uint)entry, 4,
            cancellation).ConfigureAwait(false);
        if (current is not { Length: 4 } || ReadUInt32LittleEndian(current) != 0) return;
        await Write(socket, save + AzaharBikes.KeyPocketOffset + (uint)entry, pocket.AsSpan(entry, 4).ToArray(),
            cancellation).ConfigureAwait(false);
        status.Report("Bicis · Ya tienes la Bici Carrera y la Bici Acrobática: elige cualquiera desde la mochila.");
    }

    // Items held by Pokémon in the Muertos box go back to the bag.
    private static async Task RecoverDeadItems(GameLink socket, Game game, uint save, IProgress<string> status,
        CancellationToken cancellation)
    {
        var name = await Request(socket, ReadMemoryRequest, save + game.DeadBoxNameOffset,
            (uint)AzaharDeadItems.BoxName.Length, cancellation).ConfigureAwait(false);
        if (name is null || !name.AsSpan().SequenceEqual(AzaharDeadItems.BoxName)) return;
        var box = await Request(socket, ReadMemoryRequest, save + game.DeadBoxOffset,
            AzaharDeadItems.BoxLength, cancellation).ConfigureAwait(false);
        var bag = await Request(socket, ReadMemoryRequest, save + AzaharDeadItems.BagOffset,
            AzaharDeadItems.BagLength, cancellation).ConfigureAwait(false);
        if (box is not { Length: AzaharDeadItems.BoxLength } || bag is not { Length: AzaharDeadItems.BagLength }) return;
        var slots = new List<int>();
        var entries = new List<int>();
        var items = AzaharDeadItems.Recover(box, bag, slots, entries, kalos: !game.Hoenn);
        if (items.Count == 0) return;
        // Bag first: if the game is interrupted in between, the item is duplicated rather than lost.
        foreach (var entry in entries)
            await Write(socket, save + AzaharDeadItems.BagOffset + (uint)entry, bag.AsSpan(entry, 4).ToArray(),
                cancellation).ConfigureAwait(false);
        foreach (var slot in slots)
            await Write(socket, save + game.DeadBoxOffset + (uint)(slot * AzaharDeadItems.RecordSize),
                box.AsSpan(slot * AzaharDeadItems.RecordSize, AzaharDeadItems.RecordSize).ToArray(), cancellation)
                .ConfigureAwait(false);
        status.Report("Muertos · Objetos devueltos a la mochila: " +
            string.Join(", ", items.Select(AzaharDeadItems.Name)) + ".");
    }

    // The map lives in the BSS, so it is lost on every reset; compare and rewrite only what differs.
    private static async Task SyncZoneMap(GameLink socket, byte[] map, CancellationToken cancellation)
    {
        var current = await Request(socket, ReadMemoryRequest, AzaharNuzlockeTracker.ZoneMapAddress, (uint)map.Length,
            cancellation).ConfigureAwait(false);
        if (current is null || current.AsSpan().SequenceEqual(map)) return;
        var request = new byte[8 + map.Length];
        WriteUInt32LittleEndian(request, AzaharNuzlockeTracker.ZoneMapAddress);
        WriteUInt32LittleEndian(request.AsSpan(4), (uint)map.Length);
        map.CopyTo(request, 8);
        await Request(socket, WriteMemoryRequest, request, cancellation).ConfigureAwait(false);
    }

    private static async Task SyncBannerZone(GameLink socket, AzaharNuzlockeTracker tracker, uint wrapper,
        CancellationToken cancellation)
    {
        var zone = await Request(socket, ReadMemoryRequest, wrapper + 0x42, 2, cancellation).ConfigureAwait(false);
        var banner = await Request(socket, ReadMemoryRequest, AzaharNuzlockeTracker.BannerZoneAddress, 2,
            cancellation).ConfigureAwait(false);
        if (zone is not { Length: 2 } || banner is not { Length: 2 }) return;
        if (tracker.BannerZone(ReadUInt16LittleEndian(zone), ReadUInt16LittleEndian(banner)) is not { } right) return;
        var value = new byte[2];
        WriteUInt16LittleEndian(value, right);
        await Write(socket, AzaharNuzlockeTracker.BannerZoneAddress, value, cancellation).ConfigureAwait(false);
    }

    // At the start of each wild battle, refuse Poké Balls when the Nuzlocke journal does not allow the catch.
    private static async Task SyncBallLock(GameLink socket, AzaharNuzlockeTracker tracker, uint save, uint wrapper,
        IProgress<string> status, CancellationToken cancellation)
    {
        var wild = await Request(socket, ReadMemoryRequest, tracker.Wild,
            AzaharNuzlockeTracker.WildLength, cancellation).ConfigureAwait(false);
        var zone = await Request(socket, ReadMemoryRequest, wrapper + 0x42, 2, cancellation).ConfigureAwait(false);
        var trainer = await Request(socket, ReadMemoryRequest, save + (tracker.Kalos ? KalosTrainerOffset : TrainerOffset), 4,
            cancellation).ConfigureAwait(false);
        if (wild is null || zone is not { Length: 2 } || trainer is not { Length: 4 }) return;
        if (tracker.BallLock(wild, ReadUInt16LittleEndian(zone), ReadUInt32LittleEndian(trainer), status) is { } locked)
            await Write(socket, tracker.BallLockTarget, [locked], cancellation).ConfigureAwait(false);
    }

    private sealed class VialState
    {
        public int? Count;
        public uint? Heals;
    }

    // Viales curativos (AzaharVials): a Vial spent from the bag heals the whole party; healing at a Pokémon Center
    // (the record of Pokémon healed there grows) brings the Vials back to their charges.
    private static async Task SyncVials(GameLink socket, Game game, AzaharVials vials, VialState state,
        AzaharMoveReminder? moves, uint save, byte[] partyHeader, IProgress<string> status, CancellationToken cancellation)
    {
        bool kalos = !game.Hoenn;
        uint medicine = save + AzaharVials.MedicineOffsetOf(kalos);
        int length = AzaharVials.MedicineLengthOf(kalos);
        var pocket = await Request(socket, ReadMemoryRequest, medicine, (uint)length, cancellation).ConfigureAwait(false);
        var record = await Request(socket, ReadMemoryRequest, save + AzaharVials.HealRecordOffsetOf(kalos), 4, cancellation)
            .ConfigureAwait(false);
        if (pocket is null || pocket.Length != length || record is not { Length: 4 }) return;
        int count = vials.Count(pocket);
        uint heals = ReadUInt32LittleEndian(record);

        if (state.Count is int previous && count < previous)
        {
            int healed = await HealParty(socket, partyHeader, moves, cancellation).ConfigureAwait(false);
            status.Report(healed >= 0
                ? $"Vial · Equipo curado: PS, estado y PP. Quedan {count} de {vials.Charges}."
                : "Vial · No se pudo leer el equipo; vuelve a abrir el menú y se curará.");
            if (healed < 0) return; // Try again on the next round, with the same previous count.
        }

        if (state.Heals is uint before && heals > before)
        {
            int entry = vials.Refill(pocket);
            if (entry >= 0)
            {
                // Read the entry again right before writing, so a change the game has just made is not lost.
                var current = await Request(socket, ReadMemoryRequest, medicine + (uint)entry, 4,
                    cancellation).ConfigureAwait(false);
                var original = pocket.AsSpan(entry, 4).ToArray();
                ushort currentId = current is { Length: 4 } ? ReadUInt16LittleEndian(current) : (ushort)0xFFFF;
                if (current is { Length: 4 } && (currentId == vials.Item || currentId == 0 ||
                    ReadUInt16LittleEndian(current.AsSpan(2)) == 0))
                {
                    await Write(socket, medicine + (uint)entry, original, cancellation)
                        .ConfigureAwait(false);
                    count = vials.Charges;
                    status.Report($"Vial · Recargado en el Centro Pokémon: {vials.Charges} de {vials.Charges}.");
                }
            }
        }
        state.Count = count;
        state.Heals = heals;
    }

    // Restores HP, status and PP of every party Pokémon in RAM. Returns how many changed, or -1 when a read fails.
    private static async Task<int> HealParty(GameLink socket, byte[] header, AzaharMoveReminder? moves,
        CancellationToken cancellation)
    {
        int healed = 0;
        for (int slot = 0; slot < header[0x18]; slot++)
        {
            var pokemon = ReadUInt32LittleEndian(header.AsSpan(slot * 4));
            if (!IsHeapAddress(pokemon)) return -1;
            var stored = await ReadPointer(socket, pokemon + 4, cancellation).ConfigureAwait(false);
            var stats = await ReadPointer(socket, pokemon + 0xC, cancellation).ConfigureAwait(false);
            if (stored == 0 || stats == 0) return -1;
            var statsData = await ReadPointer(socket, stats + 4, cancellation).ConfigureAwait(false);
            if (statsData == 0) return -1;
            var data = await Request(socket, ReadMemoryRequest, stored, StoredSize, cancellation).ConfigureAwait(false);
            var tail = await Request(socket, ReadMemoryRequest, statsData,
                PokemonShowdownExport.PartyRecordSize - StoredSize, cancellation).ConfigureAwait(false);
            if (data is not { Length: StoredSize } || tail is not { Length: PokemonShowdownExport.PartyRecordSize - StoredSize })
                return -1;
            byte[] record = [.. data, .. tail];
            if (!AzaharVials.Heal(record, move => moves?.Find(move)?.PP)) continue;
            await Write(socket, stored, record[..StoredSize], cancellation).ConfigureAwait(false);
            await Write(socket, statsData, record[StoredSize..], cancellation).ConfigureAwait(false);
            healed++;
        }
        return healed;
    }

    private sealed class LeagueState
    {
        public int Check;
        public int HallCheck;
        public bool Champion;
        public int? Cap;
    }

    // Reglas de la Liga (AzaharLeague): the 8-badge level cap follows the next League opponent until the first
    // Hall of Fame entry, and the Mart shows the League list (Full Restore for 10 ₽) inside the Pokémon League.
    private static async Task SyncLeague(GameLink socket, AzaharLeague league, LeagueState state, string romPath, Game game,
        uint save, uint wrapper, IProgress<string> status, CancellationToken cancellation)
    {
        var zoneBytes = await Request(socket, ReadMemoryRequest, wrapper + 0x42, 2, cancellation).ConfigureAwait(false);
        var badgeBytes = await Request(socket, ReadMemoryRequest, save + game.BadgeOffset, 1, cancellation).ConfigureAwait(false);
        if (zoneBytes is not { Length: 2 } || badgeBytes is not { Length: 1 }) return;
        int zone = ReadUInt16LittleEndian(zoneBytes);
        bool eight = BitOperations.PopCount(badgeBytes[0]) >= 8;
        if (eight && !state.Champion && state.HallCheck++ % 10 == 0 &&
            await ReadProgress(socket, game, save, cancellation).ConfigureAwait(false) is { HallCount: > 0 })
            state.Champion = true;

        // Level cap: only in variants whose table holds this variant's caps.
        bool kalos = !game.Hoenn;
        uint capTable = AzaharLeague.CapTableOf(kalos);
        var routines = await Request(socket, ReadMemoryRequest, AzaharLeague.CapRoutinesOf(kalos),
            (uint)AzaharLeague.CapSignature.Length, cancellation).ConfigureAwait(false);
        var table = await Request(socket, ReadMemoryRequest, capTable, 9, cancellation).ConfigureAwait(false);
        var caps = AzaharLevelCaps.Load(romPath);
        if (routines is not null && routines.AsSpan().SequenceEqual(AzaharLeague.CapSignature) && table is { Length: 9 } &&
            AzaharGymRun.Plausible(table, caps))
        {
            int wanted = eight && !state.Champion ? league.Cap(zone, kalos) : caps[8];
            if (table[8] != wanted)
                await Write(socket, capTable + 8, [(byte)wanted], cancellation).ConfigureAwait(false);
            if (eight && !state.Champion && state.Cap != wanted)
                status.Report($"Liga · Tope de nivel {wanted}: {AzaharLeague.Name(zone, kalos)} llega al Nv. " +
                    $"{league.Opponent(zone, kalos)}.");
            state.Cap = wanted;
        }

        // Mart: the League list inside the Pokémon League, the usual 8-badge list everywhere else.
        var pointer = await Request(socket, ReadMemoryRequest, league.Pointers + 8 * 4, 4, cancellation).ConfigureAwait(false);
        var size = await Request(socket, ReadMemoryRequest, league.Sizes + 8, 1, cancellation).ConfigureAwait(false);
        if (pointer is not { Length: 4 } || size is not { Length: 1 }) return;
        uint current = ReadUInt32LittleEndian(pointer);
        if (current != league.LeagueList && current != league.EightList) return;
        bool inLeague = AzaharLeague.InLeague(zone, kalos);
        uint list = inLeague ? league.LeagueList : league.EightList;
        byte length = inLeague ? league.LeagueLength : league.EightLength;
        if (current != list)
        {
            var bytes = new byte[4];
            WriteUInt32LittleEndian(bytes, list);
            await Write(socket, league.Pointers + 8 * 4, bytes, cancellation).ConfigureAwait(false);
        }
        if (size[0] != length)
            await Write(socket, league.Sizes + 8, [length], cancellation).ConfigureAwait(false);
    }

    // Opens the trade (Rustboro in Omega Ruby, Santalune in Pokémon Y) while trades remain and closes it otherwise.
    // A trade closes the flag while the offered species and level are still in the table;
    // a reset restores the original table instead.
    private static async Task<(int Species, int Level)?> SyncWonderTrade(GameLink socket, Game game,
        AzaharWonderTrades wonder, AzaharMegaStones? megaStones, uint save, (int Species, int Level)? armed,
        bool counted, IReadOnlySet<int>? owned, IProgress<string> status, CancellationToken cancellation)
    {
        bool kalos = !game.Hoenn;
        uint flagAddress = save + (counted ? KalosTradeCounterOffset : kalos ? KalosTradeFlagOffset : TradeFlagOffset);
        byte bit = kalos ? KalosTradeFlagBit : TradeFlagBit;
        if (kalos && !counted) wonder.ForgetFalse();
        var badges = await Request(socket, ReadMemoryRequest, save + game.BadgeOffset, 1, cancellation).ConfigureAwait(false);
        var flag = await Request(socket, ReadMemoryRequest, flagAddress, 1, cancellation).ConfigureAwait(false);
        var entry = await Request(socket, ReadMemoryRequest, TradeEntryOf(game), 0x10, cancellation).ConfigureAwait(false);
        if (badges is not { Length: 1 } || flag is not { Length: 1 } || entry is not { Length: 0x10 })
            return armed;
        // With the game's own count, one more trade than those written down is the one just made. Any other difference comes from
        // trades made without Launcher DIY or from going back to an older save, and the game is right.
        bool closed = counted ? flag[0] == wonder.Used + 1 : (flag[0] & bit) != 0;
        if (counted && !(closed && armed is not null)) wonder.Follow(flag[0]);
        if (armed is { } pending)
        {
            bool offered = ReadUInt16LittleEndian(entry) == pending.Species && entry[4] == pending.Level &&
                (!counted || entry[0xC] >> 5 == ((closed ? flag[0] - 1 : flag[0]) & 7));
            if (!offered) return null;
            // Still open: keep the offer unless it became repeated meanwhile, then offer another species.
            if (!closed && !wonder.Repeated(pending.Species, owned)) return armed;
        }
        if (armed is { } offer && closed)
        {
            wonder.Completed(offer.Species);
            var nickname = wonder.Nickname();
            var item = await RenameReceived(socket, (ushort)offer.Species, ReadUInt16LittleEndian(entry.AsSpan(0xE)), nickname,
                megaStones, cancellation).ConfigureAwait(false);
            var name = PKHeX.Core.SpeciesName.GetSpeciesName((ushort)offer.Species, (int)PKHeX.Core.LanguageID.Spanish);
            status.Report($"Intercambio prodigioso · Recibiste a {nickname}, un {name} (Nv. {offer.Level}, " +
                $"{wonder.Rarity(offer.Species)})" + (item is { } held ? $" con {AzaharDeadItems.Name(held)}. " : ". ") +
                $"Quedan {wonder.Credits(badges[0])}.");
            armed = null;
        }

        int credits = wonder.Credits(badges[0]);
        if (credits == 0)
        {
            if (!closed && !counted)
                await Write(socket, flagAddress, [(byte)(flag[0] | bit)], cancellation).ConfigureAwait(false);
            return null;
        }
        int level = wonder.TradeLevel(badges[0]);
        int species = wonder.Offer(level, System.Numerics.BitOperations.PopCount(badges[0]), owned: owned);
        var given = AzaharWonderTrades.TradeEntry(entry, species, level);
        // The offer only holds for this trade: if Launcher DIY is closed after it, the game picks the next one by itself.
        if (counted) given[0xC] |= (byte)((flag[0] & 7) << 5);
        await Write(socket, TradeEntryOf(game), given, cancellation).ConfigureAwait(false);
        if (closed && !counted)
            await Write(socket, flagAddress, [(byte)(flag[0] & ~bit)], cancellation).ConfigureAwait(false);
        status.Report($"Intercambios prodigiosos disponibles en {(kalos ? "la casa del noroeste de Ciudad Novarte" : "Ciudad Férrica")}: {credits}.");
        return (species, level);
    }

    // Pokémon Y names it like this from 0.3.92, for a run that Launcher DIY does not follow.
    internal const string UnnamedTrade = "Sorpresa";

    // The trade leaves the received Pokémon with the empty nickname of the trade entry. Give it its nickname
    // (a figure of Spanish history) and its Mega Stone when its line can Mega Evolve, wherever it landed (party or box), retrying while the game stores it.
    private static async Task<ushort?> RenameReceived(GameLink socket, ushort species, ushort trainerId, string nickname,
                                             AzaharMegaStones? megaStones, CancellationToken cancellation)
    {
        ushort? given = null;
        const uint start = 0x08C00000, end = 0x08E00000, chunk = 0x7000;
        const int size = 232;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            int renamed = 0;
            for (uint address = start; address < end; address += chunk)
            {
                var data = await Request(socket, ReadMemoryRequest, address, chunk + size, cancellation).ConfigureAwait(false);
                if (data is null) continue;
                for (int offset = 0; offset < chunk && offset + size <= data.Length; offset += 4)
                {
                    if (data[offset + 4] != 0 || data[offset + 5] != 0) continue;
                    var pokemon = new PKHeX.Core.PK6(data.AsSpan(offset, size).ToArray());
                    if (!pokemon.ChecksumValid || pokemon.Species != species || pokemon.TID16 != trainerId ||
                        pokemon.Nickname.Length != 0 && pokemon.Nickname != UnnamedTrade)
                        continue;
                    pokemon.Nickname = nickname;
                    pokemon.IsNicknamed = true;
                    // Like every other Pokémon of the randomized game, it brings its Mega Stone; otherwise a random item.
                    given ??= megaStones?.Stone(pokemon.Species, pokemon.Gender) ?? AzaharWonderTrades.RandomHeldItem();
                    pokemon.HeldItem = given.Value;
                    pokemon.RefreshChecksum();
                    var encrypted = new byte[size];
                    pokemon.WriteEncryptedDataStored(encrypted);
                    await Write(socket, address + (uint)offset, encrypted, cancellation).ConfigureAwait(false);
                    renamed++;
                }
            }
            if (renamed > 0) return given;
            await Task.Delay(TimeSpan.FromSeconds(1), cancellation).ConfigureAwait(false);
        }
        return null;
    }

    // Species of the Pokémon the player has or had: the party and every box, Muertos included. Null if a read fails.
    // One without a name is being received in a surprise trade: it is in the party long before the trade is marked as done,
    // and must not make its own offer look repeated.
    private static async Task<IReadOnlySet<int>?> ReadOwnedSpecies(GameLink socket, Game game, uint save, byte[] partyHeader,
        int offered, CancellationToken cancellation)
    {
        var owned = new HashSet<int>();
        bool Arriving(PKHeX.Core.PK6 pokemon) =>
            pokemon.Nickname.Length == 0 || pokemon.Nickname == UnnamedTrade && pokemon.Species == offered;
        if (await ReadTeam(socket, partyHeader, cancellation).ConfigureAwait(false) is not { } team) return null;
        foreach (var record in team)
        {
            var pokemon = new PKHeX.Core.PK6(record);
            if (!pokemon.IsEgg && !Arriving(pokemon)) owned.Add(pokemon.Species);
        }
        for (int box = 0; box < BoxCount; box++)
        {
            var data = await Request(socket, ReadMemoryRequest, save + game.BoxesOffset + (uint)(box * AzaharDeadItems.BoxLength),
                AzaharDeadItems.BoxLength, cancellation).ConfigureAwait(false);
            if (data is not { Length: AzaharDeadItems.BoxLength }) return null;
            for (int slot = 0; slot < AzaharDeadItems.Slots; slot++)
            {
                var record = data.AsSpan(slot * StoredSize, StoredSize);
                if (ReadUInt32LittleEndian(record) == 0 && ReadUInt16LittleEndian(record[8..]) == 0) continue;
                var pokemon = new PKHeX.Core.PK6(record.ToArray());
                if (pokemon.ChecksumValid && !pokemon.IsEgg && !Arriving(pokemon) && pokemon.Species is > 0 and <= 721) owned.Add(pokemon.Species);
            }
        }
        return owned;
    }

    public sealed record StoredPokemon(string Place, PKHeX.Core.PK6 Pokemon);
    public sealed record Collection(IReadOnlyList<StoredPokemon> Pokemon, byte Badges)
    {
        // Those of the Muertos box, which only count for where they were caught.
        public IReadOnlyList<PKHeX.Core.PK6> Dead { get; init; } = [];
        // Everybody as the game has them, when it is not of the sixth generation.
        public IReadOnlyList<PKHeX.Core.PKM>? Originals { get; init; }
        // Where each one of Originals is.
        public IReadOnlyList<string>? Places { get; init; }
        public IReadOnlyList<PKHeX.Core.PKM> Owned => Originals ?? [.. Pokemon.Select(one => one.Pokemon), .. Dead];
        // The places that the game itself has closed (Nuzlocke asistido of Platinum). Null: it does not say.
        public IReadOnlySet<int>? Spent { get; init; }
        // The name of the place where the player is, as in the list of places. Null: it does not say.
        public string? Here { get; init; }
    }

    // Box 1 slot 1 of the live save (Game.BoxesOffset): the boxes are contiguous; in Omega Ruby the Muertos box is box 8.
    private const int BoxNameSize = 0x22;
    private const int BoxCount = 31;

    // The party and every box of the running Omega Ruby, for the Move Reminder panel. Null when Azahar does not
    // answer (RPC server off, another game, or no save loaded yet).
    // That of the game that is about to stop, which cannot be asked afterwards.
    public static async Task<Collection?> ReadCollectionAsync(int processId, CancellationToken cancellation) =>
        OwnsRpcPort(processId) ? await ReadCollectionAsync(cancellation).ConfigureAwait(false) : null;

    public static async Task<Collection?> ReadCollectionAsync(CancellationToken cancellation)
    {
        using var link = new RpcLink();
        return await ReadCollectionAsync(link, cancellation).ConfigureAwait(false);
    }

    // The same in SS Link. Null when it is not playing this one.
    public static async Task<Collection?> ReadSsLinkCollectionAsync(string romPath, CancellationToken cancellation)
    {
        using var link = new SsLinkGame(romPath);
        return await ReadCollectionAsync(link, cancellation).ConfigureAwait(false);
    }

    internal static async Task<Collection?> ReadCollectionAsync(GameLink socket, CancellationToken cancellation)
    {
        try
        {
            if (await FindGameProcess(socket, cancellation).ConfigureAwait(false) is not var (id, game)) return null;
            await Request(socket, SelectProcessRequest, 1, id, cancellation).ConfigureAwait(false);
            var signature = await Request(socket, ReadMemoryRequest, game.RevisionAnchor, (uint)game.RevisionSignature.Length,
                cancellation).ConfigureAwait(false);
            if (signature is null || !signature.AsSpan().SequenceEqual(game.RevisionSignature)) return null;
            var manager = await ReadPointer(socket, game.SaveManager, cancellation).ConfigureAwait(false);
            var wrapper = manager == 0 ? 0 : await ReadPointer(socket, manager + 0x1C, cancellation).ConfigureAwait(false);
            if (wrapper == 0) return null;
            var save = await ReadPointer(socket, wrapper, cancellation).ConfigureAwait(false);
            var party = await ReadPointer(socket, wrapper + 0x14, cancellation).ConfigureAwait(false);
            if (save == 0 || party == 0) return null;

            var result = new List<StoredPokemon>();
            var dead = new List<PKHeX.Core.PK6>();
            var header = await Request(socket, ReadMemoryRequest, party, 0x19, cancellation).ConfigureAwait(false);
            if (header is { Length: 0x19 } && header[0x18] is >= 1 and <= 6 &&
                await ReadTeam(socket, header, cancellation).ConfigureAwait(false) is { } team)
                result.AddRange(team.Select(record => new StoredPokemon("Equipo", PokemonShowdownExport.ReadPokemon(record))));

            for (int box = 0; box < BoxCount; box++)
            {
                var data = await Request(socket, ReadMemoryRequest, save + game.BoxesOffset + (uint)(box * AzaharDeadItems.BoxLength),
                    AzaharDeadItems.BoxLength, cancellation).ConfigureAwait(false);
                if (data is not { Length: AzaharDeadItems.BoxLength }) return null;
                var nameData = await Request(socket, ReadMemoryRequest, save + game.BoxNamesOffset + (uint)(box * BoxNameSize),
                    BoxNameSize, cancellation).ConfigureAwait(false);
                var name = nameData is { Length: BoxNameSize }
                    ? System.Text.Encoding.Unicode.GetString(nameData).Split('\0')[0].Trim() : "";
                if (name.Length == 0) name = $"Caja {box + 1}";
                for (int slot = 0; slot < AzaharDeadItems.Slots; slot++)
                {
                    var record = data.AsSpan(slot * StoredSize, StoredSize);
                    if (ReadUInt32LittleEndian(record) == 0 && ReadUInt16LittleEndian(record[8..]) == 0) continue;
                    var pokemon = new PKHeX.Core.PK6(record.ToArray());
                    if (!pokemon.ChecksumValid || pokemon.Species is 0 or > 721 || pokemon.IsEgg) continue;
                    // Permadeath: they can no longer be used.
                    if (name == "Muertos") dead.Add(pokemon);
                    else result.Add(new StoredPokemon(name, pokemon));
                }
            }
            var badges = await Request(socket, ReadMemoryRequest, save + game.BadgeOffset, 1, cancellation).ConfigureAwait(false);
            if (badges is not { Length: 1 }) return null;
            var stands = await ReadWhereabouts(socket, game, cancellation).ConfigureAwait(false) as Whereabouts;
            return new Collection(result, badges[0]) { Dead = dead, Here = stands is null ? null : (game.Hoenn ? AzaharNuzlockeTracker.Locate(stands.Zone) : AzaharNuzlockeTracker.LocateKalos(stands.Zone)).Label };
        }
        catch (SocketException)
        {
            return null;
        }
    }

    private static Task<byte[]?> Write(GameLink socket, uint address, byte[] data, CancellationToken cancellation)
    {
        var request = new byte[8 + data.Length];
        WriteUInt32LittleEndian(request, address);
        WriteUInt32LittleEndian(request.AsSpan(4), (uint)data.Length);
        data.CopyTo(request, 8);
        return Request(socket, WriteMemoryRequest, request, cancellation);
    }

    public static IReadOnlyList<string> CompletedCheckpoints((byte Badges, int HallCount) before,
                                                            (byte Badges, int HallCount) after)
    {
        var result = new List<string>(2);
        var newBadge = (uint)(after.Badges & ~before.Badges);
        if ((before.Badges & after.Badges) == before.Badges && BitOperations.PopCount(newBadge) == 1)
            result.Add($"gimnasio-{BitOperations.TrailingZeroCount(newBadge) + 1:D2}");
        if (after.HallCount == before.HallCount + 1)
            result.Add($"campeon-{after.HallCount:D4}");
        return result;
    }

    private static async Task<(byte Badges, int HallCount)?> ReadProgress(GameLink socket, Game game, uint save,
                                                                        CancellationToken cancellation)
    {
        var badges = await Request(socket, ReadMemoryRequest, save + game.BadgeOffset, 1, cancellation).ConfigureAwait(false);
        var hall = await Request(socket, ReadMemoryRequest, save + game.HallOfFameOffset,
            HallEntrySize * HallEntryCount, cancellation).ConfigureAwait(false);
        if (badges is not { Length: 1 } || hall is not { Length: HallEntrySize * HallEntryCount })
            return null;

        int count = 0;
        for (int end = HallEntrySize; end <= hall.Length; end += HallEntrySize)
        {
            uint entry = ReadUInt32LittleEndian(hall.AsSpan(end - 4, 4));
            if ((entry & 0x80000000) != 0)
                count = Math.Max(count, (int)(entry & 0x3FFF) + 1);
        }
        return (badges[0], count);
    }

    private static async Task<byte[][]?> ReadTeam(GameLink socket, byte[] header, CancellationToken cancellation)
    {
        var records = new byte[header[0x18]][];
        for (int slot = 0; slot < records.Length; slot++)
        {
            var pokemon = ReadUInt32LittleEndian(header.AsSpan(slot * 4));
            if (!IsHeapAddress(pokemon)) return null;
            var stored = await ReadPointer(socket, pokemon + 4, cancellation).ConfigureAwait(false);
            var stats = await ReadPointer(socket, pokemon + 0xC, cancellation).ConfigureAwait(false);
            if (stored == 0 || stats == 0) return null;
            var statsData = await ReadPointer(socket, stats + 4, cancellation).ConfigureAwait(false);
            if (statsData == 0) return null;

            var pk6 = await Request(socket, ReadMemoryRequest, stored, StoredSize, cancellation).ConfigureAwait(false);
            var tail = await Request(socket, ReadMemoryRequest, statsData,
                PokemonShowdownExport.PartyRecordSize - StoredSize, cancellation).ConfigureAwait(false);
            if (pk6 is not { Length: StoredSize } || tail is not { Length: PokemonShowdownExport.PartyRecordSize - StoredSize })
                return null;
            records[slot] = [.. pk6, .. tail];
            try
            {
                PokemonShowdownExport.ReadPokemon(records[slot]);
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }
        return records;
    }

    private static async Task<uint> ReadPointer(GameLink socket, uint address, CancellationToken cancellation)
    {
        var data = await Request(socket, ReadMemoryRequest, address, 4, cancellation).ConfigureAwait(false);
        uint pointer = data is { Length: 4 } ? ReadUInt32LittleEndian(data) : 0;
        return IsHeapAddress(pointer) ? pointer : 0;
    }

    private static uint Word(byte[] data) => data is { Length: 4 } ? ReadUInt32LittleEndian(data) : 0;

    private static bool IsHeapAddress(uint pointer) => pointer is >= 0x08000000 and < 0x10000000;

    private static async Task<(uint Id, Game Game)?> FindGameProcess(GameLink socket, CancellationToken cancellation)
    {
        const int rowSize = 20;
        var data = await Request(socket, ProcessListRequest, 0, 0x7FFFFFFF, cancellation).ConfigureAwait(false);
        if (data is not { Length: >= 4 })
            throw new SocketException((int)SocketError.TimedOut);
        int count = Math.Min(ReadInt32LittleEndian(data), (data.Length - 4) / rowSize);
        for (int i = 0; i < count; i++)
        {
            int offset = 4 + i * rowSize;
            var title = ReadUInt64LittleEndian(data.AsSpan(offset + 4));
            foreach (var game in Games)
                if (title == game.Title)
                    return (ReadUInt32LittleEndian(data.AsSpan(offset)), game);
        }
        return null;
    }

    private static Task<byte[]?> Request(GameLink socket, uint kind, uint first, uint second,
                                         CancellationToken cancellation)
    {
        var payload = new byte[8];
        WriteUInt32LittleEndian(payload, first);
        WriteUInt32LittleEndian(payload.AsSpan(4), second);
        return Request(socket, kind, payload, cancellation);
    }

    // While the game is stopped (GameFreeze) nobody asks it anything: what follows it waits, and goes on later as if no time had passed.
    private static volatile TaskCompletionSource? still;
    private static int asking;

    internal static async Task<IDisposable> KeepQuietAsync(int processId)
    {
        if (!OwnsRpcPort(processId)) return new Quiet(null);
        var quiet = new Quiet(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        still = quiet.Until;
        // What was already asked gets its answer first.
        for (int waited = 0; waited < 500 && Volatile.Read(ref asking) > 0; waited += 15) await Task.Delay(15).ConfigureAwait(false);
        return quiet;
    }

    private sealed record Quiet(TaskCompletionSource? Until) : IDisposable
    {
        public void Dispose()
        {
            if (Until is null) return;
            if (ReferenceEquals(still, Until)) still = null;
            Until.TrySetResult();
        }
    }

    private static async Task<byte[]?> Request(GameLink socket, uint kind, byte[] payload, CancellationToken cancellation)
    {
        while (true)
        {
            Interlocked.Increment(ref asking);
            if (still is not { } quiet) break;
            Interlocked.Decrement(ref asking);
            await quiet.Task.WaitAsync(cancellation).ConfigureAwait(false);
        }
        try
        {
            return await socket.AskAsync(kind, payload, cancellation).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref asking);
        }
    }

    private static async Task<byte[]?> Ask(UdpClient socket, uint kind, byte[] payload, CancellationToken cancellation)
    {
        var request = new byte[HeaderSize + payload.Length];
        uint id = (uint)Random.Shared.Next();
        WriteUInt32LittleEndian(request, RpcVersion);
        WriteUInt32LittleEndian(request.AsSpan(4), id);
        WriteUInt32LittleEndian(request.AsSpan(8), kind);
        WriteUInt32LittleEndian(request.AsSpan(12), (uint)payload.Length);
        payload.CopyTo(request, HeaderSize);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromMilliseconds(300));
        try
        {
            await socket.SendAsync(request, limit.Token).ConfigureAwait(false);
            while (true)
            {
                var reply = (await socket.ReceiveAsync(limit.Token).ConfigureAwait(false)).Buffer;
                if (reply.Length >= HeaderSize && ReadUInt32LittleEndian(reply) == RpcVersion &&
                    ReadUInt32LittleEndian(reply.AsSpan(4)) == id && ReadUInt32LittleEndian(reply.AsSpan(8)) == kind &&
                    ReadUInt32LittleEndian(reply.AsSpan(12)) == reply.Length - HeaderSize)
                    return reply[HeaderSize..];
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return null;
        }
    }

    private static bool OwnsRpcPort(int processId)
    {
        if (!OperatingSystem.IsWindows()) return false;
        const int rowSize = 12;
        int size = 0;
        if (GetExtendedUdpTable(IntPtr.Zero, ref size, false, 2, 1, 0) != 122)
            return false;
        var table = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedUdpTable(table, ref size, false, 2, 1, 0) != 0)
                return false;
            var count = Math.Min(Marshal.ReadInt32(table), (size - 4) / rowSize);
            for (int i = 0; i < count; i++)
            {
                int row = 4 + i * rowSize;
                ushort port = (ushort)Marshal.ReadInt32(table, row + 4);
                if (BinaryPrimitives.ReverseEndianness(port) == Port)
                    return Marshal.ReadInt32(table, row + 8) == processId;
            }
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(table);
        }
    }

    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool ordered, int addressFamily,
                                                   int tableClass, int reserved);
}
