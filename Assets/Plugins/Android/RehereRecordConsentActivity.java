package com.iwatsuki.rehere;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.media.projection.MediaProjectionManager;
import android.os.Build;
import android.os.Bundle;

/** Invisible activity that shows the system's screen-capture consent dialog and hands the result to the service. */
public class RehereRecordConsentActivity extends Activity {
    private static final int REQUEST_CAPTURE = 1;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        MediaProjectionManager manager = (MediaProjectionManager) getSystemService(Context.MEDIA_PROJECTION_SERVICE);
        startActivityForResult(manager.createScreenCaptureIntent(), REQUEST_CAPTURE);
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == REQUEST_CAPTURE && resultCode == Activity.RESULT_OK && data != null) {
            Intent service = new Intent(this, RehereRecorderService.class);
            service.setAction(RehereRecorderService.ACTION_START);
            service.putExtra(RehereRecorderService.EXTRA_RESULT_CODE, resultCode);
            service.putExtra(RehereRecorderService.EXTRA_DATA, data);
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(service);
            else startService(service);
        } else {
            RehereScreenRecorder.finished("cancelled: the screen capture was not allowed");
        }
        finish();
    }
}
