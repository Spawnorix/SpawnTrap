namespace Spawntrap.Integrations.Skies
{
    public static class DrunkPatch
    {
        public static bool Enabled => App.Settings.Prop.WorldDrunk;

        public static string Source() => $@"
{RainPatch.Shared(false)}

float4 main(float4 c : TEXCOORD0, float4 pos : SV_Position) : SV_Target
{{
    float tick = Pace(G[19].w) * 60.0;
    float2 ndc = float2((pos.x * G[50].x * 2.0) - 1.0, 1.0 - (pos.y * G[50].y * 2.0));
    ndc = (ndc * float2(1.0 + (0.06 * sin(tick * 0.50)), 1.0 + (0.04 * sin(tick * 0.37))))
        + float2(0.05 * sin(tick * 0.29), 0.03 * sin(tick * 0.43));

    float3 cam = G[11].xyz;
    bool relative = abs(G[3].w) <= abs(dot(G[3].xyz, cam) + G[3].w);
    float w1 = max(pos.w, 1e-6);
    float w2 = 1.0 / w1;
    float zc = relative ? G[2].w : dot(G[2].xyz, cam) + G[2].w;
    float3 v1 = Solve(ndc, w1);
    float3 v2 = Solve(ndc, w2);
    float e1 = abs(((dot(G[2].xyz, v1) + zc) / w1) - pos.z);
    float e2 = abs(((dot(G[2].xyz, v2) + zc) / w2) - pos.z);
    float3 P = cam + (e1 <= e2 ? v1 : v2);

    float2 gl = abs(frac(P.xz / 4.0) - 0.5);
    float gridLine = step(0.45, max(gl.x, gl.y));
    float3 tint = ndc.x < 0.0 ? float3(0.2, 1.0, 0.2) : float3(1.0, 1.0, 1.0);
    float3 col = lerp((c.rgb * 0.6) + (tint * 0.4), float3(0.0, 0.0, 0.0), gridLine);
    bool ok = all(col == col);
    return float4(ok ? col : c.rgb, c.a);
}}";

        public static byte[] Apply(byte[] pack, out int changed) =>
            ColorGrade.GraftAll(pack, Source(), RainPatch.IsSurface, out changed);
    }
}
