using UnityEngine;

// Lives in the "Hot" assembly: not compiled into the app; loaded at runtime from Hot.dll.bytes through HybridCLR.
// It is attached to a prefab inside an asset bundle, with a serialized field, like the game's MonoBehaviours will be.
public class HotSpinner : MonoBehaviour
{
    public int Speed = 1;
    public string Label = "default";
    int m_frames;

    void Awake() => Debug.Log($"[HCLR] HotSpinner.Awake: Speed={Speed} Label={Label} (expected 42 / from-bundle)");

    void Update()
    {
        transform.Rotate(0f, 0f, Speed * Time.deltaTime);
        if (++m_frames == 30) Debug.Log($"[HCLR] HotSpinner.Update ran 30 frames; generic test {Generic<string>.Echo("ok")}; PASS");
    }

    static class Generic<T> { public static T Echo(T v) => v; }
}
