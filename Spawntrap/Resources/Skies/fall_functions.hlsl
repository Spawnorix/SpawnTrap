
bool CloudClockOk()
{
    float steps = W[2].z;
    return steps >= 0.0 && steps <= 64.0 && frac(steps) == 0.0 && W[0].w != 0.0 && abs(W[0].w) < 1.0e7;
}

float FallTime(float clock)
{
    return CloudClockOk() ? fmod(W[0].w, 600.0) : Pace(clock) * 6.0;
}

float2 FallUV(float3 n, out float pixel)
{
    float flat = max(length(n.xz), 0.0001);
    float2 u = float2(atan2(n.z, n.x), -n.y / flat) / 1.2;
    pixel = max(length(fwidth(u)), 0.00002);
    return u;
}

float StreakLayer(float2 u, float t, bool moving, float pixel, float slant, float layer, float cells, float speed, float len, float width, float chance)
{
    float2 f = normalize(float2(-slant, 1.0));
    float2 q = float2((u.x * f.y) - (u.y * f.x), (u.x * f.x) + (u.y * f.y)) * cells;
    float column = floor(q.x);
    float drift = Hash3(float3(column, layer, 3.3));
    if (moving)
        q.y -= t * speed * cells * (0.85 + (0.30 * drift));
    q.y += drift * 17.0;

    float3 id = float3(column, floor(q.y), layer * 91.0);
    float life = 1.0;
    if (!moving)
    {
        float beat = (t * speed * 3.0) + Hash3(id + 0.37);
        float age = frac(beat);
        life = smoothstep(0.0, 0.15, age) * (1.0 - smoothstep(0.35, 1.0, age));
        id.z += floor(beat) * 13.7;
    }

    float2 local = frac(q) - 0.5;
    float half_len = len * (0.6 + (0.8 * Hash3(id + 6.6)));
    float half_width = max(width, pixel * cells * 0.7);
    float2 centre = float2((Hash3(id + 2.2) - 0.5) * 0.6, (Hash3(id + 5.1) - 0.5) * max(0.9 - (2.0 * half_len), 0.0));

    float across = (local.x - centre.x) / half_width;
    float along = max(abs(local.y - centre.y) - half_len, 0.0) / half_width;
    float streak = exp(-((across * across) + (along * along)));
    float bright = 0.55 + (0.45 * Hash3(id + 7.7));
    return step(Hash3(id + 8.4), chance) * streak * bright * life;
}

float SmoothSnow(float3 n, float clock, float speed, float slant, float density)
{
    float pixel;
    float2 u = FallUV(n, pixel);
    bool moving = CloudClockOk();
    float t = FallTime(clock) * speed;
    float k = density / 0.45;
    float snow = 0.0;
    snow += StreakLayer(u, t, moving, pixel, slant, 0.0, 60.0, 0.55, 0.16, 0.035, 0.60 * k) * 0.55;
    snow += StreakLayer(u, t, moving, pixel, slant, 1.0, 34.0, 0.85, 0.22, 0.040, 0.50 * k) * 0.80;
    snow += StreakLayer(u, t, moving, pixel, slant, 2.0, 18.0, 1.30, 0.26, 0.050, 0.38 * k) * 1.00;
    snow += StreakLayer(u, t, moving, pixel, slant, 3.0, 9.0, 2.00, 0.30, 0.075, 0.16 * k) * 0.60;
    return snow * (1.0 - smoothstep(0.80, 0.97, n.y));
}

float SmoothRain(float3 n, float clock, float speed, float slant, float amount)
{
    float pixel;
    float2 u = FallUV(n, pixel);
    bool moving = CloudClockOk();
    float t = FallTime(clock) * speed;
    float rain = 0.0;
    rain += StreakLayer(u, t, moving, pixel, slant, 10.0, 46.0, 2.6, 0.34, 0.030, 0.50) * 0.60;
    rain += StreakLayer(u, t, moving, pixel, slant, 11.0, 28.0, 3.4, 0.38, 0.035, 0.42) * 0.80;
    rain += StreakLayer(u, t, moving, pixel, slant, 12.0, 15.0, 4.5, 0.42, 0.045, 0.32) * 1.00;
    rain *= 1.0 - smoothstep(0.80, 0.97, n.y);
    return 1.0 - exp(-rain * amount * 0.6);
}
