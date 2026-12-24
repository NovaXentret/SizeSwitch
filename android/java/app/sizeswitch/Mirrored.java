package app.sizeswitch;

/**
 * A setting that exists here and in the avatar's menu. Whoever changed it last wins, except that an avatar
 * loading in always takes the app's setting, since its own value is only a default. Same rules as the PC app.
 */
final class Mirrored {
    interface Sender { void send(String param, Object value); }
    private final String param; private final boolean bool; private final Sender out;
    private double value; private boolean matched = true; private int pushes; private long next;
    Runnable changed = () -> { };

    Mirrored(Sender out, String param, boolean bool, double value) { this.out = out; this.param = param; this.bool = bool; this.value = value; }
    private boolean same(double a, double b) { return Math.abs(a - b) < (bool ? 0.5 : 0.003); }
    private static long now() { return System.nanoTime() / 1000000; }

    synchronized double get() { return value; }
    void set(double v) {
        synchronized (this) { boolean s = same(v, value); value = v; if (s) return; }
        push(0);
    }
    synchronized void push(long delayMs) { matched = false; pushes = 4; next = now() + delayMs; }
    void got(Object v) {
        double n = v instanceof Boolean ? ((Boolean) v ? 1 : 0) : v instanceof Number ? ((Number) v).doubleValue() : Double.NaN;
        if (Double.isNaN(n)) return;
        synchronized (this) {
            if (same(n, value)) { matched = true; return; }
            if (!matched) return; // Ours hasn't landed yet, so this is the old value.
            value = n;
        }
        changed.run();
    }
    void tick() {
        double v;
        synchronized (this) {
            if (pushes == 0 || now() < next) return;
            if (matched && pushes < 4) { pushes = 0; return; }
            if (--pushes == 0) { matched = true; return; }
            next = now() + 1000; v = value;
        }
        send(v);
    }
    /** VRChat reports 0 until a value first changes, so this changes it and back to make it report the truth. */
    void nudge() { push(200); double v = get(); send(bool ? 1 - v : v > 0.5 ? v - 0.05 : v + 0.05); }
    private void send(double v) { out.send(param, bool ? (Object) (v > 0.5) : (Object) v); }
}
