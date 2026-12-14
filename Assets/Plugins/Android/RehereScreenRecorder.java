package com.iwatsuki.rehere;

import android.app.Activity;
import android.content.Intent;

/**
 * Entry point called from Unity (RehereAuraRecorder): records the screen with MediaProjection,
 * which on AURA includes the passthrough camera image, into Movies/Rehere.
 * Each recording needs the user's consent in the system dialog (RehereRecordConsentActivity).
 */
public final class RehereScreenRecorder {
    public static final String IDLE = "idle";
    public static final String REQUESTING = "requesting";
    public static final String RECORDING = "recording";

    static volatile String state = IDLE;
    static volatile String lastMessage = "";

    private RehereScreenRecorder() {}

    /** idle, requesting or recording. */
    public static String getState() { return state; }

    /** The last result for the log: where the file was saved, or why it failed. */
    public static String getLastMessage() { return lastMessage; }

    public static void toggle(Activity activity) {
        if (RECORDING.equals(state)) stop(activity);
        else if (IDLE.equals(state)) start(activity);
    }

    static void start(Activity activity) {
        state = REQUESTING;
        lastMessage = "";
        activity.startActivity(new Intent(activity, RehereRecordConsentActivity.class));
    }

    static void stop(Activity activity) {
        Intent intent = new Intent(activity, RehereRecorderService.class);
        intent.setAction(RehereRecorderService.ACTION_STOP);
        activity.startService(intent);
    }

    static void finished(String message) {
        lastMessage = message;
        state = IDLE;
    }
}
