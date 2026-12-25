package app.sizeswitch;

import android.content.Context;
import android.content.res.ColorStateList;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.ColorFilter;
import android.graphics.Paint;
import android.graphics.PixelFormat;
import android.graphics.Rect;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.graphics.drawable.StateListDrawable;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.inputmethod.EditorInfo;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Colors and building blocks, matching the PC app. */
final class Ui {
    static final int TEXT = 0xFFF5F3FC, DIM = 0xFFC8C4DC, ACCENT = 0xFF8B5CF6, ACCENT2 = 0xFF6D4AEC, FIELD = 0xFF1F1D3A, GOOD = 0xFF86EFA0, WAIT = 0xFFFFC460, BAD = 0xFFFFA096;
    final Context c; final float d;
    Ui(Context c) { this.c = c; d = c.getResources().getDisplayMetrics().density; }
    int dp(float v) { return Math.round(v * d); }

    GradientDrawable box(int fill, int stroke, float radius) { GradientDrawable g = new GradientDrawable(); g.setColor(fill); g.setCornerRadius(dp(radius)); if (stroke != 0) g.setStroke(Math.max(1, dp(1)), stroke); return g; }
    private Drawable touch(Drawable shape, float radius) { return new RippleDrawable(ColorStateList.valueOf(0x40FFFFFF), shape, box(0xFFFFFFFF, 0, radius)); }

    TextView text(String s, float sp, int color, boolean bold) { TextView t = new TextView(c); t.setText(s); t.setTextSize(sp); t.setTextColor(color); if (bold) t.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL)); return t; }
    TextView title(String s) { TextView t = text(s, 16, TEXT, true); if (android.os.Build.VERSION.SDK_INT >= 28) t.setAccessibilityHeading(true); return t; }

    Button button(String s, boolean primary) { Button b = new Button(c); b.setAllCaps(false); b.setText(s); b.setTextSize(15); b.setStateListAnimator(null); b.setMinHeight(dp(48)); b.setMinimumHeight(dp(48)); b.setMinWidth(0); b.setMinimumWidth(0); b.setPadding(dp(8), 0, dp(8), 0); b.setMaxLines(2); paint(b, primary);
        // Lights up when a controller or mouse points at it.
        StateListDrawable s2 = new StateListDrawable(); s2.addState(new int[]{android.R.attr.state_hovered}, box(0x2EFFFFFF, 0x80FFFFFF, 12)); b.setForeground(s2); return b; }
    void paint(Button b, boolean primary) {
        GradientDrawable g;
        if (primary) { g = new GradientDrawable(GradientDrawable.Orientation.LEFT_RIGHT, new int[]{ACCENT, ACCENT2}); g.setCornerRadius(dp(12)); } else g = box(0x1FFFFFFF, 0x2EFFFFFF, 12);
        b.setBackground(touch(g, 12)); b.setTextColor(TEXT); b.setTypeface(Typeface.create(primary ? "sans-serif-medium" : "sans-serif", Typeface.NORMAL));
    }
    EditText field(String hint, String label) {
        EditText e = new EditText(c); e.setHint(hint); e.setHintTextColor(0xFF9A95B8); e.setTextColor(TEXT); e.setTextSize(17); e.setSingleLine(true); e.setPadding(dp(14), 0, dp(14), 0); e.setMinHeight(dp(50)); e.setContentDescription(label);
        e.setImeOptions(EditorInfo.IME_ACTION_DONE); e.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS); e.setBackground(box(FIELD, 0x38FFFFFF, 12));
        return e;
    }
    /** A box that opens the number keypad. Both . and , work as the decimal point, since keypads differ by country. */
    EditText number(String label, boolean last) {
        EditText e = field("0", label); e.setKeyListener(android.text.method.DigitsKeyListener.getInstance("0123456789.,")); e.setRawInputType(InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_FLAG_DECIMAL);
        e.setImeOptions(last ? EditorInfo.IME_ACTION_DONE : EditorInfo.IME_ACTION_NEXT); e.setSelectAllOnFocus(true); return e;
    }
    LinearLayout captioned(String caption, View v) { return column(text(caption, 13, DIM, false), with(v, wide(0, 4))); }
    LinearLayout row(View... v) { LinearLayout l = new LinearLayout(c); l.setGravity(Gravity.CENTER_VERTICAL); for (View x : v) l.addView(x); return l; }
    LinearLayout card(View... v) { LinearLayout l = column(v); l.setPadding(dp(16), dp(14), dp(16), dp(16)); l.setBackground(box(0x73120F26, 0x24FFFFFF, 18)); l.setLayoutParams(wide(0, 12)); return l; }
    LinearLayout column(View... v) { LinearLayout l = new LinearLayout(c); l.setOrientation(LinearLayout.VERTICAL); for (View x : v) l.addView(x); return l; }
    LinearLayout.LayoutParams wide(float left, float top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT); p.setMargins(dp(left), dp(top), 0, 0); return p; }
    LinearLayout.LayoutParams share(float left) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1); p.leftMargin = dp(left); return p; }
    <T extends View> T with(T v, ViewGroup.LayoutParams p) { v.setLayoutParams(p); return v; }

    /** The same soft mesh of violet, blue and magenta as the PC app, drawn small and stretched. */
    static final class Mesh extends Drawable {
        private static final float[][] B = {{.05f, 0, .75f, .36f, 112, 60, 235, .85f}, {1.05f, .24f, .6f, .3f, 46, 74, 214, .7f}, {.1f, .7f, .6f, .3f, 54, 34, 150, .6f}, {.95f, 1.02f, .75f, .26f, 190, 62, 150, .55f}};
        private final Bitmap small = Bitmap.createBitmap(90, 180, Bitmap.Config.ARGB_8888); private final Paint p = new Paint(Paint.FILTER_BITMAP_FLAG | Paint.DITHER_FLAG);
        Mesh() {
            int w = small.getWidth(), h = small.getHeight(); int[] px = new int[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
                float r = 14, g = 13, b = 30;
                for (float[] k : B) { float dx = (x / (float) w - k[0]) / k[2], dy = (y / (float) h - k[1]) / k[3], a = (float) Math.exp(-dx * dx - dy * dy) * k[7]; r += (k[4] - r) * a; g += (k[5] - g) * a; b += (k[6] - b) * a; }
                px[y * w + x] = 0xFF000000 | (int) r << 16 | (int) g << 8 | (int) b;
            }
            small.setPixels(px, 0, w, 0, 0, w, h);
        }
        @Override public void draw(Canvas c) { c.drawBitmap(small, new Rect(1, 1, small.getWidth() - 1, small.getHeight() - 1), getBounds(), p); }
        @Override public void setAlpha(int a) { }
        @Override public void setColorFilter(ColorFilter f) { }
        @Override public int getOpacity() { return PixelFormat.OPAQUE; }
    }
}
