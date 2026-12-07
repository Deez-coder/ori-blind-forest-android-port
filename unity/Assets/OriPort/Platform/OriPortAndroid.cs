// OriPort platform layer. GPL-3.0-or-later.
// Android glue: reads where the launcher put the data pack, and hands the touch-controls state from
// OriGameActivity (Java static fields) to OriPortVirtualPad. Field IDs are looked up once; each poll is five
// JNI field reads and allocates nothing.
using System;
using UnityEngine;

public static class OriPortAndroid
{
#if UNITY_ANDROID && !UNITY_EDITOR
    const string ActivityClass = "com/oriport/android/OriGameActivity";
    static IntPtr s_class, s_buttons, s_lx, s_ly, s_rx, s_ry;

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
            s_rx = AndroidJNI.GetStaticFieldID(s_class, "sRX", "F");
            s_ry = AndroidJNI.GetStaticFieldID(s_class, "sRY", "F");

            IntPtr rootField = AndroidJNI.GetStaticFieldID(s_class, "sDataRoot", "Ljava/lang/String;");
            OriPortPaths.DataRoot = AndroidJNI.GetStaticStringField(s_class, rootField);
            IntPtr configField = AndroidJNI.GetStaticFieldID(s_class, "sConfigDir", "Ljava/lang/String;");
            OriPortPaths.ConfigDir = AndroidJNI.GetStaticStringField(s_class, configField);

            OriPortVirtualPad.PollTouch = Poll;
            Debug.Log($"[OriPort] data root {OriPortPaths.DataRoot}, config {OriPortPaths.ConfigDir}");
        }
        catch (Exception e)
        {
            Debug.LogError("[OriPort] Android glue failed: " + e);
        }
    }

    static void Poll()
    {
        int buttons = AndroidJNI.GetStaticIntField(s_class, s_buttons);
        var left = new Vector2(AndroidJNI.GetStaticFloatField(s_class, s_lx), AndroidJNI.GetStaticFloatField(s_class, s_ly));
        var right = new Vector2(AndroidJNI.GetStaticFloatField(s_class, s_rx), AndroidJNI.GetStaticFloatField(s_class, s_ry));
        OriPortVirtualPad.SetTouchState(buttons, left, right);
    }
#endif
}
