import java.io.IOException;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.util.Arrays;

final class DiyPokemonDsBinary {
    private DiyPokemonDsBinary() { }

    static void hook(byte[] overlay, int base, int address, String expectedHex, int entry, int itcmEnd) throws IOException {
        int offset = address - base;
        byte[] expected = hex(expectedHex);
        if (!Arrays.equals(expected, Arrays.copyOfRange(overlay, offset, offset + expected.length))) {
            throw new IOException("Unexpected level cap hook at " + Integer.toHexString(address));
        }
        ByteBuffer patched = buffer(overlay);
        patched.putInt(offset, branch(address, itcmEnd + entry));
        if (expected.length == 6) {
            patched.putShort(offset + 4, (short)0x46C0);
        }
    }

    static int branch(int address, int destination) {
        int displacement = destination - address - 4;
        int first = 0xF000 | ((displacement >> 12) & 0x7FF);
        int last = 0xF800 | ((displacement >> 1) & 0x7FF);
        return first | (last << 16);
    }

    static void startingCandies(byte[] arm9, byte[] payload, int offset, int address,
                                int tableEntry, int original, int medicinePocket) throws IOException {
        ByteBuffer table = buffer(arm9);
        if (table.getInt(tableEntry) != original) {
            throw new IOException("Unexpected bag initializer");
        }
        // Wrap the save-table callback and keep the original initializer for temporary bags.
        byte[] routine = hex("10B5041C0000000001480249215010BD");
        System.arraycopy(routine, 0, payload, offset, routine.length);
        ByteBuffer data = buffer(payload);
        data.putInt(offset + 4, branch(address + 4, original & ~1));
        data.putInt(offset + 16, medicinePocket);
        data.putShort(offset + 20, (short)50);
        data.putShort(offset + 22, (short)999);
        table.putInt(tableEntry, address | 1);
    }

    // Black 2 and White 2 empty the bag again when a new game starts, so that call has to add the candies too.
    static void startingCandiesInSequels(byte[] newGame, boolean white, int address) throws IOException {
        final int call = 0x16, from = (white ? 0x021E8C20 : 0x021E8BE0) + call;
        ByteBuffer data = buffer(newGame);
        if (data.getInt(call) != branch(from, 0x02007FD8)) {
            throw new IOException("Unexpected new game routine");
        }
        data.putInt(call, branch(from, address));
    }

    static ByteBuffer buffer(byte[] data) {
        return ByteBuffer.wrap(data).order(ByteOrder.LITTLE_ENDIAN);
    }

    static byte[] hex(String value) {
        byte[] bytes = new byte[value.length() / 2];
        for (int i = 0; i < bytes.length; i++) {
            bytes[i] = (byte)Integer.parseInt(value.substring(i * 2, i * 2 + 2), 16);
        }
        return bytes;
    }
}
