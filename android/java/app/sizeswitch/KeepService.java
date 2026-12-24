package app.sizeswitch;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.graphics.drawable.Icon;
import android.net.wifi.WifiManager;
import android.os.Build;
import android.os.IBinder;
import android.os.PowerManager;

/** Keeps the avatar's menu working while the phone is locked or another app is open. */
public class KeepService extends Service {
    static final String STOP = "stop";
    private PowerManager.WakeLock awake; private WifiManager.WifiLock wifi;

    static void set(Context c, boolean on) {
        Intent i = new Intent(c, KeepService.class);
        if (on) c.startForegroundService(i); else c.stopService(i);
    }

    @Override public int onStartCommand(Intent in, int flags, int id) {
        NotificationManager nm = getSystemService(NotificationManager.class);
        NotificationChannel ch = new NotificationChannel("running", "Running in the background", NotificationManager.IMPORTANCE_LOW); ch.setShowBadge(false);
        nm.createNotificationChannel(ch);
        PendingIntent open = PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        PendingIntent stop = PendingIntent.getService(this, 1, new Intent(this, KeepService.class).setAction(STOP), PendingIntent.FLAG_IMMUTABLE);
        Notification n = new Notification.Builder(this, "running").setSmallIcon(R.drawable.ic_note).setColor(0xFF8B5CF6)
                .setContentTitle("SizeSwitch is running").setContentText("Your avatar's size menu will keep working.")
                .setContentIntent(open).setOngoing(true).addAction(new Notification.Action.Builder(Icon.createWithResource(this, R.drawable.ic_note), "Stop", stop).build()).build();
        if (Build.VERSION.SDK_INT >= 29) startForeground(1, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE); else startForeground(1, n);
        if (in != null && STOP.equals(in.getAction())) { stopSelf(); return START_NOT_STICKY; }
        Engine.get(this).hold(false, true);
        if (awake == null) {
            awake = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "SizeSwitch:running"); awake.acquire();
            wifi = ((WifiManager) getApplicationContext().getSystemService(WIFI_SERVICE)).createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "SizeSwitch:running"); wifi.acquire();
        }
        return START_STICKY;
    }
    @Override public void onDestroy() {
        if (awake != null) { awake.release(); awake = null; } if (wifi != null) { wifi.release(); wifi = null; }
        Engine.get(this).hold(false, false);
        super.onDestroy();
    }
    @Override public IBinder onBind(Intent i) { return null; }
}
