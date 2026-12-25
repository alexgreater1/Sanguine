// (127) Blood in fire: where the game's fires and burning body parts are (FlowCore.FireBlood.cs), up to 8 at once.
// _CFHeatK = x how many, y = the strength setting. _CFHeat0-7 = (world x, y, z, radius m); _CFHeatS0/1 = their heat 0..1.
// Heat at a point: full within 55 % of the radius, none past it; things more than a little above or below count farther
// off (a fire 30 cm under a ledge doesn't boil the blood on it).
#ifndef CARLFLOW_FIRE_INCLUDED
#define CARLFLOW_FIRE_INCLUDED

float4 _CFHeatK;
float4 _CFHeat0, _CFHeat1, _CFHeat2, _CFHeat3, _CFHeat4, _CFHeat5, _CFHeat6, _CFHeat7;
float4 _CFHeatS0, _CFHeatS1;

float HeatOne(float3 w, float4 hc, float s)
{
    float3 d = (w - hc.xyz) * float3(1.0, 2.5, 1.0);
    float r = max(hc.w, 0.05);
    return s * (1.0 - smoothstep(0.55 * r, r, length(d)));
}

// (133) spilt fuel at the gas station (FlowCore.Hazards.cs): _CFFuelK.x = how many puddles, _CFFuel0-7 = (world x, y, z, radius m).
// How much of the rinse-water layer here is fuel (0..1): it is tinted like gasoline. Branchless, as HeatAt.
float4 _CFFuelK;
float4 _CFFuel0, _CFFuel1, _CFFuel2, _CFFuel3, _CFFuel4, _CFFuel5, _CFFuel6, _CFFuel7;
float FuelOne(float3 w, float4 f, float on)
{
    float2 d = w.xz - f.xz;
    return on * (1.0 - smoothstep(f.w * 0.75, f.w * 1.45 + 0.15, length(d))) * step(abs(w.y - f.y), 0.6);
}
float FuelAt(float3 w)
{
    float n = _CFFuelK.x;
    float h = FuelOne(w, _CFFuel0, step(0.5, n));
    h = max(h, FuelOne(w, _CFFuel1, step(1.5, n)));
    h = max(h, FuelOne(w, _CFFuel2, step(2.5, n)));
    h = max(h, FuelOne(w, _CFFuel3, step(3.5, n)));
    h = max(h, FuelOne(w, _CFFuel4, step(4.5, n)));
    h = max(h, FuelOne(w, _CFFuel5, step(5.5, n)));
    h = max(h, FuelOne(w, _CFFuel6, step(6.5, n)));
    h = max(h, FuelOne(w, _CFFuel7, step(7.5, n)));
    return saturate(h);
}

float HeatAt(float3 w)
{
    float n = _CFHeatK.x;                     // (no branches in here: FXC crashed on them, in the sim and the surface)
    float h = HeatOne(w, _CFHeat0, _CFHeatS0.x) * step(0.5, n);
    h = max(h, HeatOne(w, _CFHeat1, _CFHeatS0.y) * step(1.5, n));
    h = max(h, HeatOne(w, _CFHeat2, _CFHeatS0.z) * step(2.5, n));
    h = max(h, HeatOne(w, _CFHeat3, _CFHeatS0.w) * step(3.5, n));
    h = max(h, HeatOne(w, _CFHeat4, _CFHeatS1.x) * step(4.5, n));
    h = max(h, HeatOne(w, _CFHeat5, _CFHeatS1.y) * step(5.5, n));
    h = max(h, HeatOne(w, _CFHeat6, _CFHeatS1.z) * step(6.5, n));
    h = max(h, HeatOne(w, _CFHeat7, _CFHeatS1.w) * step(7.5, n));
    return saturate(h);
}

#endif
