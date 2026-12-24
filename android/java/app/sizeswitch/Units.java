package app.sizeswitch;

import java.util.Locale;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Parsing and showing heights. Meters is always the stored value. Matches the PC app. */
final class Units {
    static final double M_PER_FT = 0.3048, MIN = 0.1, MAX = 100;
    private static final String N = "(\\d+(?:\\.\\d*)?|\\.\\d+)";
    private static final Pattern FT = Pattern.compile("^" + N + "\\s*(?:'|ft\\.?|feet|foot)?$");
    private static final Pattern FT_IN = Pattern.compile("^" + N + "\\s*(?:'|ft\\.?|feet|foot|\\s)\\s*" + N + "\\s*(?:\"|''|in\\.?|inch|inches)?$");
    private static final Pattern IN = Pattern.compile("^" + N + "\\s*(?:\"|''|in\\.?|inch|inches)$");
    private static final Pattern M = Pattern.compile("^" + N + "\\s*(m|cm|meters?|metres?)?$");

    private static String clean(String s) {
        return s.trim().toLowerCase(Locale.ROOT).replace('\u2019', '\'').replace('\u2018', '\'').replace('\u2032', '\'')
                .replace('\u201d', '"').replace('\u201c', '"').replace('\u2033', '"').replace(',', '.');
    }

    /** 10, 5'11, 5 11, 5 ft 11 in, 71in. Null if it can't be read. */
    static Double parseFeet(String text) {
        String s = clean(text);
        Matcher m = FT.matcher(s);
        if (m.matches()) return Double.parseDouble(m.group(1)) * M_PER_FT;
        m = IN.matcher(s);
        if (m.matches()) return Double.parseDouble(m.group(1)) / 12 * M_PER_FT;
        m = FT_IN.matcher(s);
        if (m.matches()) return (Double.parseDouble(m.group(1)) + Double.parseDouble(m.group(2)) / 12) * M_PER_FT;
        return null;
    }

    /** 3.05, 3.05m, 305cm. */
    static Double parseMeters(String text) {
        Matcher m = M.matcher(clean(text));
        if (!m.matches()) return null;
        double v = Double.parseDouble(m.group(1));
        return "cm".equals(m.group(2)) ? v / 100 : v;
    }

    private static String trim(double v, int digits) {
        String s = String.format(Locale.ROOT, "%." + digits + "f", v);
        return s.contains(".") ? s.replaceAll("0+$", "").replaceAll("\\.$", "") : s;
    }

    /** Feet and leftover inches as plain numbers, for the two boxes. */
    static String[] split(double m) {
        double inches = Math.round(m / M_PER_FT * 120) / 10.0, ft = Math.floor(inches / 12 + 1e-9);
        return new String[]{trim(ft, 0), trim(Math.max(0, inches - ft * 12), 1)};
    }
    /** What a number box holds: 0 when empty, null when it isn't a number. */
    static Double number(String s) {
        s = s.trim().replace(',', '.'); if (s.isEmpty()) return 0.0;
        return s.matches("\\d+(\\.\\d*)?|\\.\\d+") ? Double.valueOf(s) : null;
    }

    static String feet(double m) {
        double inches = Math.round(m / M_PER_FT * 120) / 10.0;
        double ft = Math.floor(inches / 12 + 1e-9);
        return trim(ft, 0) + "' " + trim(Math.max(0, inches - ft * 12), 1) + "\"";
    }
    static String feetShort(double m) {
        String f = feet(m);
        return f.endsWith("' 0\"") ? f.substring(0, f.length() - 4) + " ft" : f;
    }
    static String meters(double m) { return trim(m, 3); }
    static String meters2(double m) { return String.format(Locale.ROOT, "%.2f m", m); }
    static boolean inRange(double m) { return m >= MIN - 1e-9 && m <= MAX + 1e-9; }
}
