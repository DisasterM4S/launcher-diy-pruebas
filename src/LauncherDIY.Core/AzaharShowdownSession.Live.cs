using System.Diagnostics;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

public static partial class AzaharShowdownSession
{
    // The team of the 3DS games, for LiveTeam.
    internal sealed class LiveAzahar(string romPath, SsLinkGame? other = null) : ILiveGame
    {
        // Battles are kept at the beginning of the memory that the game asks for: everything found has been in the first piece.
        private const uint First = 0x081F0000, Memory = 0x08000000, End = 0x08800000;
        private const int Most = 0x7000, Pieces = 6, Sweep = 30;

        private readonly RpcLink rpc = new();
        // The one of Azahar goes before.
        private readonly SsLinkGame ssLink = other ?? new(romPath);
        private GameLink? socket;
        private readonly LiveBattle battle = new();
        private readonly Stopwatch closed = Stopwatch.StartNew();
        private uint? target;
        private bool known;
        private uint swept = Memory;

        public void Dispose()
        {
            rpc.Dispose();
            ssLink.Dispose();
        }

        public async Task<LiveTeam.Reading> LookAsync(CancellationToken cancellation)
        {
            var open = Process.GetProcessesByName("azahar").Select(process => { using (process) return process.Id; }).ToArray();
            GameLink? now = open.Any(OwnsRpcPort) ? rpc : ssLink.Attach() ? ssLink : null;
            if (now != socket) target = null;
            socket = now;
            if (socket is null)
            {
                if (open.Length == 0) closed.Restart();
                // It takes a while to turn it on when it opens.
                return LiveTeam.Nothing(open.Length > 0 && closed.Elapsed > TimeSpan.FromSeconds(6) ? LiveTeam.Situation.Silent : LiveTeam.Situation.Closed);
            }
            if (await FindGameProcess(socket, cancellation).ConfigureAwait(false) is not var (id, game))
            {
                target = null;
                return LiveTeam.Nothing(LiveTeam.Situation.Empty);
            }
            if (target != id)
            {
                await Request(socket, SelectProcessRequest, 1, id, cancellation).ConfigureAwait(false);
                var signature = await Ask(game.RevisionAnchor, game.RevisionSignature.Length, cancellation).ConfigureAwait(false);
                if (signature is null) return LiveTeam.Nothing(LiveTeam.Situation.Empty);
                known = signature.AsSpan().SequenceEqual(game.RevisionSignature);
                target = id;
                battle.Over();
            }
            if (!known) return LiveTeam.Nothing(LiveTeam.Situation.Other);

            var manager = await ReadPointer(socket, game.SaveManager, cancellation).ConfigureAwait(false);
            var wrapper = manager == 0 ? 0 : await ReadPointer(socket, manager + 0x1C, cancellation).ConfigureAwait(false);
            var party = wrapper == 0 ? 0 : await ReadPointer(socket, wrapper + 0x14, cancellation).ConfigureAwait(false);
            var header = party == 0 ? null : await Ask(party, 0x19, cancellation).ConfigureAwait(false);
            if (header is null || header[0x18] is < 1 or > 6 || await ReadTeam(socket, header, cancellation).ConfigureAwait(false) is not { } records)
                return LiveTeam.Nothing(LiveTeam.Situation.Empty);
            var team = records.Select(PokemonShowdownExport.ReadPokemon).ToList();
            var members = team.Select(one => LiveTeam.Of(one)).ToList();
            battle.Start(team.Select(one => new LiveBattle.Known(one.Species, one.Stat_HPMax, one.Stat_HPCurrent, one.Stat_Level, one.IsEgg)).ToList());
            if (battle.Place is null)
            {
                await Search(cancellation).ConfigureAwait(false);
                // More than the two copies: the partner's (SS Link) or a rival's are the same.
                if (battle.Place is { Bases.Count: > 2 } && !game.Hoenn && await Own(cancellation).ConfigureAwait(false) is var own and not 0) battle.Keep(own);
            }
            if (battle.Place is { } place)
            {
                var copies = new List<byte[]?>();
                foreach (var at in place.Bases) copies.Add(await Ask(at, place.Length, cancellation).ConfigureAwait(false));
                // Without an answer nothing is known: it goes on as it was.
                if (copies.All(copy => copy is null)) return LiveTeam.Nothing(LiveTeam.Situation.Empty);
                if (battle.Read(copies) is { } fighters)
                    return LiveTeam.Seen(LiveBattle.Put(members, fighters, item => LiveTeam.ItemName(item, false)), true);
            }
            return LiveTeam.Seen(members, false);
        }

        // X and Y: where the battle keeps the first one of the player's team. 0: it is not known.
        private async Task<uint> Own(CancellationToken cancellation)
        {
            if (await KalosBattle(socket!, cancellation).ConfigureAwait(false) is not { Seat: 0 or 2 } battle) return 0;
            var first = await Follow(socket!, cancellation, battle.SlotsOf(battle.Seat)).ConfigureAwait(false);
            return first == 0 ? 0 : first + KalosFighterRecord;
        }

        // Where they usually are each time, and a little of the rest, in case they are somewhere else.
        private async Task Search(CancellationToken cancellation)
        {
            if (await Look(First, Pieces, cancellation).ConfigureAwait(false)) return;
            if (await Look(swept, Sweep, cancellation).ConfigureAwait(false)) return;
            // The next piece begins a little before this one ends, or a team between both would not be seen.
            swept += Sweep * Most - 2 * LiveBattle.Around;
            if (swept >= End) swept = Memory;
        }

        private async Task<bool> Look(uint from, int pieces, CancellationToken cancellation)
        {
            // What cannot be read stays as zeros.
            var data = new byte[pieces * Most];
            for (int piece = 0; piece < pieces; piece++)
                if (await Ask(from + (uint)(piece * Most), Most, cancellation).ConfigureAwait(false) is { } read) read.CopyTo(data, piece * Most);
            return battle.Search(data, from);
        }

        private async Task<byte[]?> Ask(uint address, int length, CancellationToken cancellation) =>
            socket is not null && await Request(socket, ReadMemoryRequest, address, (uint)length, cancellation).ConfigureAwait(false) is { } data && data.Length == length ? data : null;
    }
}
