using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

public static partial class AzaharShowdownSession
{
    // How the game that is running is asked, with the requests of the RPC server of Azahar.
    internal abstract class GameLink : IDisposable
    {
        // Whether the game can also be changed at any time.
        public abstract bool Writes { get; }
        // Whether there is somebody to answer for this emulator.
        public abstract bool Ready(int processId);
        // Null: no answer.
        public abstract Task<byte[]?> AskAsync(uint kind, byte[] payload, CancellationToken cancellation);
        // Everything at once, and only if it is still as it was (SsLinkMemory.Swap).
        public virtual bool Swap(IReadOnlyList<(uint Address, byte[] Before, byte[] After)> changes) => false;
        public abstract void Dispose();
    }

    private sealed class RpcLink : GameLink
    {
        private readonly UdpClient socket = new();

        public RpcLink() => socket.Connect(IPAddress.Loopback, Port);

        public override bool Writes => true;
        public override bool Ready(int processId) => OwnsRpcPort(processId);
        public override Task<byte[]?> AskAsync(uint kind, byte[] payload, CancellationToken cancellation) => Ask(socket, kind, payload, cancellation);
        public override void Dispose() => socket.Dispose();
    }

    // SS Link has no RPC server: the same questions are answered with what there is in its memory.
    internal sealed class SsLinkGame(string romPath, Func<int?>? running = null, Func<bool>? playing = null, bool swaps = false) : GameLink
    {
        private const int ListRow = 20;
        // Looking for the game goes through hundreds of megabytes.
        private static readonly TimeSpan Between = TimeSpan.FromSeconds(1.5);

        private readonly ulong? title = SsLinkApp.Plays(romPath) ? AzaharSaves.ReadTitleId(romPath) : null;
        private readonly Stopwatch looked = new();
        private SsLinkMemory? memory;
        private int process;

        public override bool Writes => false;
        public override bool Ready(int processId) => true;

        // In SS Link another game can be chosen without closing it: only this one counts.
        public bool Attach()
        {
            if (title is null) return false;
            if (memory is not null && memory.Holds()) return true;
            if (looked.IsRunning && looked.Elapsed < Between) return false;
            looked.Restart();
            Close();
            if ((running ?? (() => SsLinkMemory.Running()))() is not { } id || !(playing ?? (() => SsLinkApp.IsPlaying(romPath)))()) return false;
            memory = SsLinkMemory.Open(id, PokemonY.RevisionAnchor, PokemonY.RevisionSignature, swaps);
            process = id;
            if (memory?.Find() == true) return true;
            Close();
            return false;
        }

        public override Task<byte[]?> AskAsync(uint kind, byte[] payload, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return Task.FromResult(kind switch
            {
                ProcessListRequest => List(),
                SelectProcessRequest => [],
                ReadMemoryRequest => memory?.Read(ReadUInt32LittleEndian(payload), ReadInt32LittleEndian(payload.AsSpan(4))),
                _ => null,
            });
        }

        public override bool Swap(IReadOnlyList<(uint Address, byte[] Before, byte[] After)> changes) => swaps && memory?.Swap(changes) == true;

        // Each game opens another process: its number tells one from the next.
        private byte[] List()
        {
            if (!Attach()) return new byte[4];
            var list = new byte[4 + ListRow];
            WriteUInt32LittleEndian(list, 1);
            WriteUInt32LittleEndian(list.AsSpan(4), (uint)process);
            WriteUInt64LittleEndian(list.AsSpan(8), title!.Value);
            return list;
        }

        private void Close()
        {
            memory?.Dispose();
            memory = null;
        }

        public override void Dispose() => Close();
    }
}
