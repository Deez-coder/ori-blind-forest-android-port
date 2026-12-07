/* touch_controls_render.c - excerpts of SMO Android Port's runtime/nvn_vk_draw.c: how the game draws its touch controls.
 * Read only, for reference: the letter tables, the shapes (signed distance functions in GLSL), the per-button vertex and
 * fragment shaders of the present pass, and how each control's colour, glyph and opacity are filled in. TouchRenderer.java
 * is the Canvas port of the same look. Line numbers: nvn_vk_draw.c as of 0.5.6. */

/* the letters' strokes (x0 y0 x1 y1, in a button of radius 1, y down) and each letter's first stroke and count (A B X Y
 * house L R Z ~), read by the overlay shader from its uniform block: as constant arrays indexed by a variable the
 * Adreno 750 (system driver) made them again for every pixel, 20 ms of GPU time a frame for the touch controls and the
 * GPU clock held at 680..834 MHz instead of 231 (2026-11-03, heat) */
static const float k_ov_gs[43][4] = {
    {-0.32, 0.42, 0.0, -0.42}, {0.0, -0.42, 0.32, 0.42}, {-0.19, 0.1, 0.19, 0.1},      /* A */
    {-0.24, -0.42, -0.24, 0.42}, {-0.24, -0.42, 0.1, -0.42}, {0.1, -0.42, 0.24, -0.3}, {0.24, -0.3, 0.24, -0.12}, {0.24, -0.12, 0.1, 0.0}, {-0.24, 0.0, 0.12, 0.0}, {0.12, 0.0, 0.28, 0.13}, {0.28, 0.13, 0.28, 0.29}, {0.28, 0.29, 0.12, 0.42}, {0.12, 0.42, -0.24, 0.42},      /* B */
    {-0.3, -0.42, 0.3, 0.42}, {0.3, -0.42, -0.3, 0.42},      /* X */
    {-0.3, -0.42, 0.0, 0.0}, {0.3, -0.42, 0.0, 0.0}, {0.0, 0.0, 0.0, 0.42},      /* Y */
    {-0.48, 0.02, 0.0, -0.44}, {0.0, -0.44, 0.48, 0.02}, {-0.3, -0.14, -0.3, 0.4}, {0.3, -0.14, 0.3, 0.4}, {-0.3, 0.4, 0.3, 0.4},      /* a house */
    {-0.2, -0.42, -0.2, 0.42}, {-0.2, 0.42, 0.26, 0.42},      /* L */
    {-0.24, -0.42, -0.24, 0.42}, {-0.24, -0.42, 0.1, -0.42}, {0.1, -0.42, 0.26, -0.28}, {0.26, -0.28, 0.26, -0.12}, {0.26, -0.12, 0.1, 0.0}, {0.1, 0.0, -0.24, 0.0}, {0.02, 0.0, 0.28, 0.42},      /* R */
    {-0.24, -0.42, 0.24, -0.42}, {0.24, -0.42, -0.24, 0.42}, {-0.24, 0.42, 0.26, 0.42},      /* Z */
    {-0.46, 0.0, -0.345, -0.092}, {-0.345, -0.092, -0.23, -0.13}, {-0.23, -0.13, -0.115, -0.092}, {-0.115, -0.092, 0.0, 0.0}, {0.0, 0.0, 0.115, 0.092}, {0.115, 0.092, 0.23, 0.13}, {0.23, 0.13, 0.345, 0.092}, {0.345, 0.092, 0.46, 0.0},      /* ~ */
};
static const int32_t k_ov_gr[9][4] = {{0, 3}, {3, 10}, {13, 2}, {15, 3}, {18, 5}, {23, 2}, {25, 7}, {32, 3}, {35, 8}};

#define PP_SHAPES \
            "float sg(vec2 p, vec4 s) { vec2 pa = p - s.xy, ba = s.zw - s.xy; return length(pa - ba * clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0)); }\n" \
            "float letter(int k, vec2 p, vec2 o, float sc) {\n" \
            "  ivec2 r = ov.gr[k].xy; vec2 q = (p - o) / sc; float d = 1e9;\n" \
            "  for (int j = 0; j < 10; j++) { if (j >= r.y) break; d = min(d, sg(q, ov.gs[r.x + j])); }\n" \
            "  return d * sc;\n" \
            "}\n" \
            "float rbox(vec2 p, vec2 b, vec4 r) {\n"   /* a rounded box, corner radii top left, top right, bottom left, bottom right */ \
            "  float rr = p.x < 0.0 ? (p.y < 0.0 ? r.x : r.z) : (p.y < 0.0 ? r.y : r.w);\n" \
            "  vec2 q = abs(p) - b + rr; return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - rr;\n" \
            "}\n" \
            "float tri(vec2 p, vec2 p0, vec2 p1, vec2 p2) {\n"   /* signed distance to a triangle (after Inigo Quilez) */ \
            "  vec2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2, v0 = p - p0, v1 = p - p1, v2 = p - p2;\n" \
            "  vec2 q0 = v0 - e0 * clamp(dot(v0, e0) / dot(e0, e0), 0.0, 1.0), q1 = v1 - e1 * clamp(dot(v1, e1) / dot(e1, e1), 0.0, 1.0), q2 = v2 - e2 * clamp(dot(v2, e2) / dot(e2, e2), 0.0, 1.0);\n" \
            "  float sn = sign(e0.x * e2.y - e0.y * e2.x);\n" \
            "  vec2 d = min(min(vec2(dot(q0, q0), sn * (v0.x * e0.y - v0.y * e0.x)), vec2(dot(q1, q1), sn * (v1.x * e1.y - v1.y * e1.x))), vec2(dot(q2, q2), sn * (v2.x * e2.y - v2.y * e2.x)));\n" \
            "  return -sqrt(d.x) * sign(d.y);\n" \
            "}\n" \
            "float body(int g, vec2 p) {\n"   /* the button's outline, a signed distance: 6 7 the L R tabs, 8 9 ZL ZR, 10 11 + -, else a circle */ \
            "  if (g == 6 || g == 7) return rbox(p, vec2(0.9, 0.62), vec4(0.22));\n" \
            "  if (g == 8) return rbox(p, vec2(0.9, 0.62), vec4(0.55, 0.18, 0.18, 0.18));\n" \
            "  if (g == 9) return rbox(p, vec2(0.9, 0.62), vec4(0.18, 0.55, 0.18, 0.18));\n" \
            "  if (g == 10) return min(rbox(p, vec2(0.82, 0.27), vec4(0.06)), rbox(p, vec2(0.27, 0.82), vec4(0.06)));\n" \
            "  if (g == 11) return rbox(p, vec2(0.82, 0.25), vec4(0.06));\n" \
            "  return length(p) - 0.86;\n" \
            "}\n" \
            "float glyph(int g, vec2 p) {\n"   /* the distance to its icon: 1-4 A B X Y, 5 a house, 6-9 L R ZL ZR, 12-15 arrows up right down left, 16 R3, 17 ~, 18 19 the sticks' knobs */ \
            "  if (g <= 7) return letter(g - 1, p, vec2(0.0), 1.0);\n" \
            "  if (g <= 9) return min(letter(7, p, vec2(-0.27, 0.0), 0.8), letter(g - 3, p, vec2(0.29, 0.0), 0.8));\n" \
            "  if (g <= 11) return 1e9;\n" \
            "  if (g <= 15) { vec2 q = p; for (int k = 0; k < 3; k++) if (k < g - 12) q = vec2(q.y, -q.x); return tri(q, vec2(0.0, -0.42), vec2(0.4, 0.28), vec2(-0.4, 0.28)) + 0.075; }\n" \
            "  if (g == 16) return min(min(abs(length(p - vec2(0.0, 0.18)) - 0.44), letter(6, p, vec2(0.0, 0.18), 0.55)), tri(p, vec2(0.0, -0.33), vec2(0.2, -0.58), vec2(-0.2, -0.58)) + 0.075);\n" \
            "  if (g == 17) return letter(8, p, vec2(0.0), 1.0);\n" \
            "  return min(abs(length(p) - 0.56), letter(g == 18 ? 5 : 6, p, vec2(0.0), 0.62));\n" \
            "}\n"
/* ... */
        g_pp.ovs = module_from_glsl(0,                 /* a square around button gl_VertexIndex / 6, in the window as the app sees it, turned into the swapchain image */
            "#version 460\n"
            "layout(push_constant) uniform PC { vec4 rect; vec4 crop; vec2 ext; int rot; } pc;\n"
            "layout(std140, set = 0, binding = 1) uniform OV { vec4 sh[24]; vec4 col[24]; vec4 info; vec4 info2; vec4 glyph[6]; vec4 gs[43]; ivec4 gr[9]; } ov;\n"
            "layout(location = 0) flat out int si;\n"
            "void main() {\n"
            "  int i = gl_VertexIndex / 6, k = gl_VertexIndex % 6; vec4 s = ov.sh[i];\n"
            "  vec2 c = vec2(k == 1 || k == 2 || k == 4 ? 1.0 : -1.0, k == 2 || k == 4 || k == 5 ? 1.0 : -1.0);\n"
            "  vec2 l = s.xy + c * vec2(1.2 * s.z / ov.info.z, 1.2 * s.z);\n"      /* the fragment shader draws within 1.15 radii */
            "  vec2 b = pc.rot == 1 ? vec2(1.0 - l.y, l.x) : pc.rot == 2 ? vec2(1.0 - l.x, 1.0 - l.y) : pc.rot == 3 ? vec2(l.y, 1.0 - l.x) : l;\n"   /* the inverse of the picture's turn */
            "  gl_Position = vec4(b * 2.0 - 1.0, 0.0, 1.0); si = i;\n"
            "}\n", "present pass touch controls vertex", &h, NULL);
        g_pp.ofs = module_from_glsl(1,                 /* one button, premultiplied: blended over the picture as overlay() mixed it in (the layers in order) */
            PP_HEAD
            "layout(location = 0) flat in int si;\n"
            PP_SHAPES
            "void lay(inout vec4 r, vec3 c, float a) { a = clamp(a, 0.0, 1.0); r = vec4(r.rgb * (1.0 - a) + c * a, r.a * (1.0 - a) + a); }\n"
            "void main() {\n"
            "  vec2 b = gl_FragCoord.xy / pc.ext;\n"
            "  vec2 l = pc.rot == 1 ? vec2(b.y, 1.0 - b.x) : pc.rot == 2 ? vec2(1.0 - b.x, 1.0 - b.y) : pc.rot == 3 ? vec2(1.0 - b.y, b.x) : b;\n"
            "  float asp = ov.info.z, op = ov.info.w; int i = si;\n"
            "  vec4 s = ov.sh[i]; vec2 p = vec2((l.x - s.x) * asp, l.y - s.y) / s.z; float d = length(p);\n"
            "  if (d > 1.15) discard;\n"
            "  int g = int(ov.glyph[i / 4][i % 4]); vec4 r = vec4(0.0);\n"
            "  if (s.w > 1.5 || g == 0) {\n"   /* rings (the stick bases, the on/off ring) and plain discs */
            "    if (d > 1.0) discard;\n"
            "    lay(r, ov.col[i].rgb, s.w > 1.5 ? (d > 0.88 ? op : 0.0) : (d > 0.85 ? min(1.0, op * 1.6) : op * ov.col[i].a));\n"
            "  } else {\n"
            "    float px = 1.0 / (s.z * (pc.rot % 2 == 1 ? pc.ext.x : pc.ext.y)), db = body(g, p), io = min(1.0, op * 2.0);\n"   /* an icon button: a dark fill, a white outline and icon (dark on white while pressed); px: one pixel in its units */
            "    vec3 ink = ov.col[i].a > 1.2 ? vec3(0.1) : vec3(1.0);\n"
            "    lay(r, ov.col[i].rgb, clamp(0.5 - db / px, 0.0, 1.0) * op * ov.col[i].a);\n"
            "    lay(r, ink, clamp((0.075 - abs(db)) / px + 0.5, 0.0, 1.0) * io);\n"
            "    lay(r, ink, clamp((0.075 - glyph(g, p)) / px + 0.5, 0.0, 1.0) * io);\n"
            "  }\n"
            "  o = r;\n"
            "}\n", "present pass touch controls fragment", &h, NULL);
/* ... */
    {   /* the overlay: the touch controls (nnpad_android.c) and the fps (presents per second, SMO_FPS=0 hides it) */
        OvBlock ob;
        TouchShape ts[OV_SHAPES];
        float op = 0.45f;
        memset(&ob, 0, sizeof ob);
        int n = nshape = android_touch_shapes(ts, OV_SHAPES, &op);
        for (int i = 0; i < n; i++) {
            const char *lb = ts[i].label;
            static const char *k_glyph[] = {"", "A", "B", "X", "Y", "EX", "L", "R", "ZL", "ZR", "+", "-", "^", ">", "v", "<", "R3", "~", "LS", "RS"};
            int gl = 0;
            for (int k = 1; k < (int)(sizeof k_glyph / sizeof k_glyph[0]); k++) if (!strcmp(lb, k_glyph[k])) gl = k;
            float r = 0.75f, g = 0.75f, b = 0.75f;
            if (gl) r = g = b = ts[i].pressed ? 1.0f : 0.07f;      /* icon buttons (the shader's glyph()): a dark fill, white while pressed */
            else if (!strcmp(lb, "T")) { r = g = b = ts[i].pressed ? 0.9f : 0.45f; ts[i].pressed = 0; }      /* the touch controls' on/off ring: bright on, faint off */
            else if (ts[i].pressed) r = g = b = 1.0f;
            ob.sh[i][0] = ts[i].x; ob.sh[i][1] = ts[i].y; ob.sh[i][2] = ts[i].r; ob.sh[i][3] = (float)ts[i].round;
            ob.glyph[i] = (float)gl;
            ob.col[i][0] = r; ob.col[i][1] = g; ob.col[i][2] = b; ob.col[i][3] = ts[i].pressed ? 1.6f : 1.0f;
        }
        int64_t now = tk();
        plat_li fq; ((fq).QuadPart = plat_qpf());
