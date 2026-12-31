using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// The battle of Pokémon X and Y as the game itself keeps it, for what only looks at it.
public static partial class AzaharShowdownSession
{
    private const uint KalosPieces = 0x005D0E88, KalosFighterRecord = 0xC, KalosSavedTime = 0x1048;

    // Seat: between several consoles each one has a place, and the third one is the partner's.
    private sealed record KalosFight(uint Context, bool Trainer, bool Linked, int Seat)
    {
        // The four groups: the player, a rival, the partner and the other rival.
        public uint SlotsOf(int group) => Context + 0xF4 + (uint)(group % 2 * 0x30 + group / 2 * 0x18);
        public uint CountOf(int group) => Context + 0x74 + (uint)(group * 0x1C) + 0x18;
    }

    // What an address points to, one step after another. The pieces of the program are not in the memory that the game asks for, so any address will do.
    private static async Task<uint> Follow(GameLink socket, CancellationToken cancellation, uint address, params uint[] steps)
    {
        var value = await Request(socket, ReadMemoryRequest, address, 4, cancellation).ConfigureAwait(false) is { Length: 4 } data ? ReadUInt32LittleEndian(data) : 0;
        return value == 0 || steps.Length == 0 ? value : await Follow(socket, cancellation, value + steps[0], steps[1..]).ConfigureAwait(false);
    }

    // The pieces of the program that are loaded, one after another; the first one is the program itself. 0: this one is not there.
    private static async Task<uint> KalosPiece(GameLink socket, string name, CancellationToken cancellation)
    {
        byte[] wanted = [.. System.Text.Encoding.ASCII.GetBytes(name), 0];
        var piece = await Follow(socket, cancellation, KalosPieces, 0x88).ConfigureAwait(false);
        for (int i = 0; piece != 0 && i < 16; i++, piece = await Follow(socket, cancellation, piece + 0x88).ConfigureAwait(false))
            if (await Follow(socket, cancellation, piece + 0x84).ConfigureAwait(false) is var at and not 0 &&
                await Request(socket, ReadMemoryRequest, at, (uint)wanted.Length, cancellation).ConfigureAwait(false) is { } read && read.AsSpan().SequenceEqual(wanted)) return piece;
        return 0;
    }

    // The names of all of them.
    private static async Task<List<string>> KalosPieceNames(GameLink socket, CancellationToken cancellation)
    {
        var names = new List<string>();
        var piece = await Follow(socket, cancellation, KalosPieces, 0x88).ConfigureAwait(false);
        for (int i = 0; piece != 0 && i < 16; i++, piece = await Follow(socket, cancellation, piece + 0x88).ConfigureAwait(false))
            if (await Follow(socket, cancellation, piece + 0x84).ConfigureAwait(false) is var at and not 0 &&
                await Request(socket, ReadMemoryRequest, at, 16, cancellation).ConfigureAwait(false) is { } read)
                names.Add(System.Text.Encoding.ASCII.GetString(read).Split('\0')[0]);
            else names.Add("");
        return names;
    }

    private static async Task<KalosFight?> KalosBattle(GameLink socket, CancellationToken cancellation)
    {
        var piece = await KalosPiece(socket, "DllBattle", cancellation).ConfigureAwait(false);
        var context = piece == 0 ? 0 : await Follow(socket, cancellation, piece + 0xC8, 24, 0x472C).ConfigureAwait(false);
        if (context == 0 || await Follow(socket, cancellation, context + 0x70).ConfigureAwait(false) != context - 0x18) return null;
        var at = await Follow(socket, cancellation, context - 8).ConfigureAwait(false);
        if (at == 0 || await Request(socket, ReadMemoryRequest, at, 0x4B, cancellation).ConfigureAwait(false) is not { Length: 0x4B } setup || setup[0] > 1) return null;
        return new(context, setup[0] == 1, setup[0x48] == 1, setup[0x48] == 1 ? setup[0x4A] : 0);
    }

    // Everybody in a group, with the health that each one has now. Null: they are still arriving.
    private static async Task<List<(PK6 Pokemon, int Health)>?> KalosGroup(GameLink socket, KalosFight fight, int group, CancellationToken cancellation)
    {
        var count = await Follow(socket, cancellation, fight.CountOf(group)).ConfigureAwait(false);
        if (count > 6) return null;
        var all = new List<(PK6, int)>();
        for (uint i = 0; i < count; i++)
        {
            var fighter = await Follow(socket, cancellation, fight.SlotsOf(group) + 4 * i).ConfigureAwait(false);
            var stored = fighter == 0 ? 0 : await Follow(socket, cancellation, fighter, 4).ConfigureAwait(false);
            var record = fighter == 0 ? null : await Request(socket, ReadMemoryRequest, fighter + KalosFighterRecord, 6, cancellation).ConfigureAwait(false);
            if (stored == 0 || record is not { Length: 6 } || await Request(socket, ReadMemoryRequest, stored, StoredSize, cancellation).ConfigureAwait(false) is not { Length: StoredSize } data) return null;
            var pokemon = new PK6(data);
            int most = ReadUInt16LittleEndian(record.AsSpan(2)), health = ReadUInt16LittleEndian(record.AsSpan(4));
            if (!pokemon.ChecksumValid || pokemon.Species is 0 or > 721 || most == 0 || health > most) return null;
            all.Add((pokemon, health));
        }
        return all;
    }

    // One look for the Nuzlocke that only tells (SS Link). It never writes.
    private static async Task LookNuzlocke(GameLink socket, Game game, NuzlockeWatch watch, AzaharStats stats, uint save, uint wrapper, byte[] partyHeader, bool permadeath, CancellationToken cancellation)
    {
        // The title already has the save in its place: only its own piece says that the game is there.
        if (await KalosPiece(socket, "DllTitle", cancellation).ConfigureAwait(false) != 0)
        {
            watch.Forget();
            return;
        }
        if (watch.NeedsLoaded && await SavedTime(socket, save, cancellation).ConfigureAwait(false) is { } time) watch.SeeLoaded(time);
        if (watch.NeedsBalls && await Request(socket, ReadMemoryRequest, save + AzaharNuzlockeTracker.BallPocketOffset, AzaharNuzlockeTracker.BallPocketLength, cancellation).ConfigureAwait(false) is { } pocket)
            watch.SeeBag(pocket);
        if (watch.NeedsOwned && await ReadTeam(socket, partyHeader, cancellation).ConfigureAwait(false) is { } team) watch.SeeTeam(team.Select(PokemonShowdownExport.ReadPokemon));

        if (await KalosPiece(socket, "DllBattle", cancellation).ConfigureAwait(false) != 0)
        {
            if (await KalosBattle(socket, cancellation).ConfigureAwait(false) is not { } fight) return;
            var zone = await Request(socket, ReadMemoryRequest, wrapper + 0x42, 2, cancellation).ConfigureAwait(false);
            var player = await Request(socket, ReadMemoryRequest, save + KalosTrainerOffset, 4, cancellation).ConfigureAwait(false);
            var mine = await KalosGroup(socket, fight, fight.Seat == 2 ? 2 : 0, cancellation).ConfigureAwait(false);
            var foes = await KalosGroup(socket, fight, 1, cancellation).ConfigureAwait(false);
            if (zone is not { Length: 2 } || player is not { Length: 4 } || mine is not { Count: > 0 } || foes is not { Count: > 0 }) return;
            // Between two consoles and without a partner, it is a fight against a friend.
            bool friend = fight.Linked && await Follow(socket, cancellation, fight.CountOf(2)).ConfigureAwait(false) == 0;
            watch.Fight(ReadUInt16LittleEndian(zone), !fight.Trainer && !fight.Linked, friend, ReadUInt32LittleEndian(player), foes.Select(one => one.Pokemon).ToList(), mine);
        }
        // The one caught is already in the team or in a box when the map is back.
        else if (watch.Fighting && await KalosPiece(socket, "DllField", cancellation).ConfigureAwait(false) != 0 && watch.Settled() &&
                 await ReadOwned(socket, game, save, partyHeader, cancellation).ConfigureAwait(false) is { } owned &&
                 await SavedTime(socket, save, cancellation).ConfigureAwait(false) is { } saved)
        {
            watch.End(owned, permadeath ? null : saved);
            stats.Save();
        }
    }

    // The time played, in seconds, when the game was last saved: it only changes then.
    private static async Task<int?> SavedTime(GameLink socket, uint save, CancellationToken cancellation) =>
        await Request(socket, ReadMemoryRequest, save + KalosSavedTime, 4, cancellation).ConfigureAwait(false) is { Length: 4 } data
            ? ReadUInt16LittleEndian(data) * 3600 + data[2] * 60 + data[3] : null;

    // Everybody in the team and in the boxes. Null: it could not be read whole.
    private static async Task<HashSet<(uint, uint)>?> ReadOwned(GameLink socket, Game game, uint save, byte[] partyHeader, CancellationToken cancellation)
    {
        if (await ReadTeam(socket, partyHeader, cancellation).ConfigureAwait(false) is not { } team) return null;
        var owned = team.Select(PokemonShowdownExport.ReadPokemon).Select(one => (one.EncryptionConstant, one.PID)).ToHashSet();
        for (int box = 0; box < BoxCount; box++)
        {
            var data = await Request(socket, ReadMemoryRequest, save + game.BoxesOffset + (uint)(box * AzaharDeadItems.BoxLength), AzaharDeadItems.BoxLength, cancellation).ConfigureAwait(false);
            if (data is not { Length: AzaharDeadItems.BoxLength }) return null;
            for (int slot = 0; slot < AzaharDeadItems.Slots; slot++)
            {
                var record = data.AsSpan(slot * StoredSize, StoredSize);
                if (ReadUInt32LittleEndian(record) == 0 && ReadUInt16LittleEndian(record[8..]) == 0) continue;
                var pokemon = new PK6(record.ToArray());
                if (pokemon.ChecksumValid) owned.Add((pokemon.EncryptionConstant, pokemon.PID));
            }
        }
        return owned;
    }
}
