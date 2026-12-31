using System.Diagnostics;
using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// The memory of Pokémon X and Y in SS Link, which plays them with an Azahar of its own, inside one of its processes and without
// the RPC server. SS Link changes the game while it is played: to write here too, the game is stopped for an instant (Swap).
internal sealed class SsLinkMemory : IDisposable
{
    internal const string Core = "azahar_libretro.dll";
    private const int Page = 0x1000, Entry = 8;
    // The table of the emulator says where each page of the game is, for its 4 GB.
    private const long TableLength = 0x100000L * Entry;
    // The memory of the console: 128 MB in the old one, 256 in the new one.
    private const long ConsoleLength = 0x08000000;

    private readonly IntPtr process;
    // The checks have the game in themselves, and nobody can stop and go on alone.
    private readonly bool own;
    // A piece of the game's code, which says where it is.
    private readonly uint anchor;
    private readonly byte[] signature;
    private long table;

    private SsLinkMemory(IntPtr process, bool own, uint anchor, byte[] signature) => (this.process, this.own, this.anchor, this.signature) = (process, own, anchor, signature);

    public static SsLinkMemory? Open(int processId, uint anchor, byte[] signature, bool writes = false)
    {
        // Query and read; and, only if it is going to be changed, write and stop it.
        var process = MelonMemory.OpenProcess(0x0400 | 0x0010 | (writes ? 0x0020 | 0x0008 | GameFreeze.SuspendResume : 0), false, processId);
        return process == IntPtr.Zero ? null : new SsLinkMemory(process, processId == Environment.ProcessId, anchor, signature);
    }

    // The process of SS Link with a 3DS game in it, or null. It opens another one for each game.
    public static int? Running(string program = SsLinkApp.Process)
    {
        foreach (var process in Process.GetProcessesByName(program))
            using (process)
            {
                try
                {
                    foreach (ProcessModule module in process.Modules)
                        using (module)
                            if (Core.Equals(module.ModuleName, StringComparison.OrdinalIgnoreCase)) return process.Id;
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { } // It has just closed, or it is not ours to look at.
            }
        return null;
    }

    // Looks for the game, or makes sure that it is still there.
    public bool Find()
    {
        if (table != 0 && Here()) return true;
        table = 0;
        var regions = new List<(long Start, long Length)>();
        long address = 0;
        while (MelonMemory.VirtualQueryEx(process, (nint)address, out var region, Marshal.SizeOf<MelonMemory.Region>()) != 0)
        {
            // In use, that can be read and written, and neither a guard page nor lent to the graphics card, which takes seconds to read.
            if (region.State == 0x1000 && (region.Protection & 0x700) == 0 && (region.Protection & 0xCC) != 0) regions.Add((region.Base, region.Length));
            if (region.Base + region.Length <= address) break;
            address = region.Base + region.Length;
        }
        var code = new HashSet<long>();
        foreach (var region in regions.Where(region => region.Length >= ConsoleLength))
            Look(region, signature.Length, piece =>
            {
                for (int from = 0; piece.Data.AsSpan(from, piece.Length - from).IndexOf(signature) is var at && at >= 0; from += at + 1) code.Add(piece.Start + from + at - (anchor & (Page - 1)));
            });
        if (code.Count == 0) return false;
        // The saved states of SS Link have the same code: the one being played is the one that the table points to.
        foreach (var region in regions.Where(region => region.Length >= TableLength))
        {
            Look(region, 0, piece =>
            {
                var entries = MemoryMarshal.Cast<byte, long>(piece.Data.AsSpan(0, piece.Length & -Entry));
                foreach (var page in code)
                    for (int from = 0; table == 0 && entries[from..].IndexOf(page) is var at && at >= 0; from += at + 1)
                    {
                        table = piece.Start + (from + at - anchor / Page) * Entry;
                        if (!IsTable(page) || !Here()) table = 0;
                    }
            });
            // Looking at itself, in the checks, it may have found what it was reading, which is already gone.
            if (Holds()) return true;
            table = 0;
        }
        return false;
    }

    public bool Holds() => table != 0 && Here();

    // Any other thing of the emulator may point to that page. In the table, the ones on both sides are there too, and the first one of all never is.
    private bool IsTable(long page)
    {
        // On the stack, like in Read and Write: in the checks, which look at themselves, what is left of them would pass for the table.
        Span<byte> around = stackalloc byte[3 * Entry], first = stackalloc byte[Entry];
        if (!Raw(table, first) || !Raw(table + (anchor / Page - 1) * Entry, around) || ReadInt64LittleEndian(first) != 0) return false;
        long before = ReadInt64LittleEndian(around), after = ReadInt64LittleEndian(around[(2 * Entry)..]);
        return before != 0 && after != 0 && (before - page) % Page == 0 && (after - page) % Page == 0;
    }

    private bool Here() => Read(anchor, signature.Length) is { } now && now.AsSpan().SequenceEqual(signature);

    private void Look((long Start, long Length) region, int overlap, Action<(byte[] Data, int Length, long Start)> look)
    {
        var data = new byte[1 << 20];
        for (long at = 0; at < region.Length; at += data.Length - overlap)
        {
            int wanted = (int)Math.Min(data.Length, region.Length - at);
            if (Raw(region.Start + at, data.AsSpan(0, wanted))) look((data, wanted, region.Start + at));
        }
        // In the checks, which look at themselves, it would later pass for the table.
        Array.Clear(data);
    }

    private bool Raw(long at, Span<byte> data) =>
        MelonMemory.ReadProcessMemory(process, (nint)at, ref MemoryMarshal.GetReference(data), data.Length, out var read) && read == data.Length;

    // Null: there is nothing there in the game, or not in one piece.
    public byte[]? Read(uint address, int length)
    {
        if (table == 0 || length <= 0 || address + (long)length > 0x100000000L) return null;
        long first = address / Page, last = (address + (long)length - 1) / Page;
        int bytes = (int)(last - first + 1) * Entry;
        Span<byte> entries = bytes <= 512 ? stackalloc byte[bytes] : new byte[bytes];
        if (!Raw(table + first * Entry, entries)) return null;
        var data = new byte[length];
        for (int at = 0; at < length;)
        {
            uint here = address + (uint)at;
            long page = ReadInt64LittleEndian(entries[(int)((here / Page - first) * Entry)..]);
            int inside = (int)(here % Page), size = Math.Min(Page - inside, length - at);
            if (page == 0 || !Raw(page + inside, data.AsSpan(at, size))) return null;
            at += size;
        }
        return data;
    }

    // Everything or nothing, and only if all of it is still as it was read: the game opens the data of a Pokémon in its own place
    // while it looks at it, and closes it again over whatever is there. What has to stay the same goes with the same thing twice.
    public bool Swap(IReadOnlyList<(uint Address, byte[] Before, byte[] After)> changes) =>
        changes.All(one => one.Before.Length == one.After.Length) && (own ? Put(changes) : GameFreeze.WhileStopped(process, () => Put(changes)) == true);

    private bool Put(IReadOnlyList<(uint Address, byte[] Before, byte[] After)> changes)
    {
        if (!Here() || !changes.All(one => Same(one.Address, one.Before))) return false;
        for (int i = 0; i < changes.Count; i++)
        {
            var (address, before, after) = changes[i];
            if (before.AsSpan().SequenceEqual(after) || Write(address, after) && Same(address, after)) continue;
            for (; i >= 0; i--) Write(changes[i].Address, changes[i].Before);
            return false;
        }
        return true;
    }

    private bool Same(uint address, byte[] data) => Read(address, data.Length) is { } now && now.AsSpan().SequenceEqual(data);

    private bool Write(uint address, byte[] data)
    {
        Span<byte> entry = stackalloc byte[Entry];
        for (int at = 0; at < data.Length;)
        {
            uint here = address + (uint)at;
            int inside = (int)(here % Page), size = Math.Min(Page - inside, data.Length - at);
            if (!Raw(table + here / Page * Entry, entry) || ReadInt64LittleEndian(entry) is not (not 0 and var page) ||
                !MelonMemory.WriteProcessMemory(process, (nint)(page + inside), in data[at], size, out var written) || written != size) return false;
            at += size;
        }
        return true;
    }

    public void Dispose() => MelonMemory.CloseHandle(process);
}
