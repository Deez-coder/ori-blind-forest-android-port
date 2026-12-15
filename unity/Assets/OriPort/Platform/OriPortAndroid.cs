// OriPort platform layer. GPL-3.0-or-later.
// Android glue: reads where the launcher put the data pack, and hands the touch-controls state from
// OriGameActivity (Java static fields) to OriPortVirtualPad. Field IDs are looked up once; each poll is a few
// JNI field reads and allocates nothing.
using System;
using UnityEngine;

public static class OriPortAndroid
{
#if UNITY_ANDROID && !UNITY_EDITOR
    const string ActivityClass = "com/oriport/android/OriGameActivity";
    static IntPtr s_class, s_buttons, s_lx, s_ly, s_cx, s_cy, s_wheel, s_ui;
    static IntPtr s_pad, s_padButtons, s_padLX, s_padLY, s_padRX, s_padRY, s_padInUse, s_padLost, s_rumble, s_stats, s_screenRate;
    static readonly jvalue[] s_noArgs = new jvalue[0];
    static readonly jvalue[] s_rumbleArgs = new jvalue[2];
    static int s_lastUi = -1;
    static bool s_uiFailed;
    static int s_uiFails;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        try
        {
            IntPtr local = AndroidJNI.FindClass(ActivityClass);
            if (local == IntPtr.Zero) { AndroidJNI.ExceptionClear(); Debug.LogError("[OriPort] OriGameActivity not found"); return; }
            s_class = AndroidJNI.NewGlobalRef(local);
            AndroidJNI.DeleteLocalRef(local);
            s_buttons = AndroidJNI.GetStaticFieldID(s_class, "sButtons", "I");
            s_lx = AndroidJNI.GetStaticFieldID(s_class, "sLX", "F");
            s_ly = AndroidJNI.GetStaticFieldID(s_class, "sLY", "F");
            s_cx = AndroidJNI.GetStaticFieldID(s_class, "sCursorX", "F");
            s_cy = AndroidJNI.GetStaticFieldID(s_class, "sCursorY", "F");
            s_wheel = AndroidJNI.GetStaticFieldID(s_class, "sWheel", "F");
            s_ui = AndroidJNI.GetStaticFieldID(s_class, "sUi", "I");

            IntPtr rootField = AndroidJNI.GetStaticFieldID(s_class, "sDataRoot", "Ljava/lang/String;");
            OriPortPaths.DataRoot = AndroidJNI.GetStaticStringField(s_class, rootField);
            IntPtr configField = AndroidJNI.GetStaticFieldID(s_class, "sConfigDir", "Ljava/lang/String;");
            OriPortPaths.ConfigDir = AndroidJNI.GetStaticStringField(s_class, configField);

            local = AndroidJNI.FindClass("com/oriport/android/Gamepad");
            s_pad = AndroidJNI.NewGlobalRef(local);
            AndroidJNI.DeleteLocalRef(local);
            s_padButtons = AndroidJNI.GetStaticFieldID(s_pad, "sButtons", "I");
            s_padLX = AndroidJNI.GetStaticFieldID(s_pad, "sLX", "F");
            s_padLY = AndroidJNI.GetStaticFieldID(s_pad, "sLY", "F");
            s_padRX = AndroidJNI.GetStaticFieldID(s_pad, "sRX", "F");
            s_padRY = AndroidJNI.GetStaticFieldID(s_pad, "sRY", "F");
            s_padInUse = AndroidJNI.GetStaticFieldID(s_pad, "sInUse", "Z");
            s_padLost = AndroidJNI.GetStaticFieldID(s_pad, "sLost", "Z");
            s_rumble = AndroidJNI.GetStaticMethodID(s_pad, "rumble", "(FF)V");
            OriPortVirtualPad.Rumble = Rumble;
            s_stats = AndroidJNI.GetStaticMethodID(s_class, "stats", "()Ljava/lang/String;");
            OriPortPerfOverlay.PhoneStats = () => AndroidJNI.CallStaticStringMethod(s_class, s_stats, s_noArgs);

            s_screenRate = AndroidJNI.GetStaticFieldID(s_class, "sScreenRate", "F");
            OriPortFrameRate.ScreenRate = () => AndroidJNI.GetStaticFloatField(s_class, s_screenRate);

            IntPtr work = AndroidJNI.GetStaticFieldID(s_class, "sWorkUs", "I"), aim = AndroidJNI.GetStaticFieldID(s_class, "sTargetFps", "I");
            OriPortFrameRate.Worked = (us, fps) => { AndroidJNI.SetStaticIntField(s_class, aim, fps); AndroidJNI.SetStaticIntField(s_class, work, us); };
            OriPortVirtualPad.PollTouch = Poll;
            Debug.Log($"[OriPort] data root {OriPortPaths.DataRoot}, config {OriPortPaths.ConfigDir}");
        }
        catch (Exception e)
        {
            Debug.LogError("[OriPort] Android glue failed: " + e);
        }
    }

    static void Rumble(float low, float high)
    {
        s_rumbleArgs[0].f = low; s_rumbleArgs[1].f = high;
        AndroidJNI.CallStaticVoidMethod(s_pad, s_rumble, s_rumbleArgs);
    }

    static void Poll()
    {
        int buttons = AndroidJNI.GetStaticIntField(s_class, s_buttons);
        var left = new Vector2(AndroidJNI.GetStaticFloatField(s_class, s_lx), AndroidJNI.GetStaticFloatField(s_class, s_ly));
        OriPortVirtualPad.SetTouchState(buttons, left, Vector2.zero);
        OriPortVirtualPad.SetPadState(AndroidJNI.GetStaticIntField(s_pad, s_padButtons),
            new Vector2(AndroidJNI.GetStaticFloatField(s_pad, s_padLX), AndroidJNI.GetStaticFloatField(s_pad, s_padLY)),
            new Vector2(AndroidJNI.GetStaticFloatField(s_pad, s_padRX), AndroidJNI.GetStaticFloatField(s_pad, s_padRY)),
            AndroidJNI.GetStaticBooleanField(s_pad, s_padInUse), AndroidJNI.GetStaticBooleanField(s_pad, s_padLost));
        OriPortPointer.Set(buttons, new Vector2(AndroidJNI.GetStaticFloatField(s_class, s_cx), AndroidJNI.GetStaticFloatField(s_class, s_cy)),
            AndroidJNI.GetStaticFloatField(s_class, s_wheel));
        if (OriPortTouchUi.State == null) return;
        int ui;
        try { ui = OriPortTouchUi.State(); s_uiFails = 0; }
        catch (Exception e)
        {
            if (!s_uiFailed) { s_uiFailed = true; Debug.LogError("[OriPort] touch state: " + e); }
            // Half a second of nothing but failures: every button, rather than whichever happened to be there last.
            if (++s_uiFails < 30) return;
            ui = 1 | 0x7FF << 8;        // play, all of TouchLayout's buttons (OriPortTouchState)
        }
        if (ui == s_lastUi) return;
        AndroidJNI.SetStaticIntField(s_class, s_ui, ui);
        s_lastUi = ui;
    }
#endif
}
