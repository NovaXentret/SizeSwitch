package app.sizeswitch;

import java.io.ByteArrayOutputStream;
import java.io.DataOutputStream;
import java.io.IOException;
import java.net.InetAddress;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;

/** The small part of multicast DNS that OSCQuery needs: ask for services, and answer for our own. */
final class Dns {
    static final String JSON = "_oscjson._tcp.local", UDP = "_osc._udp.local";
    static final class Service { String name; String type; int port; long ttl; }
    static final class Packet { boolean response; int id; List<String> questions = new ArrayList<>(); List<Service> services = new ArrayList<>(); }

    private static void name(DataOutputStream o, String n) throws IOException {
        for (String l : n.split("\\.")) { byte[] b = l.getBytes(StandardCharsets.UTF_8); o.writeByte(b.length); o.write(b); }
        o.writeByte(0);
    }
    private static byte[] nameBytes(String n) throws IOException {
        ByteArrayOutputStream b = new ByteArrayOutputStream(); name(new DataOutputStream(b), n); return b.toByteArray();
    }

    static byte[] query(int id, String... names) throws IOException {
        ByteArrayOutputStream b = new ByteArrayOutputStream(); DataOutputStream o = new DataOutputStream(b);
        for (int v : new int[]{id, 0, names.length, 0, 0, 0}) o.writeShort(v);
        for (String n : names) { name(o, n); o.writeShort(12); o.writeShort(1); } // PTR, IN
        return b.toByteArray();
    }

    /** A complete answer for one service: PTR, then SRV, TXT and the address it lives at. */
    static byte[] answer(String instance, String type, int port, InetAddress ip, int ttl) throws IOException {
        String full = instance + "." + type, host = instance + ".local";
        ByteArrayOutputStream b = new ByteArrayOutputStream(); DataOutputStream o = new DataOutputStream(b);
        for (int v : new int[]{0, 0x8400, 0, 1, 0, 3}) o.writeShort(v);
        record(o, type, 12, ttl, nameBytes(full));
        ByteArrayOutputStream s = new ByteArrayOutputStream(); DataOutputStream so = new DataOutputStream(s);
        so.writeShort(0); so.writeShort(0); so.writeShort(port); name(so, host);
        record(o, full, 33, ttl, s.toByteArray());
        record(o, full, 16, ttl, "\ttxtvers=1".getBytes(StandardCharsets.US_ASCII));
        record(o, host, 1, ttl, ip.getAddress());
        return b.toByteArray();
    }
    private static void record(DataOutputStream o, String n, int type, int ttl, byte[] data) throws IOException {
        name(o, n); o.writeShort(type); o.writeShort(1); o.writeInt(ttl); o.writeShort(data.length); o.write(data);
    }

    private static int u16(byte[] d, int i) { return (d[i] & 255) << 8 | d[i + 1] & 255; }
    private static int skip(byte[] d, int i) {
        while (true) { int n = d[i] & 255; if (n == 0) return i + 1; if (n >= 192) return i + 2; i += n + 1; }
    }
    private static String readName(byte[] d, int i) {
        StringBuilder s = new StringBuilder(); int hops = 0;
        while (true) {
            int n = d[i] & 255;
            if (n == 0) return s.toString();
            if (n >= 192) { if (++hops > 20) throw new IllegalArgumentException(); i = (n & 63) << 8 | d[i + 1] & 255; continue; }
            if (s.length() > 0) s.append('.');
            s.append(new String(d, i + 1, n, StandardCharsets.UTF_8)); i += n + 1;
        }
    }

    /** Throws on malformed packets, which callers ignore. */
    static Packet parse(byte[] d, int len) {
        Packet p = new Packet(); p.response = (d[2] & 0x80) != 0; p.id = u16(d, 0);
        int i = 12, records = u16(d, 6) + u16(d, 8) + u16(d, 10);
        for (int q = u16(d, 4); q > 0; q--) { p.questions.add(readName(d, i)); i = skip(d, i) + 4; }
        for (; records > 0 && i < len; records--) {
            String n = readName(d, i); i = skip(d, i);
            int type = u16(d, i), size = u16(d, i + 8); long ttl = (long) u16(d, i + 4) << 16 | u16(d, i + 6); i += 10;
            if (type == 33) for (String t : new String[]{JSON, UDP}) if (n.endsWith("." + t)) {
                Service s = new Service(); s.name = n.substring(0, n.length() - t.length() - 1); s.type = t; s.port = u16(d, i + 4); s.ttl = ttl; p.services.add(s);
            }
            i += size;
        }
        return p;
    }
}
