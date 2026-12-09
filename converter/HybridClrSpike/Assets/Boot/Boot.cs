using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

// The app's own (AOT) side: load Hot.dll at runtime, then the bundle whose prefab uses a Hot MonoBehaviour.
public class Boot : MonoBehaviour
{
    IEnumerator Start()
    {
        Debug.Log("[HCLR] boot");
        byte[] dll = null, bundle = null;
        yield return Read("Hot.dll.bytes", b => dll = b);
        yield return Read("hotbundle", b => bundle = b);
        if (dll == null || bundle == null) { Debug.LogError("[HCLR] missing files"); yield break; }
        var asm = System.Reflection.Assembly.Load(dll);
        Debug.Log($"[HCLR] loaded {asm.FullName}, types: {string.Join(",", asm.GetTypes().Select(t => t.Name))}");
        var ab = AssetBundle.LoadFromMemory(bundle);
        if (ab == null) { Debug.LogError("[HCLR] bundle did not load"); yield break; }
        var prefab = ab.LoadAsset<GameObject>("HotCube");
        var go = Instantiate(prefab);
        var comp = go.GetComponent("HotSpinner");
        Debug.Log($"[HCLR] instantiated {go.name}; HotSpinner component: {(comp != null ? comp.GetType().AssemblyQualifiedName : "MISSING")}");
    }

    static IEnumerator Read(string name, System.Action<byte[]> done)
    {
        string path = Path.Combine(Application.streamingAssetsPath, name);
        if (path.Contains("://"))
        {
            using var req = UnityWebRequest.Get(path);
            yield return req.SendWebRequest();
            done(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
        }
        else done(File.Exists(path) ? File.ReadAllBytes(path) : null);
    }
}
