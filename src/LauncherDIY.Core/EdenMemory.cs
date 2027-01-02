using System.Diagnostics;
using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// The memory of Leyendas Pokémon: Arceus 1.1.1 inside Eden (or another emulator of its family), read and written from outside: the emulator has no way to ask for it.
// It keeps the whole memory of the console in a row, so once the program of the game is found, every pointer of the game leads to its place.
internal sealed class EdenMemory : IDisposable
{
    private const int Commited = 0x1000, Shared = 0x40000;
    // The start of its program, with where the rest of it is: no other version has the same one.
    private static readonly byte[] Program = Convert.FromHexString("00000000080000004D4F4430E0062704F8DF2804800E350480C79F03BC2CB303");
    // In the program: a word that holds the address of another one, and that other one. With them it is known where the console put it.
    private const long Known = 0x401A018, Target = 0x378A8E0;
    // Who has everything that is saved.
    private const long Saved = 0x42BA6B0;

    private readonly IntPtr process;
    private long arena, program;

    private EdenMemory(IntPtr process) => this.process = process;

    public static EdenMemory? Open(int processId)
    {
        // Query, operation, read, write and stop.
        var process = MelonMemory.OpenProcess(0x0400 | 0x0008 | 0x0010 | 0x0020 | GameFreeze.SuspendResume, false, processId);
        return process == IntPtr.Zero ? null : new EdenMemory(process);
    }

    public bool Found => program != 0;

    // Looks for it, or makes sure that it is still there.
    public bool Find()
    {
        if (program != 0 && Here(arena + program)) return true;
        (arena, program) = (0, 0);
        long address = 0;
        while (MelonMemory.VirtualQueryEx(process, (nint)address, out var region, Marshal.SizeOf<MelonMemory.Region>()) != 0)
        {
            if (region.State == Commited && region.Type == Shared && (region.Protection & 0x101) == 0 && Here(region.Base))
            {
                var word = new byte[8];
                if (Raw(region.Base + Known, word) && ReadInt64LittleEndian(word) - Target is > 0 and var place && (place & 0xFFF) == 0)
                {
                    (arena, program) = (region.Base - place, place);
                    return true;
                }
            }
            if (region.Base + region.Length <= address) break;
            address = region.Base + region.Length;
        }
        return false;
    }

    private bool Here(long at)
    {
        Span<byte> found = stackalloc byte[Program.Length];
        return Raw(at, found) && found.SequenceEqual(Program);
    }

    private bool Raw(long at, Span<byte> data) => MelonMemory.ReadProcessMemory(process, (nint)at, ref MemoryMarshal.GetReference(data), data.Length, out var read) && read == data.Length;

    // The addresses of the console have 39 bits at most.
    private static bool Inside(long address, int length) => address >= 0x1000 && address + length < 1L << 39;

    public byte[]? Read(long address, int length)
    {
        var data = new byte[length];
        return program != 0 && Inside(address, length) && Raw(arena + address, data) ? data : null;
    }

    public long Pointer(long address) => Read(address, 8) is { } data && ReadInt64LittleEndian(data) is var pointer && Inside(pointer, 8) ? pointer : 0;

    public bool Write(long address, ReadOnlySpan<byte> data) =>
        program != 0 && Inside(address, data.Length) && MelonMemory.WriteProcessMemory(process, (nint)(arena + address), ref MemoryMarshal.GetReference(data), data.Length, out var written) && written == data.Length;

    // A word of the program, which is always in the same place.
    public long Word(long offset) => program == 0 ? 0 : Pointer(program + offset);

    // Each part of what is saved is an object of its own, and this is where the list has it. 0: there is no game yet.
    public long Part(int offset) => Word(Saved) is > 0 and var list ? Pointer(list + offset) : 0;

    public bool? WhileStopped(Func<bool> work) => GameFreeze.WhileStopped(process, work);

    public void Dispose() => MelonMemory.CloseHandle(process);

    // Those of its family have several names.
    public static IReadOnlyList<int> Running()
    {
        var found = new List<int>();
        foreach (var one in Process.GetProcesses())
            using (one)
            {
                try
                {
                    if (one.ProcessName.Contains("eden", StringComparison.OrdinalIgnoreCase) && one.MainWindowHandle != IntPtr.Zero) found.Add(one.Id);
                }
                catch (InvalidOperationException) { }
            }
        return found;
    }
}
