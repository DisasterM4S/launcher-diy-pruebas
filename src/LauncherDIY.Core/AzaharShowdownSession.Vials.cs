using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

public static partial class AzaharShowdownSession
{
    // «Viales curativos» in SS Link, for Pokémon X and Y. There the game is only changed while the player is still, on the map or in
    // the bag and with nothing else going on, and everything at once (GameLink.Swap): anything in between, and it is left for later. Writing while a screen opens
    // or in the list of the team, however whole, makes the game hang.
    internal sealed class QuietVials(AzaharVials vials, AzaharMoveReminder? moves, IProgress<string> status)
    {
        private const string Field = "DllField", Bag = "DllBag", Title = "DllTitle", Battle = "DllBattle";
        private const uint PlaceOffset = 0x50;
        private int? count;
        private uint? heals;
        private bool healing, refilling, bag;
        private byte[]? place;

        public async Task LookAsync(GameLink socket, uint save, uint wrapper, uint party, CancellationToken cancellation)
        {
            Task<byte[]?> Read(uint address, int length) => Request(socket, ReadMemoryRequest, address, (uint)length, cancellation);
            // Each screen has a piece of its own, and there is none while one gives way to another.
            var pieces = await KalosPieceNames(socket, cancellation).ConfigureAwait(false);
            if (pieces.Contains(Title))
            {
                // Another save is going to be loaded: its Vials are not the ones from before.
                (count, heals, healing, refilling, bag, place) = (null, null, false, false, false, null);
                return;
            }
            if (healing && pieces.Contains(Battle))
            {
                // Whoever falls from here on has nothing to do with it.
                healing = false;
                status.Report("Vial · El combate ha empezado antes de curar a los demás.");
            }
            if (pieces is not [Field or Bag])
            {
                place = null;
                return;
            }

            uint medicine = save + AzaharVials.MedicineOffsetOf(true);
            var pocket = await Read(medicine, AzaharVials.MedicineLengthOf(true)).ConfigureAwait(false);
            var record = await Read(save + AzaharVials.HealRecordOffsetOf(true), 4).ConfigureAwait(false);
            var program = await Follow(socket, cancellation, KalosPieces).ConfigureAwait(false);
            var screen = program == 0 ? null : await Read(program + 0x88, 4).ConfigureAwait(false);
            var stands = await Read(wrapper + PlaceOffset, 12).ConfigureAwait(false);
            if (pocket is null || record is null || screen is null || stands is null) return;

            int left = vials.Count(pocket);
            uint times = ReadUInt32LittleEndian(record);
            // Only in the bag is one used: with fewer of them anywhere else, it is another moment of the game that has been loaded.
            if (left < count && (bag || pieces is [Bag])) healing = true;
            if (times > heals) refilling = true;
            (count, heals, bag) = (left, times, pieces is [Bag]);

            bool still = place is not null && place.AsSpan().SequenceEqual(stands);
            place = stands;
            if (!still) return;
            // Still in the same place and on the same screen when it is written.
            (uint, byte[], byte[])[] same = [(wrapper + PlaceOffset, stands, stands), (program + 0x88, screen, screen)];
            if (healing && await Healed(socket, party, cancellation).ConfigureAwait(false) is { } healed && socket.Swap([.. same, .. healed]))
            {
                healing = false;
                status.Report($"Vial · Equipo curado: PS, estado y PP. Quedan {left} de {vials.Charges}.");
            }
            if (!refilling) return;
            var full = pocket.ToArray();
            int entry = vials.Refill(full);
            if (entry < 0) refilling = false;
            else if (socket.Swap([.. same, (medicine + (uint)entry, pocket[entry..(entry + 4)], full[entry..(entry + 4)])]))
            {
                (refilling, count) = (false, vials.Charges);
                status.Report($"Vial · Recargado en el Centro Pokémon: {vials.Charges} de {vials.Charges}.");
            }
        }

        // What has to change for the whole team to be healed. Null: it cannot be read now.
        private async Task<List<(uint, byte[], byte[])>?> Healed(GameLink socket, uint party, CancellationToken cancellation)
        {
            var header = await Request(socket, ReadMemoryRequest, party, 0x19, cancellation).ConfigureAwait(false);
            if (header is not { Length: 0x19 } || header[0x18] is < 1 or > 6) return null;
            var changes = new List<(uint, byte[], byte[])> { (party, header, header) };
            for (int slot = 0; slot < header[0x18]; slot++)
            {
                var pokemon = ReadUInt32LittleEndian(header.AsSpan(slot * 4));
                if (!IsHeapAddress(pokemon)) return null;
                var stored = await ReadPointer(socket, pokemon + 4, cancellation).ConfigureAwait(false);
                var stats = await ReadPointer(socket, pokemon + 0xC, cancellation).ConfigureAwait(false);
                var tail = stats == 0 ? 0 : await ReadPointer(socket, stats + 4, cancellation).ConfigureAwait(false);
                if (stored == 0 || tail == 0) return null;
                var data = await Request(socket, ReadMemoryRequest, stored, StoredSize, cancellation).ConfigureAwait(false);
                var more = await Request(socket, ReadMemoryRequest, tail, PokemonShowdownExport.PartyRecordSize - StoredSize, cancellation).ConfigureAwait(false);
                if (data is null || more is null) return null;
                byte[] before = [.. data, .. more], after = [.. before];
                if (!Closed(before)) return null;
                if (!AzaharVials.Heal(after, move => moves?.Find(move)?.PP)) continue;
                changes.Add((stored, data, after[..StoredSize]));
                changes.Add((tail, more, after[StoredSize..]));
            }
            return changes;
        }

        // While the game looks at a Pokémon its data are open, and read like this they make no sense.
        private static bool Closed(byte[] record)
        {
            PK6 pokemon = new(record.ToArray());
            return pokemon.ChecksumValid && pokemon.Species is > 0 and <= 721 && pokemon.Stat_Level is > 0 and <= 100 && pokemon.Stat_HPCurrent <= pokemon.Stat_HPMax &&
                   new[] { pokemon.Stat_HPMax, pokemon.Stat_ATK, pokemon.Stat_DEF, pokemon.Stat_SPA, pokemon.Stat_SPD, pokemon.Stat_SPE }.All(stat => stat is > 0 and < 1000);
        }
    }
}
