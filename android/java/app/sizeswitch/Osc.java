package app.sizeswitch;

import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;

/** Just enough OSC for VRChat: one argument per message, and bundles. */
final class Osc {
    interface Handler { void got(String address, Object value); }

    private static int pad(int n) { return (n + 4) & ~3; }

    static byte[] message(String address, Object v) {
        byte[] a = address.getBytes(StandardCharsets.US_ASCII);
        boolean f = v instanceof Number;
        ByteBuffer b = ByteBuffer.allocate(pad(a.length) + (f ? 8 : 4));
        b.put(a).position(pad(a.length));
        b.put((byte) ',').put((byte) (f ? 'f' : (Boolean) v ? 'T' : 'F')).put((byte) 0).put((byte) 0);
        if (f) b.putFloat(((Number) v).floatValue());
        return b.array();
    }

    private static String str(ByteBuffer b, int end) {
        int s = b.position(), i = s;
        while (i < end && b.get(i) != 0) i++;
        if (i >= end) throw new IllegalArgumentException();
        String r = new String(b.array(), s, i - s, StandardCharsets.UTF_8);
        b.position(Math.min(s + pad(i - s), b.limit()));
        return r;
    }

    static void read(byte[] data, int start, int len, Handler h) {
        ByteBuffer b = ByteBuffer.wrap(data); b.position(start);
        int end = start + len;
        String addr = str(b, end);
        if (addr.equals("#bundle")) {
            b.position(b.position() + 8);
            while (b.position() + 4 <= end) {
                int n = b.getInt(), p = b.position();
                if (n <= 0 || p + n > end) return;
                read(data, p, n, h);
                b.position(p + n);
            }
            return;
        }
        String tags = str(b, end);
        Object v = null;
        if (tags.length() > 1) switch (tags.charAt(1)) {
            case 'T': v = true; break;
            case 'F': v = false; break;
            case 'i': v = (double) b.getInt(); break;
            case 'f': v = (double) b.getFloat(); break;
            case 's': v = str(b, end); break;
            default: break;
        }
        h.got(addr, v);
    }
}
