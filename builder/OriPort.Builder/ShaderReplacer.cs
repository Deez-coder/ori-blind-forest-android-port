// OriPort Builder. GPL-3.0-or-later.
//
// AssetRipper cannot turn compiled shaders back into source, so every exported .shader is a placeholder: the
// original name and Properties block, then a lit "Lambert" surface shader. Ori's scenes have no lights and its
// whole frame goes through image-effect shaders, so with placeholders everything renders black.
//
// This step rewrites each placeholder into a small working shader of the same name, keeping the Properties block
// (so every material keeps its values and its link through the file's GUID). They are stand-ins until the mobile
// uber shader is written (STATUS); they draw the main texture with the right blending and skip the extra layers.
//
// Templates, chosen by shader name:
//   uber      Hidden/UberShader/*: main texture through the atlas rect and scroll, tint, the material's own
//             blend (_UberShaderBlendModeDst) and colour mask.
//   post      Hidden/Uber Sein Post Processing: hand-written, the passes UberPostProcess uses.
//   effect    other Hidden/* image effects: pass-through in 8 passes (blurs, upsample, cross-fade, ...).
//   generic   everything else (particles, FX/*, water, ...): unlit texture x vertex colour x tint, blend by name.
using System.Text;
using System.Text.RegularExpressions;

namespace OriPort.Builder;

public static class ShaderReplacer
{
    const string PlaceholderMarker = "//DummyShaderTextExporter";
    const string OurMarker = "// OriPort stand-in shader";

    public static int Run(string assetsDir, bool dryRun)
    {
        if (!Directory.Exists(assetsDir)) throw new DirectoryNotFoundException(assetsDir);
        var counts = new SortedDictionary<string, int>();
        int skipped = 0;
        foreach (var file in Directory.EnumerateFiles(assetsDir, "*.shader", SearchOption.AllDirectories))
        {
            if (file.Replace('\\', '/').Contains("/OriPort/")) continue;   // our own shaders
            string text = File.ReadAllText(file);
            if (!text.Contains(PlaceholderMarker) && !text.Contains(OurMarker)) { skipped++; continue; }

            var m = Regex.Match(text, "^Shader \"([^\"]+)\"", RegexOptions.Multiline);
            if (!m.Success) { Console.Error.WriteLine($"warning: no shader name in {file}"); skipped++; continue; }
            string name = m.Groups[1].Value;
            string props = ExtractProperties(text);
            var propNames = new HashSet<string>(Regex.Matches(props, @"^\s*(?:\[[^\]]*\]\s*)*(_\w+)\s*\(", RegexOptions.Multiline)
                                                     .Select(x => x.Groups[1].Value));
            var (kind, body) = Build(name, props, propNames);
            counts[kind] = counts.GetValueOrDefault(kind) + 1;
            if (!dryRun) File.WriteAllText(file, body);
        }
        foreach (var kv in counts) Console.WriteLine($"{(dryRun ? "would write" : "wrote"),-12} {kv.Value,5} {kv.Key}");
        Console.WriteLine($"left alone   {skipped,5} (not placeholders)");
        return 0;
    }

    // The "Properties { ... }" block as exported (one property per line, closing brace alone on a line).
    static string ExtractProperties(string text)
    {
        int start = text.IndexOf("Properties {", StringComparison.Ordinal);
        if (start < 0) return "Properties {\n}\n";
        var close = Regex.Match(text[start..], @"^\}\s*$", RegexOptions.Multiline);
        return close.Success ? text.Substring(start, close.Index + close.Length) + "\n" : "Properties {\n}\n";
    }

    static (string kind, string text) Build(string name, string props, HashSet<string> p)
    {
        if (name == "Hidden/Uber Sein Post Processing") return ("post", PostShader);
        if (name.StartsWith("Hidden/UberShader/")) return ("uber", Uber(name, props, p));
        if (name.StartsWith("Hidden/") && !name.StartsWith("Hidden/Particles/") && !name.StartsWith("Hidden/Blocks/"))
            return ("effect", Effect(name, props));
        return ("generic", Generic(name, props, p));
    }

    static string Header(string name, string props) =>
        $"Shader \"{name}\" {{\n{props}{OurMarker} (written by oriport-builder replace-shaders; the original was not recoverable).\n";

    static string Uber(string name, string props, HashSet<string> p)
    {
        var sb = new StringBuilder(Header(name, props));
        string blendDst = p.Contains("_UberShaderBlendModeDst") ? "[_UberShaderBlendModeDst]" : "OneMinusSrcAlpha";
        string colorMask = p.Contains("_UberShaderColorMask") ? "ColorMask [_UberShaderColorMask]" : "";
        sb.Append($$"""
            SubShader {
              Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
              Pass {
                Cull Off ZWrite Off Lighting Off Fog { Mode Off }
                Blend SrcAlpha {{blendDst}}
                {{colorMask}}
                CGPROGRAM
                #pragma vertex vert
                #pragma fragment frag
                #include "UnityCG.cginc"
            {{Uniforms(p)}}
                struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 col : COLOR; };
                v2f vert (appdata_full v) {
                  v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; o.col = v.color; return o;
                }
                fixed4 frag (v2f i) : SV_Target {
                  float2 uv = i.uv;
            {{(p.Contains("_MainTex_US_ATLAS_ST") ? "      uv = (uv - _MainTex_US_ATLAS_ST.xy) / max(_MainTex_US_ATLAS_ST.zw, 1e-5);\n      clip(min(uv, 1 - uv));" : "")}}
            {{(p.Contains("_MainTex_US_ST") ? "      uv += _MainTex_US_ST.xy * _Time.y;" : "")}}
            {{(p.Contains("_MainTex_US_ATLAS") ? "      uv = _MainTex_US_ATLAS.xy + frac(uv) * _MainTex_US_ATLAS.zw;" : "")}}
                  fixed4 c = {{(p.Contains("_MainTex") ? "tex2D(_MainTex, uv)" : "fixed4(1,1,1,1)")}} * i.col;
            {{(p.Contains("_Color") ? "      c *= _Color;" : "")}}
                  return c;
                }
                ENDCG
              }
            }
            }

            """);
        return sb.ToString();
    }

    static string Generic(string name, string props, HashSet<string> p)
    {
        string n = name.ToLowerInvariant();
        string blend, colorMask = "";
        if (n.Contains("zero alpha") || n.Contains("write to alpha") || n.Contains("set rgba") || n.Contains("erase from alpha"))
        { blend = "Blend Off"; colorMask = "ColorMask 0"; }               // alpha-buffer tricks: not drawn yet
        else if (n.Contains("premultipl")) blend = "Blend One OneMinusSrcAlpha";
        else if (n.Contains("additive") && !n.Contains("alpha blend additive")) blend = "Blend SrcAlpha One";
        else blend = "Blend SrcAlpha OneMinusSrcAlpha";

        var sb = new StringBuilder(Header(name, props));
        sb.Append($$"""
            SubShader {
              Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
              Pass {
                Cull Off ZWrite Off Lighting Off Fog { Mode Off }
                {{blend}}
                {{colorMask}}
                CGPROGRAM
                #pragma vertex vert
                #pragma fragment frag
                #include "UnityCG.cginc"
            {{Uniforms(p)}}
                struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 col : COLOR; };
                v2f vert (appdata_full v) {
                  v2f o; o.pos = UnityObjectToClipPos(v.vertex);
                  o.uv = {{(p.Contains("_MainTex") ? "TRANSFORM_TEX(v.texcoord.xy, _MainTex)" : "v.texcoord.xy")}};
                  o.col = v.color; return o;
                }
                fixed4 frag (v2f i) : SV_Target {
                  fixed4 c = {{(p.Contains("_MainTex") ? "tex2D(_MainTex, i.uv)" : "fixed4(1,1,1,1)")}} * i.col;
            {{(p.Contains("_Color") ? "      c *= _Color;" : "")}}
            {{(p.Contains("_TintColor") ? "      c *= 2.0 * _TintColor;" : "")}}
                  return c;
                }
                ENDCG
              }
            }
            }

            """);
        return sb.ToString();
    }

    static string Uniforms(HashSet<string> p)
    {
        var sb = new StringBuilder();
        if (p.Contains("_MainTex")) sb.AppendLine("    sampler2D _MainTex; float4 _MainTex_ST;");
        foreach (var v in new[] { "_MainTex_US_ATLAS", "_MainTex_US_ATLAS_ST", "_MainTex_US_ST" })
            if (p.Contains(v)) sb.AppendLine($"    float4 {v};");
        if (p.Contains("_Color")) sb.AppendLine("    fixed4 _Color;");
        if (p.Contains("_TintColor")) sb.AppendLine("    fixed4 _TintColor;");
        return sb.ToString().TrimEnd('\n', '\r');
    }

    static string Effect(string name, string props)
    {
        string n = name.ToLowerInvariant();
        // A bright pass that passed everything through would bloom the whole screen: output black instead.
        string result = n.Contains("brightpass") ? "fixed4(0,0,0,0)"
                      : n.Contains("earlyzwrite") ? "fixed4(0,0,0,0)"
                      : "tex2D(_MainTex, i.uv)";
        string mask = n.Contains("earlyzwrite") ? "ColorMask 0" : "";
        var pass = $$"""
              Pass {
                ZTest Always Cull Off ZWrite Off Fog { Mode Off } Blend Off
                {{mask}}
                CGPROGRAM
                #pragma vertex vert_img
                #pragma fragment frag
                #include "UnityCG.cginc"
                sampler2D _MainTex;
                fixed4 frag (v2f_img i) : SV_Target { return {{result}}; }
                ENDCG
              }

            """;
        var sb = new StringBuilder(Header(name, props));
        sb.AppendLine("SubShader {");
        for (int i = 0; i < 8; i++) sb.Append(pass);   // Graphics.Blit picks passes by index
        sb.AppendLine("}\n}");
        return sb.ToString();
    }

    // UberPostProcess.DoPost: pass 1 = bloom bright pass (quarter size), pass 0 = scene composite into PostTarget
    // (bloom from _ColorBuffer, contrast/brightness, desaturation), pass 3 = PostTarget (with the UI drawn on it)
    // to the screen with the player's brightness/contrast. Property types follow what the code sets (the
    // original declared _Intensity as a Vector and _ContrastBrightUI as a texture, which 2022.3 reports as errors).
    const string PostShader = """
        Shader "Hidden/Uber Sein Post Processing" {
        Properties {
         _MainTex ("Base (RGB)", 2D) = "white" { }
         _ColorBuffer ("Col buffer", 2D) = "black" { }
         _Desat ("Desat", Float) = 0
         _GrainOffsetScale ("Grain", Vector) = (0,0,0,0)
         _DistortTex ("Distort", 2D) = "gray" { }
         _ContrastBright ("Contrast, bright", Vector) = (1,0,0,0)
         _Intensity ("Vignetting intensity", Float) = 0
         _Threshold ("Bloom threshold", Float) = 0
         _BloomIntensity ("Bloom intensity", Float) = 0
         _Bezier_R ("Color correction", Vector) = (0,0,0,0)
         _Bezier_G ("Color correction", Vector) = (0,0,0,0)
         _Bezier_B ("Color correction", Vector) = (0,0,0,0)
         _BezierLengths ("Bezier lengths", Vector) = (0,0,0,0)
         _DirectionalBlurredTex ("Dir blurred tex", 2D) = "white" { }
         _DirectionalBlurStrength ("Dir blur strength", Float) = 0
         _MaxDirectionalBlurStrength ("Max dir blur strength", Float) = 0.5
         _CenterRadius ("Twirl settings", Vector) = (0,0,1,1)
         _TwirlAngle ("Twirl angle", Float) = 0
         _UITex ("UI Tex", 2D) = "white" { }
         _ContrastBrightUI ("Contrast, bright UI", Vector) = (1,0,0,0)
        }
        // OriPort stand-in shader (written by oriport-builder replace-shaders): simplified post-processing.
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _ColorBuffer;
        float4 _ContrastBright, _ContrastBrightUI;
        float _Desat, _Threshold, _BloomIntensity, _Intensity;
        fixed4 composite (v2f_img i) : SV_Target {
          fixed4 c = tex2D(_MainTex, i.uv);
          c.rgb += tex2D(_ColorBuffer, i.uv).rgb * _BloomIntensity;
          c.rgb = c.rgb * _ContrastBright.x + _ContrastBright.y;
          float l = dot(c.rgb, float3(0.299, 0.587, 0.114));
          c.rgb = lerp(c.rgb, l.xxx, saturate(_Desat));
          float2 d = i.uv - 0.5;
          c.rgb *= saturate(1 + _Intensity * 10 * dot(d, d));
          return c;
        }
        fixed4 bright (v2f_img i) : SV_Target {
          fixed4 c = tex2D(_MainTex, i.uv);
          return fixed4(max(c.rgb - _Threshold, 0), c.a);
        }
        fixed4 copy (v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv); }
        fixed4 final (v2f_img i) : SV_Target {
          fixed4 c = tex2D(_MainTex, i.uv);
          c.rgb = c.rgb * _ContrastBrightUI.x + _ContrastBrightUI.y;
          return fixed4(c.rgb, 1);
        }
        ENDCG
        SubShader {
          ZTest Always Cull Off ZWrite Off Fog { Mode Off } Blend Off
          Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment composite
            ENDCG }
          Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment bright
            ENDCG }
          Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment copy
            ENDCG }
          Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment final
            ENDCG }
        }
        }

        """;
}
