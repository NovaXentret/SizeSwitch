package app.sizeswitch;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** Small JSON reader, so this part can also be tested off the phone. Objects are Maps, arrays Lists, numbers Doubles. */
final class Json {
    private final String s; private int i;
    private Json(String s) { this.s = s; }
    static Object parse(String text) { Json j = new Json(text); return j.value(); }
    private void ws() { while (i < s.length() && s.charAt(i) <= ' ') i++; }
    private Object value() {
        ws(); char c = s.charAt(i);
        if (c == '{') {
            Map<String, Object> m = new LinkedHashMap<>(); i++; ws();
            if (s.charAt(i) == '}') { i++; return m; }
            while (true) {
                ws(); String k = str(); ws(); if (s.charAt(i++) != ':') throw new IllegalArgumentException();
                m.put(k, value()); ws(); char e = s.charAt(i++);
                if (e == '}') return m; if (e != ',') throw new IllegalArgumentException();
            }
        }
        if (c == '[') {
            List<Object> l = new ArrayList<>(); i++; ws();
            if (s.charAt(i) == ']') { i++; return l; }
            while (true) { l.add(value()); ws(); char e = s.charAt(i++); if (e == ']') return l; if (e != ',') throw new IllegalArgumentException(); }
        }
        if (c == '"') return str();
        int a = i; while (i < s.length() && ",]} \r\n\t".indexOf(s.charAt(i)) < 0) i++;
        String w = s.substring(a, i);
        return w.equals("true") ? Boolean.TRUE : w.equals("false") ? Boolean.FALSE : w.equals("null") ? null : (Object) Double.valueOf(w);
    }
    private String str() {
        if (s.charAt(i++) != '"') throw new IllegalArgumentException();
        StringBuilder b = new StringBuilder();
        while (true) {
            char c = s.charAt(i++);
            if (c == '"') return b.toString();
            if (c != '\\') { b.append(c); continue; }
            c = s.charAt(i++);
            if (c == 'u') { b.append((char) Integer.parseInt(s.substring(i, i + 4), 16)); i += 4; }
            else b.append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c);
        }
    }
}
