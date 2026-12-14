package com.iwatsuki.rehere;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.Service;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.MediaRecorder;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.ParcelFileDescriptor;
import android.provider.MediaStore;
import android.util.DisplayMetrics;
import android.util.Log;
import android.view.Display;

import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

/**
 * Foreground service (type mediaProjection) that records the default display to an MP4 in Movies/Rehere.
 * Android 14 requires the projection to be obtained after startForeground and once per recording.
 */
public class RehereRecorderService extends Service {
    static final String ACTION_START = "com.iwatsuki.rehere.START";
    static final String ACTION_STOP = "com.iwatsuki.rehere.STOP";
    static final String EXTRA_RESULT_CODE = "resultCode";
    static final String EXTRA_DATA = "data";

    private static final String TAG = "Rehere";
    private static final String CHANNEL_ID = "rehere_recording";
    private static final int NOTIFICATION_ID = 7301;
    private static final int MAX_WIDTH = 1920;
    private static final int FRAME_RATE = 30;
    private static final int BIT_RATE = 12_000_000;
    private static final String FOLDER = Environment.DIRECTORY_MOVIES + "/Rehere";

    private MediaProjection projection;
    private VirtualDisplay display;
    private MediaRecorder recorder;
    private ParcelFileDescriptor output;
    private Uri outputUri;

    @Override
    public IBinder onBind(Intent intent) { return null; }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        String action = intent != null ? intent.getAction() : null;
        if (ACTION_START.equals(action)) {
            startForegroundNotification();
            try {
                begin(intent.getIntExtra(EXTRA_RESULT_CODE, 0), intent.getParcelableExtra(EXTRA_DATA));
            } catch (Exception e) {
                Log.e(TAG, "recording could not start", e);
                end("failed: " + e.getMessage(), false);
            }
        } else if (ACTION_STOP.equals(action)) {
            end(null, true);
        }
        return START_NOT_STICKY;
    }

    private void begin(int resultCode, Intent data) throws Exception {
        MediaProjectionManager manager = (MediaProjectionManager) getSystemService(Context.MEDIA_PROJECTION_SERVICE);
        projection = manager.getMediaProjection(resultCode, data);
        if (projection == null) throw new IllegalStateException("no media projection");
        projection.registerCallback(new MediaProjection.Callback() {
            @Override
            public void onStop() { end(null, true); } // stopped by the system (e.g. from the status bar)
        }, new Handler(Looper.getMainLooper()));

        // The size of the default display, scaled to at most 1920 wide, even numbers for the encoder
        DisplayMetrics metrics = new DisplayMetrics();
        Display defaultDisplay = ((DisplayManager) getSystemService(Context.DISPLAY_SERVICE)).getDisplay(Display.DEFAULT_DISPLAY);
        defaultDisplay.getRealMetrics(metrics);
        float scale = Math.min(1f, MAX_WIDTH / (float) metrics.widthPixels);
        int width = Math.round(metrics.widthPixels * scale) & ~1;
        int height = Math.round(metrics.heightPixels * scale) & ~1;

        String name = "Rehere_" + new SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(new Date()) + ".mp4";
        ContentValues values = new ContentValues();
        values.put(MediaStore.Video.Media.DISPLAY_NAME, name);
        values.put(MediaStore.Video.Media.MIME_TYPE, "video/mp4");
        values.put(MediaStore.Video.Media.RELATIVE_PATH, FOLDER);
        values.put(MediaStore.Video.Media.IS_PENDING, 1);
        ContentResolver resolver = getContentResolver();
        outputUri = resolver.insert(MediaStore.Video.Media.EXTERNAL_CONTENT_URI, values);
        if (outputUri == null) throw new IllegalStateException("could not create " + name);
        output = resolver.openFileDescriptor(outputUri, "w");

        recorder = Build.VERSION.SDK_INT >= Build.VERSION_CODES.S ? new MediaRecorder(this) : new MediaRecorder();
        recorder.setVideoSource(MediaRecorder.VideoSource.SURFACE);
        recorder.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4);
        recorder.setVideoEncoder(MediaRecorder.VideoEncoder.H264);
        recorder.setVideoSize(width, height);
        recorder.setVideoFrameRate(FRAME_RATE);
        recorder.setVideoEncodingBitRate(BIT_RATE);
        recorder.setOutputFile(output.getFileDescriptor());
        recorder.prepare();

        display = projection.createVirtualDisplay("Rehere", width, height, metrics.densityDpi,
                DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, recorder.getSurface(), null, null);
        recorder.start();
        RehereScreenRecorder.state = RehereScreenRecorder.RECORDING;
        Log.i(TAG, "recording " + width + "x" + height + " to " + FOLDER + "/" + name);
    }

    /** Stops and releases everything; the file is published to the gallery when it was recorded. */
    private synchronized void end(String failure, boolean keepFile) {
        if (projection == null && recorder == null && failure == null) return; // already ended
        boolean recorded = false;
        try {
            if (recorder != null) { recorder.stop(); recorded = true; }
        } catch (RuntimeException e) {
            Log.w(TAG, "the recording was too short to be saved", e);
        }
        if (recorder != null) { recorder.release(); recorder = null; }
        if (display != null) { display.release(); display = null; }
        if (projection != null) { MediaProjection p = projection; projection = null; p.stop(); }
        try {
            if (output != null) output.close();
        } catch (Exception ignored) { }
        output = null;

        String message = failure;
        if (outputUri != null) {
            if (recorded && keepFile) {
                ContentValues values = new ContentValues();
                values.put(MediaStore.Video.Media.IS_PENDING, 0);
                getContentResolver().update(outputUri, values, null, null);
                message = "saved: " + FOLDER;
            } else {
                getContentResolver().delete(outputUri, null, null);
                if (message == null) message = "failed: nothing was recorded";
            }
            outputUri = null;
        }
        RehereScreenRecorder.finished(message != null ? message : "stopped");
        stopForeground(true);
        stopSelf();
    }

    private void startForegroundNotification() {
        NotificationManager notifications = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
        Notification.Builder builder;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            notifications.createNotificationChannel(new NotificationChannel(CHANNEL_ID, "Rehere recording", NotificationManager.IMPORTANCE_LOW));
            builder = new Notification.Builder(this, CHANNEL_ID);
        } else {
            builder = new Notification.Builder(this);
        }
        Notification notification = builder
                .setContentTitle("Rehere")
                .setContentText("Recording the screen")
                .setSmallIcon(android.R.drawable.presence_video_online)
                .setOngoing(true)
                .build();
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            startForeground(NOTIFICATION_ID, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION);
        } else {
            startForeground(NOTIFICATION_ID, notification);
        }
    }

    @Override
    public void onDestroy() {
        end(null, true);
        super.onDestroy();
    }
}
