package com.pianomr.midi;

import android.content.Context;
import android.media.midi.MidiDevice;
import android.media.midi.MidiDeviceInfo;
import android.media.midi.MidiManager;
import android.media.midi.MidiOutputPort;
import android.media.midi.MidiReceiver;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;

import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.ConcurrentLinkedQueue;

/**
 * Opens every MIDI device that sends data (a digital piano over USB) and queues its
 * channel messages for Unity. Unity calls poll() once per frame.
 * Messages are packed as status << 16 | data1 << 8 | data2.
 */
public final class MidiBridge {
    private static final String TAG = "PianoMR.Midi";

    // Each entry: { packed message, arrival time in System.nanoTime() }.
    private static final ConcurrentLinkedQueue<long[]> queue = new ConcurrentLinkedQueue<>();
    private static final List<MidiDevice> devices = new ArrayList<>();
    private static final List<MidiOutputPort> ports = new ArrayList<>();
    private static MidiManager manager;
    private static MidiManager.DeviceCallback callback;
    private static volatile String status = "Waiting for a MIDI device (connect the piano with USB)";

    private MidiBridge() {}

    public static void start(Context context) {
        manager = (MidiManager) context.getSystemService(Context.MIDI_SERVICE);
        if (manager == null) {
            status = "This device has no MIDI support";
            return;
        }
        final Handler handler = new Handler(Looper.getMainLooper());
        @SuppressWarnings("deprecation")
        MidiDeviceInfo[] infos = manager.getDevices();
        for (MidiDeviceInfo info : infos) open(info, handler);

        callback = new MidiManager.DeviceCallback() {
            @Override public void onDeviceAdded(MidiDeviceInfo info) { open(info, handler); }
            @Override public void onDeviceRemoved(MidiDeviceInfo info) {
                status = "Disconnected: " + nameOf(info);
                Log.i(TAG, status);
            }
        };
        manager.registerDeviceCallback(callback, handler);
    }

    public static void stop() {
        if (manager != null && callback != null) manager.unregisterDeviceCallback(callback);
        for (MidiOutputPort p : ports) { try { p.close(); } catch (Exception ignored) {} }
        for (MidiDevice d : devices) { try { d.close(); } catch (Exception ignored) {} }
        ports.clear();
        devices.clear();
        queue.clear();
    }

    /**
     * Returns the queued messages as pairs { message, nanoTime, message, nanoTime, ... }, or null
     * when there are none (avoids garbage every frame). The times let recordings keep the exact
     * timing instead of Unity's frame times.
     */
    public static long[] poll() {
        if (queue.isEmpty()) return null;
        ArrayList<long[]> out = new ArrayList<>();
        long[] m;
        while ((m = queue.poll()) != null) out.add(m);
        long[] result = new long[out.size() * 2];
        for (int i = 0; i < out.size(); i++) {
            result[i * 2] = out.get(i)[0];
            result[i * 2 + 1] = out.get(i)[1];
        }
        return result;
    }

    /** The clock the message times use, so Unity can convert them to its own clock. */
    public static long nowNanos() { return System.nanoTime(); }

    public static String getStatus() { return status; }

    private static void open(final MidiDeviceInfo info, Handler handler) {
        // An "output port" is a port the device sends data out of, which is what we read.
        if (info.getOutputPortCount() == 0) return;
        manager.openDevice(info, device -> {
            if (device == null) {
                status = "Could not open " + nameOf(info);
                Log.w(TAG, status);
                return;
            }
            MidiOutputPort port = device.openOutputPort(0);
            if (port == null) {
                status = "Could not open the port of " + nameOf(info);
                return;
            }
            port.connect(new Parser());
            devices.add(device);
            ports.add(port);
            status = "Connected: " + nameOf(info);
            Log.i(TAG, status);
        }, handler);
    }

    private static String nameOf(MidiDeviceInfo info) {
        Bundle p = info.getProperties();
        String name = p.getString(MidiDeviceInfo.PROPERTY_NAME);
        if (name == null) name = p.getString(MidiDeviceInfo.PROPERTY_PRODUCT);
        return name != null ? name : "MIDI device";
    }

    /** Splits a raw byte stream into channel messages, handling running status and SysEx. */
    private static final class Parser extends MidiReceiver {
        private int runningStatus;
        private final int[] data = new int[2];
        private int dataCount;
        private boolean inSysex;

        @Override
        public void onSend(byte[] msg, int offset, int count, long timestamp) {
            for (int i = offset; i < offset + count; i++) {
                int b = msg[i] & 0xFF;
                if (b >= 0xF8) continue;                 // realtime: clock, active sensing
                if (b >= 0x80) {
                    if (b >= 0xF0) {                     // system common / SysEx
                        inSysex = (b == 0xF0);
                        runningStatus = 0;
                    } else {
                        inSysex = false;
                        runningStatus = b;
                    }
                    dataCount = 0;
                    continue;
                }
                if (inSysex || runningStatus == 0) continue;
                data[dataCount++] = b;
                int type = runningStatus & 0xF0;
                int needed = (type == 0xC0 || type == 0xD0) ? 1 : 2;
                if (dataCount == needed) {
                    long time = timestamp > 0 ? timestamp : System.nanoTime();
                    queue.add(new long[] { (runningStatus << 16) | (data[0] << 8) | (needed == 2 ? data[1] : 0), time });
                    dataCount = 0;
                }
            }
        }
    }
}
