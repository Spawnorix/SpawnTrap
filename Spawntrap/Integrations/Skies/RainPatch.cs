using System.Globalization;

namespace Spawntrap.Integrations.Skies
{
    public static class RainPatch
    {
        public record Option(int Value, string Label, float Chance, float Opacity, float Puddles, float Ripples, float Haze);

        public static readonly Option[] Levels =
        {
            new(0, "Off", 0f, 0f, 0f, 0f, 0f),
            new(1, "Light", 0.3f, 0.2f, 0.3f, 0.4f, 0.0009f),
            new(2, "Rain", 0.5f, 0.26f, 0.4f, 0.65f, 0.0016f),
            new(3, "Heavy", 0.78f, 0.32f, 0.48f, 0.9f, 0.0025f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldRain3D && x.Value > 0);

        internal static bool IsWater(string name) => name.StartsWith("SmoothWaterFSUnified");

        internal static bool IsSurface(string name)
        {
            if (name.StartsWith("DefaultUnified"))
                return name.Contains("FS") && !name.Contains("Transparent") && !name.Contains("Glass") && !name.Contains("Forcefield")
                    && !name.Contains("InGui") && !name.Contains("Depth") && !name.Contains("Shadow");

            return name.StartsWith("SmoothClusterFSUnified") || name.StartsWith("SmoothClusterVTFSUnified")
                || name.StartsWith("GrassFSUnified") || name == "SlimFS";
        }

        internal static bool IsGlass(string name) =>
            name.StartsWith("DefaultUnified") && name.Contains("FS") && (name.Contains("Transparent") || name.Contains("Glass"))
            && !name.Contains("InGui") && !name.Contains("Depth") && !name.Contains("Shadow");

        internal static bool IsSky(string name) =>
            (name.StartsWith("SkyFS") || name.StartsWith("SkyLinear") || name.StartsWith("SkyRGBE") || name.StartsWith("AdvSky"))
            && name.EndsWith("FS") && !name.Contains("Env");

        internal static string F(float f) => f.ToString("0.0###", CultureInfo.InvariantCulture);

        public enum Kind { Surface, Water, Sky, Glass }

        private static string GroundCall(Option o, Kind kind) => kind switch
        {
            Kind.Surface => $"x = Ground(x, P, n, d, trueDist, tick, {F(o.Puddles)}, {F(o.Ripples)}, open);",
            Kind.Water => $"x = Pond(x, P, n, d, trueDist, tick, {F(o.Ripples)}, open);",
            _ => ""
        };

        internal static string SurfaceCall(Kind kind) => kind is Kind.Surface or Kind.Water
            ? @"float3 V = d * trueDist;
    float3 P = cam + V;
    float3 n = normalize(cross(ddy(V), ddx(V)));
    n = dot(n, d) > 0.0 ? -n : n;
    [flatten] if (gFromGrid > 0.5 && gFromView < 0.5)
    {
        n = abs(dot(n, V)) > 6.0 || dot(normalize(V - (n * 6.0)), gRay) >= dot(normalize(V + (n * 6.0)), gRay) ? n : -n;
        P -= n * 6.0;
        V = P - cam;
        trueDist = length(V);
        d = V / max(trueDist, 1e-4);
        dist = min(dist, trueDist);
    }
    float open = valid && trueDist < 150.0 ? GroundOpen(P, n) : 1.0;"
            : "";

        private static string GridFunctions(bool grid) => grid
            ? @"Texture3D<float4> LightMapTexture : register(t6);
SamplerState LightMapSampler : register(s6);
Texture3D<float4> LightGridSkylightTexture : register(t7);
SamplerState LightGridSkylightSampler : register(s7);

static float3 gGridOrigin = float3(0.0, 0.0, 0.0);

float3 GridSpot(float3 p, out bool outside)
{
    p -= gGridOrigin;
    float3 g = (float3(p.y, p.x, p.z) * G[21].xyz) + G[22].xyz;
    outside = any(abs(g - G[23].xyz) >= G[24].xyz);
    return g.yzx;
}

float2 Skylight(float3 p)
{
    bool outside;
    float3 g = GridSpot(p, outside);
    float2 s = LightGridSkylightTexture.SampleLevel(LightGridSkylightSampler, g, 0.0).xy;
    return outside ? float2(1.0, 1.0) : s;
}

float3 Lamps(float3 p)
{
    bool outside;
    float3 g = GridSpot(p, outside);
    float4 l = LightMapTexture.SampleLevel(LightMapSampler, g, 0.0);
    return outside ? float3(0.0, 0.0, 0.0) : (l.rgb * (l.a * 120.0));
}"
            : @"static float3 gGridOrigin = float3(0.0, 0.0, 0.0);
float2 Skylight(float3 p) { return float2(1.0, 1.0); }
float3 Lamps(float3 p) { return float3(0.0, 0.0, 0.0); }";

        private static string EnvFunctions(bool env) => env
            ? @"TextureCube<float4> PrefilteredEnvTexture : register(t15);
SamplerState PrefilteredEnvSampler : register(s15);

float3 Env(float3 d, float lod)
{
    float3 turned = (d.x * G[58].xyz) + (d.y * G[59].xyz) + (d.z * G[60].xyz);
    d = G[58].x != 2.0 && G[58].w != 0.0 ? turned : d;
    float3 e = PrefilteredEnvTexture.SampleLevel(PrefilteredEnvSampler, d, lod).rgb;
    return (G[18].w != 0.0 ? G[19].rgb : e) * Exposure();
}"
            : @"float3 Env(float3 d, float lod) { return SkyLight(d); }";

        private static string WeatherCall(Option o, Kind kind) => kind == Kind.Sky
            ? ""
            : $@"float gust = 1.0 + (0.4 * sin((cam.x + (d.x * trueDist)) * 0.023 + (2.0 * sin(((cam.z + (d.z * trueDist)) * 0.017) + (tick * 0.03)))));
    x = lerp(x, SkyLight(d), (1.0 - exp(-trueDist * {F(o.Haze)} * gust)) * (valid ? 0.85 : 0.0));";

        private static string FlashCall(Kind kind) => kind == Kind.Sky
            ? ""
            : "x += gFlash * float3(0.55, 0.65, 1.0) * (0.02 + (0.7 * x));";

        internal static string Shared(bool grid, bool env = false, bool linear = false) => $@"
cbuffer CB0 : register(b0) {{ float4 G[{(env ? 61 : 51)}]; }};

float Exposure() {{ return G[20].y > 1e-4 ? G[20].y : 1.0; }}
float3 ToLight(float3 c) {{ return {(linear ? "max(c, 0.0) * Exposure()" : "c * c")}; }}
float3 ToHost(float3 x) {{ return {(linear ? "x / Exposure()" : "sqrt(saturate(x))")}; }}

{GridFunctions(grid)}

float3 Glow(float3 p)
{{
    float3 l = max(Lamps(p) * Exposure(), 0.0);
    return l / (1.0 + max(l.r, max(l.g, l.b)));
}}

float Shelter(float sky) {{ return smoothstep(0.1, 0.35, sky); }}

float GroundOpen(float3 P, float3 n)
{{
    float3 at = P + (n * 3.0);
    float sky = max(Skylight(at).x, Skylight(at + float3(0.0, 4.0, 0.0)).x);
    return smoothstep(0.03, 0.14, sky);
}}

float3 H3(float3 p)
{{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.xxy + p.yxx) * p.zyx);
}}

float4 Corners(float2 i)
{{
    float4 k = frac(float4(i, i + 1.0) * 0.1031);
    float4 a = float4(k.x, k.z, k.x, k.z);
    float4 b = float4(k.y, k.y, k.w, k.w);
    float4 s = (a * (b + 33.33)) + (b * (a + 33.33)) + (a * (a + 33.33));
    a += s;
    b += s;
    return frac((a + b) * (a + 0.37));
}}

float3 Bump(float2 p)
{{
    float2 f = frac(p);
    float4 h = Corners(floor(p));
    float2 u = f * f * (3.0 - (2.0 * f));
    float2 du = 6.0 * f * (1.0 - f);
    float k = h.x - h.y - h.z + h.w;
    return float3(h.x + ((h.y - h.x) * u.x) + ((h.z - h.x) * u.y) + (k * u.x * u.y),
        du * float2((h.y - h.x) + (k * u.y), (h.z - h.x) + (k * u.x)));
}}

float Fresnel(float cosv)
{{
    float m = 1.0 - saturate(cosv);
    float m2 = m * m;
    return 0.02 + (0.98 * m2 * m2 * m);
}}

float Pace(float clock)
{{
    float c = min(saturate(clock), 0.999);
    return (0.65 * asin(c)) + (0.175 * log((1.0 + c) / (1.0 - c))) + (0.1 * log(max(c, 0.0001) + 0.06));
}}

float3 Solve(float2 ndc, float w)
{{
    float3 a = G[0].xyz, b = G[1].xyz, c = G[3].xyz;
    float3 r = float3(ndc.x * w, ndc.y * w, w);
    float3 bc = cross(b, c), ca = cross(c, a), ab = cross(a, b);
    return ((bc * r.x) + (ca * r.y) + (ab * r.z)) / dot(a, bc);
}}

static float gFlash = 0.0;
static float gFromGrid = 0.0;
static float3 gRay = float3(0.0, 0.0, 0.0);
static float gFromView = 0.0;

float3 SkyLinear(float3 d)
{{
    return G[18].w != 0.0 ? G[19].rgb : lerp(G[31].rgb, G[30].rgb, saturate(d.y * 1.588));
}}

float3 SkyLight(float3 d)
{{
    return (SkyLinear(d) * Exposure()) + (gFlash * float3(0.55, 0.65, 1.0) * 0.25);
}}

{EnvFunctions(env)}
";

        internal static string Reconstruct(Kind kind, float reach, bool grid = false, bool view = false) => $@"
    float2 ndc = float2((pos.x * G[50].x * 2.0) - 1.0, 1.0 - (pos.y * G[50].y * 2.0));
    float3 cam = G[11].xyz;
    bool relative = abs(G[3].w) <= abs(dot(G[3].xyz, cam) + G[3].w);
    gGridOrigin = relative ? cam : float3(0.0, 0.0, 0.0);

    float w1 = max(pos.w, 1e-6);
    float w2 = 1.0 / w1;
    float zc = relative ? G[2].w : dot(G[2].xyz, cam) + G[2].w;
    float3 v1 = Solve(ndc, w1);
    float3 v2 = Solve(ndc, w2);
    float e1 = abs(((dot(G[2].xyz, v1) + zc) / w1) - pos.z);
    float e2 = abs(((dot(G[2].xyz, v2) + zc) / w2) - pos.z);
    float3 v = e1 <= e2 ? v1 : v2;

    float dist = length(v);
    float3 d = v / max(dist, 1e-4);
    gRay = d;
    float trueDist = dist;
    dist = {(kind == Kind.Sky ? F(reach) : kind == Kind.Glass ? "0.0" : $"min(dist, {F(reach)})")};
    bool valid = dist == dist && d.x == d.x && d.y == d.y && d.z == d.z;
    dist = valid ? dist : 0.0;
    d = valid ? d : float3(0.0, -1.0, 0.0);
{(UsesGrid(kind, grid) ? $@"
    float3 gScale = G[21].xyz;
    [branch]
    if (abs(gScale.x) > 1e-6 && abs(gScale.y) > 1e-6 && abs(gScale.z) > 1e-6)
    {{
        float3 q = (gridIn - G[22].xyz) / gScale;
        float3 vg = float3(q.y, q.x, q.z) + gGridOrigin - cam;
        float lg = length(vg);
        [branch]
        if (lg == lg && lg > 1e-4 && lg < 1e6)
        {{
            trueDist = lg;
            d = vg / lg;
            dist = min(lg, {F(reach)});
            valid = true;
            gFromGrid = 1.0;
        }}
    }}" : "")}
{(UsesGrid(kind, grid) && view ? $@"
    float3 vv = -viewIn;
    float lv = length(vv);
    [branch]
    if (lv == lv && lv > 1e-4 && lv < 1e6)
    {{
        trueDist = lv;
        d = vv / lv;
        dist = min(lv, {F(reach)});
        valid = true;
        gFromView = 1.0;
    }}" : "")}";

        internal static bool UsesGrid(Kind kind, bool grid) => grid && kind is Kind.Surface or Kind.Water;

        internal static string MainArgs(Kind kind, bool grid, bool view = false) => UsesGrid(kind, grid)
            ? (view ? "float4 c : TEXCOORD0, float3 gridIn : TEXCOORD1, float3 viewIn : TEXCOORD2, float4 pos : SV_Position" : "float4 c : TEXCOORD0, float3 gridIn : TEXCOORD1, float4 pos : SV_Position")
            : "float4 c : TEXCOORD0, float4 pos : SV_Position";

        internal static readonly (bool Grid, bool View, bool Env)[] SurfaceForms = { (true, true, true), (true, false, true), (true, true, false), (true, false, false), (false, false, false) };
        internal static readonly (bool Grid, bool View, bool Env)[] WaterForms = { (true, false, true), (true, false, false), (false, false, false) };
        internal static readonly (bool Grid, bool View, bool Env)[] PlainForms = { (false, false, false) };

        internal static IReadOnlyList<string> Forms(Kind kind, bool linear, Func<Kind, bool, bool, bool, bool, string> source) =>
            (kind switch { Kind.Surface => SurfaceForms, Kind.Water => WaterForms, _ => PlainForms })
                .Select(x => source(kind, x.Grid, x.View, x.Env, linear)).Distinct().ToList();

        internal static string KeyOf(Func<Kind, bool, bool, bool, bool, string> source) =>
            string.Concat(Enum.GetValues<Kind>().SelectMany(kind => Forms(kind, false, source).Concat(Forms(kind, true, source))));

        internal static byte[] ApplyAll(byte[] pack, Func<Kind, bool, bool, bool, bool, string> source, out int changed)
        {
            changed = 0;
            D3DCompiler.Warm(Enum.GetValues<Kind>().SelectMany(kind => Forms(kind, false, source).Concat(Forms(kind, true, source))));
            foreach (var (kind, target) in new (Kind, Func<string, bool>)[] { (Kind.Surface, IsSurface), (Kind.Water, IsWater), (Kind.Sky, IsSky), (Kind.Glass, IsGlass) })
            {
                pack = ColorGrade.GraftAll(pack, Forms(kind, false, source), target, out int count, linearSources: Forms(kind, true, source));
                changed += count;
            }
            return pack;
        }

        public static string Key(Option o, bool storm = false) =>
            KeyOf((kind, grid, view, env, linear) => Source(o, kind, storm, grid, view, env, linear));

        public static string Source(Option o, Kind kind, bool storm, bool grid, bool view = false, bool env = false, bool linear = false) => $@"
{Shared(grid, env, linear)}

void Sheet(float3 o, float3 d, float dist, float gap, int planes, float cell, float period, float seed, float tick, float pixA, float chance, float3 sun, inout float keep, inout float3 lit)
{{
    bool side = abs(d.x) > abs(d.z);
    float2 oh = side ? o.xz : o.zx;
    float2 dh = side ? d.xz : d.zx;
    float inv = 1.0 / (abs(dh.x) < 1e-5 ? 1e-5 : dh.x);
    float way = inv > 0.0 ? 1.0 : -1.0;
    float k = floor(oh.x / gap) + (inv > 0.0 ? 1.0 : 0.0);
    float square = abs(dh.x) / max(length(dh), 1e-5);
    float tag = seed + (side ? 50.0 : 0.0);

    [loop]
    for (int i = 0; i < planes; i++)
    {{
        float away = abs((k * gap) - oh.x);
        float t = ((k * gap) - oh.x) * inv;
        if (t > dist)
            break;

        float u = (oh.y + (dh.y * t)) / cell;
        float lane = floor(u);
        float3 h = H3(float3(lane, k, tag));
        float off = abs(u - lane - 0.15 - (0.7 * h.x)) * cell * square;
        float thick = 0.0035 + (0.0075 * h.z * h.z);
        float width = max(thick, t * pixA * 0.75);

        [branch]
        if (off < width && t > 0.7)
        {{
            float v = ((o.y + (d.y * t)) / period) + h.y;
            float slot = floor(v);
            float3 g = H3(float3(lane + (k * 0.71), slot, tag + 9.0));
            float beat = (tick * (0.8 + (0.4 * h.z))) + g.x;
            float turn = floor(beat);
            float age = beat - turn;
            float3 r = H3(float3(lane + (turn * 3.7), slot + (k * 1.3), tag + 21.0));

            float big = r.y * r.y;
            float len = (0.55 + (1.0 * big)) / period;
            float along = (v - slot - (r.z * (1.0 - len))) / len;
            float body = saturate(along * 5.0) * saturate((1.0 - along) * 1.6);
            float life = saturate(age * 6.0) * saturate((1.0 - age) * 1.7);
            float edge = saturate(((float)planes) - (away / gap));
            float core = 1.0 - ((off / width) * (off / width));
            float w = core * (thick / width) * body * life * edge * saturate((t - 0.7) * 0.4) * (0.75 + (1.6 * big)) * (r.x < chance ? 1.0 : 0.0);

            [branch]
            if (w > 0.002)
            {{
                float3 q = o + (d * t);
                q.x -= q.y * 0.12;
                float2 sky = Skylight(q);
                w = min(w, 1.0) * Shelter(sky.x);
                keep *= 1.0 - w;
                lit += w * (Lamps(q) + (sun * sky.y));
            }}
        }}

        k += way;
    }}
}}

float SHash1(float x) {{ return frac(sin(x * 127.1) * 43758.5453); }}
float SHash2(float2 p) {{ return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }}

float StormFlash()
{{
    float clock = G[19].w;
    float c = min(saturate(clock), 0.999);
    float pace = (0.65 * asin(c)) + (0.175 * log((1.0 + c) / (1.0 - c))) + (0.2 * log(max(c, 0.0001)));
    float seed = SHash2(floor(G[11].xz / 48.0));
    float drive = pace * 1.34;
    float beat = floor(drive + seed);
    float age = frac(drive + seed);
    float pick = step(0.55, SHash1(beat + 4.2));
    float swell = sin(3.14159265 * saturate(age / 0.45));
    return pick * swell * swell * (0.45 + (0.55 * smoothstep(0.35, 0.90, clock)));
}}

float3 Drop(float2 p, float tick, float seed, float amount)
{{
    float2 cell = floor(p);
    float3 h = H3(float3(cell, seed));
    float beat = (tick * (0.22 + (0.08 * h.y))) + (h.x * 7.0);
    float turn = floor(beat);
    float age = beat - turn;
    float3 g = H3(float3(cell + (turn * 5.3), seed + 3.0));
    float2 v = p - cell - 0.36 - (0.28 * g.xy);
    float r = length(v);
    float R = 0.03 + (0.27 * sqrt(age));
    float k = (r - R) * 30.0;
    float fade = (1.0 - age) * (1.0 - age) * (g.z < amount ? 1.0 : 0.0) * saturate((0.35 - r) * 12.0);
    float ring = -k * exp(-k * k * 0.5) * fade;
    float crown = saturate(1.0 - abs((r - (0.012 + (age * 0.55))) * 55.0)) * (0.55 + (0.45 * sin((v.x * 190.0) + (g.x * 6.0)) * sin((v.y * 190.0) + (g.y * 6.0)))) * saturate(1.0 - (age * 4.5)) * (g.z < amount ? 1.0 : 0.0);
    return float3((v / max(r, 1e-3)) * ring, crown);
}}

float3 Drops(float2 xz, float viewDist, float tick, float amount)
{{
    float3 a = Drop(xz / 1.7, tick, 41.0, amount);
    a += Drop((float2((xz.x * 0.8) - (xz.y * 0.6), (xz.x * 0.6) + (xz.y * 0.8)) / 1.15) + 0.37, tick, 47.0, amount);
    [branch]
    if (viewDist < 22.0)
        a += Drop((float2((xz.x * 0.28) + (xz.y * 0.96), (xz.y * 0.28) - (xz.x * 0.96)) / 0.7) + 0.71, tick, 53.0, amount) * (1.0 - smoothstep(14.0, 22.0, viewDist));
    return a * (1.0 - smoothstep(24.0, 45.0, viewDist));
}}

float3 Mirror(float3 P, float3 refl, float lod)
{{
    float3 at = P + (refl * 6.0) + float3(0.0, 1.5, 0.0);
    float3 sky = Env(refl, lod) + (gFlash * float3(0.55, 0.65, 1.0) * 0.25);
    return (sky * (0.2 + (0.8 * Shelter(Skylight(at).x)))) + (Lamps(at) * Exposure() * 0.6);
}}

float3 Walls(float3 x, float3 P, float3 n, float3 d, float viewDist, float tick, float wall)
{{
    float fresnel = Fresnel(dot(n, -d));
    float3 shine = SkyLight(reflect(d, n));

    x = lerp(x, x * pow(saturate(x), 0.22) * 0.86, wall * 0.85);
    x += shine * fresnel * 0.16 * wall;

    float near = (1.0 - smoothstep(6.0, 20.0, viewDist)) * wall;
    [branch]
    if (near > 0.0)
    {{
        float2 across = normalize(float2(-n.z, n.x) + float2(1e-5, 0.0));
        float h = dot(P.xz, across) * 2.6;
        float lane = floor(h);
        float3 g = H3(float3(lane, 5.0, 61.0));
        float bend = (sin((P.y * 1.9) + (g.x * 6.28)) * 0.1) + (sin((P.y * 5.3) + (g.y * 6.28)) * 0.035);
        float gap = h - lane - 0.5 + bend;
        float run = saturate(sin((P.y * (0.5 + g.y)) + (tick * 0.12) + (g.x * 40.0)) + 0.55);
        float thin = 0.028 + (0.03 * g.z);
        float film = saturate(1.0 - (abs(gap) / thin)) * run * (g.z < 0.7 ? 1.0 : 0.0) * near;
        float glint = saturate(0.6 - (gap / thin));
        x *= 1.0 - (0.4 * film);
        x += shine * film * glint * 0.3;
    }}
    return x;
}}

float3 Ground(float3 x, float3 P, float3 n, float3 d, float viewDist, float tick, float puddles, float ripples, float open)
{{
    float wall = (1.0 - smoothstep(0.35, 0.65, abs(n.y))) * (1.0 - smoothstep(60.0, 110.0, viewDist)) * open;
    [branch]
    if (wall > 0.0)
        x = Walls(x, P, n, d, viewDist, tick, wall);

    float flat = smoothstep(0.72, 0.95, n.y) * (1.0 - smoothstep(95.0, 145.0, viewDist)) * open;
    [branch]
    if (flat > 0.0)
    {{
        float2 xz = P.xz;
        float3 low = Bump(xz / 11.0);
        float3 mid = Bump((xz / 3.1) + 7.3);
        float level = (low.x * 0.68) + (mid.x * 0.32);
        float2 rough = mid.yz * 0.05;
        [branch]
        if (viewDist < 40.0)
        {{
            float3 fine = Bump((xz * 1.7) + 3.7);
            float close = 1.0 - smoothstep(20.0, 40.0, viewDist);
            level += (fine.x - 0.5) * 0.07 * close;
            rough += fine.yz * 0.10 * close;
        }}

        float shore = 1.0 - puddles;
        float puddle = smoothstep(shore, shore + 0.045, level) * flat;
        float damp = smoothstep(shore - 0.15, shore, level);

        float3 drops = float3(0.0, 0.0, 0.0);
        [branch]
        if (viewDist < 45.0)
            drops = Drops(xz, viewDist, tick, ripples) * flat;

        float2 slope = (rough * (1.0 - puddle)) + (drops.xy * lerp(0.05, 0.42, puddle));
        float3 nr = normalize(float3(-slope.x, 1.0, -slope.y));
        float cosv = dot(nr, -d);
        float fresnel = Fresnel(cosv);
        float3 refl = reflect(d, nr);
        refl.y = abs(refl.y);
        float3 image = Mirror(P, refl, lerp(3.2, 0.4, puddle));

        float3 wet = x * pow(saturate(x), 0.2) * lerp(0.95, 0.62, damp);
        x = lerp(x, wet, flat);
        x += image * fresnel * lerp(0.12, 0.4, damp) * (1.0 - puddle) * flat;
        float glass = 0.07 + (0.93 * fresnel);
        x = lerp(x, (x * 0.5 * (1.0 - glass)) + (image * glass), puddle);
        x += ((SkyLight(float3(0.0, 1.0, 0.0)) * 0.35) + (image * 0.25)) * saturate(drops.z) * 0.8;
    }}
    return x;
}}

float3 Pond(float3 x, float3 P, float3 n, float3 d, float viewDist, float tick, float ripples, float open)
{{
    float flat = smoothstep(0.7, 0.95, n.y) * open;
    [branch]
    if (flat > 0.0 && viewDist < 45.0)
    {{
        float3 drops = Drops(P.xz, viewDist, tick, ripples) * flat;
        float3 nr = normalize(float3(-drops.x * 0.35, 1.0, -drops.y * 0.35));
        float3 refl = reflect(d, nr);
        refl.y = abs(refl.y);
        float3 calm = reflect(d, float3(0.0, 1.0, 0.0));
        x = max(x + (SkyLight(refl) * Fresnel(dot(nr, -d))) - (SkyLight(calm) * Fresnel(-d.y)), x * 0.5);
        x += SkyLight(float3(0.0, 1.0, 0.0)) * saturate(drops.z) * 0.35;
    }}
    return x;
}}

float4 main({MainArgs(kind, grid, view)}) : SV_Target
{{
    {Reconstruct(kind, 100f, grid, view)}

    gFlash = {(storm ? "StormFlash()" : "0.0")};
    float tick = Pace(G[19].w) * 60.0;
    float3 x = ToLight(c.rgb);
    {SurfaceCall(kind)}
    {GroundCall(o, kind)}
    {WeatherCall(o, kind)}
    {FlashCall(kind)}

    float3 view = d;
    float3 toSun = -G[16].xyz;
    float glare = saturate(dot(view, toSun));
    glare *= glare;
    glare *= glare;
    float3 sun = G[15].rgb * ((glare * glare * 1.6) + 0.12) * saturate((toSun.y * 5.0) + 0.2);

    float3 o = cam;
    o.x += o.y * 0.12;
    d.x += d.y * 0.12;
    float pixA = 2.0 * G[50].y / max(length(G[1].xyz), 1e-4);
    float chance = {F(o.Chance)};

    float3 lit = float3(0.0, 0.0, 0.0);
    float keep = 1.0;
    Sheet(o, d, dist, 1.6, 4, 0.34, 2.4, 1.0, tick, pixA, chance, sun, keep, lit);
    Sheet(o, d, dist, 5.0, 4, 0.55, 3.2, 2.0, tick, pixA, chance, sun, keep, lit);
    Sheet(o, d, dist, 15.0, 4, 1.1, 4.5, 3.0, tick, pixA, chance, sun, keep, lit);

    float drops = 1.0 - keep;
    [branch]
    if (drops > 0.0)
    {{
        float3 glow = (lit / max(drops, 1e-3)) * 0.6 * Exposure();
        float3 tint = (SkyLight(float3(view.x, abs(view.y) + 0.25, view.z)) * 1.25) + glow + 0.012;
        float shine = dot(sqrt(saturate(glow)), float3(0.2126, 0.7152, 0.0722));
        float a = drops * {F(o.Opacity)} * 2.2 * (1.0 - (0.7 * smoothstep(0.5, 0.95, -view.y))) * (1.0 + (1.2 * shine));
        x = lerp(x, tint, saturate(a));
    }}

    c.rgb = ToHost(x);
    return c;
}}";

        public static byte[] Apply(byte[] pack, Option option, out int changed, bool storm = false) =>
            ApplyAll(pack, (kind, grid, view, env, linear) => Source(option, kind, storm, grid, view, env, linear), out changed);
    }
}
