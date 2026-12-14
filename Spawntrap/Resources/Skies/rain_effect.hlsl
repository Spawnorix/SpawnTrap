    float clock = TIME;

    float2 deck = (n.xz / (abs(n.y) + 0.30)) * 1.2;
    float cloud = saturate((Cloud(deck) * 0.7) + (Cloud((deck * 2.3) + 40.0) * 0.3));
    float3 sky = lerp(float3(0.14, 0.16, 0.19), float3(0.34, 0.37, 0.42), smoothstep(0.25, 0.80, cloud));
    float haze = pow(1.0 - saturate(abs(n.y)), 4.0);
    sky = lerp(sky, float3(0.40, 0.43, 0.47), haze * 0.60);
    sky *= DARK;

#if !ENV
#if SMOOTH
    float rain = SmoothRain(n, clock, SPEED * 2.0, SLANT, RAIN);
#else
    float2 screen = i.position.xy * G[50].xy;
    float rain = Downpour(screen, G[50].y / G[50].x, clock);
#endif

    sky += rain * float3(0.50, 0.55, 0.62) * (0.66 - (0.30 * haze));
    sky = lerp(sky, float3(0.40, 0.43, 0.47), haze * 0.08 * MIST);
#endif
    return sky;
