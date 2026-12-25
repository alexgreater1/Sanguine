using System;

namespace CarlFlow;

/// <summary>
/// (133) The gas station's hazard sounds, made here (the game's grenade blast is its own): a round pinging off sheet metal, fuel
/// spraying out of a hole, gas hissing out of a propane tank, the whoosh as fuel catches, a flame jet's roar, a piece of the
/// pump landing. Two of each, 24 kHz mono, faded at both ends. No Unity types, so it can be tested alone.
/// </summary>
internal static class HazardSound
{
    public const int Rate = 24000, Kinds = 67, Each = 2;
    public const int Ping = 0, Gush = 1, Hiss = 2, Whoosh = 3, Roar = 4, Clank = 5;
    public const int Saw = 6, SawCut = 7, Splash = 8;        // (137) the slaughterhouse: the band saw running, cutting into him, a body into the scald tank
    public const int Grind = 9, GrindBite = 10;              // (140) the meat grinder: its motor and auger churning, a bite of him forced through (wet churn, bone cracking, the motor labouring)
    // (146) the factory: the exhaust fan running (air throbbing at the blades' pass), its blades hacking into him, the conveyor running,
    // the crusher's rollers turning, a machine's start / stop button
    public const int FanDrone = 11, FanChop = 12, Belt = 13, Rollers = 14, Switch = 15;

    // (148) the building site: a steel bar going into him, the table saw running, the mixer turning, the load of blocks coming down, something into wet
    // concrete, a sling parting, a board knocked out of its nails, one block against another
    public const int Skewer = 16, TableSaw = 17, Mixer = 18, Blocks = 19, Plop = 20, Snap = 21, WoodKnock = 22, BlockKnock = 23;

    // (154) the subway: a stretch of the train running (played over one another), its horn, its brakes, current arcing (running), the first crack of it,
    // the escalator running, its comb chewing, the train's front meeting somebody
    public const int TrainRun = 24, Horn = 25, Squeal = 26, ArcBuzz = 27, Zap = 28, EscRun = 29, CombChew = 30, TrainHit = 31;

    // (161) the hospital: the robot's arm moving, its drill running, a strap's buckle, the lift running, its bell, the MRI's magnet
    public const int Servo = 32, DrillRun = 33, Buckle = 34, LiftRun = 35, Ding = 36, MagnetHum = 37;

    // (168) a part of him pulled off: his skin and meat tearing, a bone out of its joint; the surgeon's second arm moving, its claw closing
    public const int RipFlesh = 38, BonePop = 39, ClawMove = 40, ClawShut = 41;

    // (172) the surgeon's new tools: acid eating into him (running), him freezing (ice creaking), a frozen part of him shattering, the stapler
    public const int Fizz = 42, Creak = 43, Shatter = 44, StapleShot = 45;

    // (173) the defibrillator charging, firing; the hammer on him; the monitor: a beep, one long tone
    public const int Charge = 46, Thump = 47, Bonk = 48, Beep = 49, Flat = 50;

    // (179) the ski town's mountain: the avalanche's siren (one wail), snow coming down (running), a sled's runners (running), a great ball of snow bursting
    public const int Siren = 51, Rumble = 52, SledRun = 53, SnowBurst = 54;

    // (182) in the snow: a step packing it down (three kinds of it, six takes: one hears them all the time), wading through deep loose snow (two)
    public const int SnowStep = 55, SnowSteps = 3, SnowWade = 58, SnowWades = 2;

    // (184) a bit of glass on the floor; the easter eggs' voices: a cow, a rat, the yeti, the saucer (running), the buzzer of a certain board game
    public const int Clink = 60, Moo = 61, Squeak = 62, Growl = 63, Warble = 64, Buzzer = 65, Squawk = 66;      // (185: Squawk: a rubber chicken squeezed)

    public static float[] Make(int kind, int variant)
    {
        var rnd = new Random(7717 + kind * 131 + variant * 17);
        float R() => (float)rnd.NextDouble();
        float N() => R() * 2f - 1f;
        float len = kind switch { Ping => 0.55f, Gush => 2.2f, Hiss => 2.2f, Whoosh => 1.5f, Roar => 2.6f, Saw => 2.3f, SawCut => 1.0f, Splash => 1.2f, Grind => 2.4f, GrindBite => 1.5f,
                                  FanDrone => 2.6f, FanChop => 0.9f, Belt => 2.4f, Rollers => 2.4f, Switch => 0.3f,
                                  Skewer => 0.6f, TableSaw => 2.3f, Mixer => 2.5f, Blocks => 2.2f, Plop => 0.6f, Snap => 0.7f, WoodKnock => 0.6f, BlockKnock => 0.35f,
                                  TrainRun => 1.5f, Horn => 1.9f, Squeal => 1.6f, ArcBuzz => 0.8f, Zap => 0.7f, EscRun => 2.4f, CombChew => 0.8f, TrainHit => 1.1f,
                                  Servo => 1.0f, DrillRun => 1.1f, Buckle => 0.4f, LiftRun => 1.5f, Ding => 1.6f, MagnetHum => 2.3f, RipFlesh => 0.75f, BonePop => 0.4f, ClawMove => 1.0f, ClawShut => 0.45f, Fizz => 1.6f, Creak => 1.0f, Shatter => 1.4f, StapleShot => 0.30f, Siren => 4.2f, Rumble => 2.8f, SledRun => 1.8f, SnowBurst => 1.7f, SnowStep or SnowStep + 1 or SnowStep + 2 => 0.34f, SnowWade or SnowWade + 1 => 0.70f, Charge => 0.95f, Thump => 0.55f, Bonk => 0.35f, Beep => 0.11f, Flat => 2.4f, Clink => 0.40f, Moo => 1.7f, Squeak => 0.42f, Growl => 1.6f, Warble => 2.4f, Buzzer => 0.75f, Squawk => 0.80f, _ => 0.7f };
        int n = (int)(len * Rate);
        var o = new float[n];

        void Ring(int from, float hz, float decay, float amp)
        {
            int most = (int)(decay * 6f * Rate);
            float w = 2f * MathF.PI * hz / Rate, ph = R() * 6.283f;
            for (int k = 0; k < most && from + k < n; k++)
                o[from + k] += amp * MathF.Exp(-k / (decay * Rate)) * MathF.Sin(ph + w * k);
        }

        switch (kind)
        {
            case Ping:
            {
                // a click, then thin sheet metal ringing at a few unrelated pitches, the highest dying first
                for (int k = 0; k < 90; k++) o[k] += N() * (1f - k / 90f) * 0.8f;
                float b = 1500f + 700f * R();
                Ring(0, b, 0.11f, 0.5f);
                Ring(0, b * 2.31f, 0.06f, 0.35f);
                Ring(0, b * 3.87f, 0.035f, 0.25f);
                Ring(0, b * 0.53f, 0.16f, 0.22f);
                break;
            }
            case Gush:
            case Hiss:
            {
                // noise: for fuel low and wet (splatter on top), for gas high and even
                bool gas = kind == Hiss;
                float lp = 0f, lp2 = 0f, flut = 1f, flutTo = 1f;
                float a = gas ? 0.55f : 0.12f;                  // one-pole low pass
                for (int i = 0; i < n; i++)
                {
                    if (i % (gas ? 900 : 380) == 0) flutTo = gas ? 0.85f + 0.3f * R() : 0.45f + 0.9f * R();
                    flut += (flutTo - flut) * (gas ? 0.002f : 0.006f);
                    float x = N();
                    lp += (x - lp) * a;
                    lp2 += (lp - lp2) * 0.02f;
                    float s = gas ? (lp - lp2 * 1.6f) * 0.9f : lp * 1.4f;   // (gas: its lows taken off)
                    o[i] += s * flut;
                }
                if (!gas)
                {
                    float t = 0f;
                    while (t < len) { t += -MathF.Log(1f - R() * 0.999f) / 45f; Ring((int)(t * Rate), 350f + 900f * R(), 0.006f + 0.01f * R(), 0.25f + 0.3f * R()); }
                }
                break;
            }
            case Whoosh:
            {
                // a gust: noise opening up and closing again, a low thump under it
                float lp = 0f, cut;
                for (int i = 0; i < n; i++)
                {
                    float u = i / (float)n;
                    float env = u < 0.08f ? u / 0.08f : MathF.Exp(-(u - 0.08f) * 3.2f);
                    cut = 0.02f + 0.35f * env;
                    lp += (N() - lp) * cut;
                    o[i] += lp * env * 1.6f;
                    o[i] += MathF.Sin(2f * MathF.PI * (48f + 30f * env) * i / Rate) * env * env * 0.55f;
                }
                break;
            }
            case Roar:
            {
                // a flame jet: low rough noise, unsteady, crackling
                float lp = 0f, lp2 = 0f, sw = 1f, swTo = 1f;
                for (int i = 0; i < n; i++)
                {
                    if (i % 700 == 0) swTo = 0.6f + 0.6f * R();
                    sw += (swTo - sw) * 0.004f;
                    lp += (N() - lp) * 0.09f;
                    lp2 += (lp - lp2) * 0.05f;
                    o[i] += (lp * 0.9f + lp2 * 2.2f) * sw;
                }
                float t = 0f;
                while (t < len) { t += -MathF.Log(1f - R() * 0.999f) / 70f; Ring((int)(t * Rate), 1800f + 3500f * R(), 0.0006f + 0.001f * R(), 0.12f + 0.2f * R()); }
                break;
            }
            case Saw:
            {
                // a band saw idling: the motor's hum (60 Hz and its partials, a little unsteady), the blade's thin whine and hiss
                float lp = 0f, lp2 = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, wob = 1f + 0.004f * MathF.Sin(t * 5.1f);
                    float hum = 0.5f * MathF.Sin(2f * MathF.PI * 60f * wob * t) + 0.3f * MathF.Sin(2f * MathF.PI * 120f * wob * t) + 0.18f * MathF.Sin(2f * MathF.PI * 180f * wob * t + 0.6f);
                    float whine = 0.1f * MathF.Sin(2f * MathF.PI * 1870f * wob * t) + 0.05f * MathF.Sin(2f * MathF.PI * 3740f * wob * t + 1.1f);
                    lp += (N() - lp) * 0.3f; lp2 += (lp - lp2) * 0.04f;
                    o[i] += hum * 0.7f + whine + (lp - lp2) * 0.22f;
                }
                break;
            }
            case SawCut:
            {
                // the blade dragging through meat and bone: a wet grinding buzz rising in pitch as it bites, grit
                float lp = 0f, ph = 0f;
                for (int i = 0; i < n; i++)
                {
                    float u = i / (float)n, env = u < 0.05f ? u / 0.05f : MathF.Exp(-(u - 0.05f) * 2.6f);
                    float hz = 210f + 160f * MathF.Sin(u * 7f) * MathF.Exp(-u * 2f) + 90f * u;
                    ph += 2f * MathF.PI * hz / Rate;
                    float saw = (ph / (2f * MathF.PI)) % 1f * 2f - 1f;          // (a sawtooth: harsh)
                    lp += (N() - lp) * 0.45f;
                    o[i] += (saw * 0.45f + lp * 0.55f * (0.6f + 0.4f * MathF.Sin(ph * 0.031f))) * env;
                }
                float tt = 0.02f;
                while (tt < len * 0.8f) { tt += -MathF.Log(1f - R() * 0.999f) / 50f; Ring((int)(tt * Rate), 900f + 2500f * R(), 0.004f, 0.2f + 0.2f * R()); }
                break;
            }
            case Splash:
            {
                // a body into water: a low thump, a burst of spray, droplets falling back
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float u = i / (float)n, env = u < 0.02f ? u / 0.02f : MathF.Exp(-(u - 0.02f) * 6f);
                    lp += (N() - lp) * (0.15f + 0.5f * env);
                    o[i] += lp * env * 1.2f + MathF.Sin(2f * MathF.PI * 70f * i / Rate) * MathF.Exp(-u * 18f) * 0.6f;
                }
                float tt = 0.08f;
                while (tt < len * 0.85f) { tt += -MathF.Log(1f - R() * 0.999f) / 40f; Ring((int)(tt * Rate), 700f + 1800f * R(), 0.008f + 0.012f * R(), 0.15f * MathF.Exp(-tt * 2f)); }
                break;
            }
            case Grind:
            {
                // the grinder running: a heavy low motor (50 Hz, rough partials) and a gearbox whine, the auger turning ~2.5x a second:
                // each turn a wet churning swell of low noise and a soft knock of its flight; now and then a gritty scrape
                float lp = 0f, lp2 = 0f, bp = 0f, bpv = 0f, ph = 0f;
                float turn = 2.5f + 0.3f * R();
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, wob = 1f + 0.006f * MathF.Sin(t * 3.7f) + 0.003f * MathF.Sin(t * 11.3f);
                    ph += 2f * MathF.PI * 50f * wob / Rate;
                    float motor = 0.55f * MathF.Sin(ph) + 0.32f * MathF.Sin(2f * ph + 0.4f) + 0.22f * MathF.Sin(3f * ph + 1.3f) + 0.12f * MathF.Sin(5f * ph + 2.1f);
                    motor = MathF.Tanh(motor * 1.6f);                                // (rough, not a clean hum)
                    float whine = 0.06f * MathF.Sin(2f * MathF.PI * 615f * wob * t) + 0.03f * MathF.Sin(2f * MathF.PI * 1230f * wob * t + 0.7f);
                    float cyc = (t * turn) % 1f, swell = 0.35f + 0.65f * MathF.Pow(MathF.Sin(MathF.PI * cyc), 2f);
                    lp += (N() - lp) * 0.06f; lp2 += (lp - lp2) * 0.02f;
                    // a band of wet noise round 260 Hz, opening with each turn
                    float f = 2f * MathF.Sin(MathF.PI * (220f + 120f * swell) / Rate);
                    float x = N();
                    bp += f * bpv; bpv += f * (x - bp - 0.25f * bpv);
                    o[i] += motor * 0.55f + whine + (lp * 1.2f - lp2 * 0.8f) * swell * 0.6f + bpv * 0.35f * swell;
                }
                // the flight knocking once a turn, a scrape now and then
                for (float t = 0.1f * R(); t < len; t += 1f / turn) Ring((int)(t * Rate), 120f + 40f * R(), 0.03f, 0.35f);
                float ts = 0.2f;
                while (ts < len) { ts += -MathF.Log(1f - R() * 0.999f) / 6f; int a = (int)(ts * Rate); for (int k = 0; k < 1800 && a + k < n; k++) o[a + k] += N() * 0.12f * MathF.Sin(MathF.PI * k / 1800f); }
                break;
            }
            case GrindBite:
            {
                // a bite of him forced into the auger: the motor labours (its pitch sags and comes back), a thick wet churning squelch,
                // bones cracking in it (sharp snaps with a dull knock under each), a last gurgle as it goes through
                float lp = 0f, lp2 = 0f, ph = 0f, bp = 0f, bpv = 0f;
                for (int i = 0; i < n; i++)
                {
                    float u = i / (float)n, t = i / (float)Rate;
                    float sag = MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.4f));
                    float env = u < 0.03f ? u / 0.03f : MathF.Exp(-(u - 0.03f) * 1.6f);
                    ph += 2f * MathF.PI * (50f - 14f * sag) / Rate;
                    float motor = MathF.Tanh((0.6f * MathF.Sin(ph) + 0.35f * MathF.Sin(2f * ph + 0.5f) + 0.25f * MathF.Sin(3f * ph + 1.1f)) * (1.6f + 1.2f * sag));
                    // squelch: noise through a resonance sweeping up and down (meat squeezed), chopped by the flights
                    float sweep = 280f + 520f * MathF.Abs(MathF.Sin(t * 9.5f + 0.7f * MathF.Sin(t * 23f)));
                    float f = 2f * MathF.Sin(MathF.PI * sweep / Rate);
                    float x = N();
                    bp += f * bpv; bpv += f * (x - bp - 0.18f * bpv);
                    float chop = 0.5f + 0.5f * MathF.Sin(t * 2f * MathF.PI * 7.5f);
                    lp += (N() - lp) * 0.08f; lp2 += (lp - lp2) * 0.03f;
                    o[i] += motor * 0.45f * (0.7f + 0.3f * env) + bpv * 0.42f * env * (0.4f + 0.6f * chop) + (lp - lp2 * 0.5f) * 0.9f * env;
                }
                // bones snapping in it
                int cracks = 3 + (int)(5f * R());
                for (int c = 0; c < cracks; c++)
                {
                    int a = (int)((0.06f + 0.85f * R() * R()) * len * Rate);
                    int w = 60 + (int)(220f * R());
                    for (int k = 0; k < w && a + k < n; k++) o[a + k] += N() * 0.9f * (1f - k / (float)w);
                    Ring(a, 1100f + 2400f * R(), 0.004f + 0.004f * R(), 0.35f);
                    Ring(a, 85f + 50f * R(), 0.03f, 0.6f);
                }
                // the gurgle at the end
                float tg = len * (0.55f + 0.2f * R());
                for (int k = 0; k < 6; k++) Ring((int)((tg + 0.07f * k + 0.03f * R()) * Rate), 180f + 260f * R(), 0.02f + 0.02f * R(), 0.25f * (1f - k / 7f));
                break;
            }
            case FanDrone:
            {
                // a big exhaust fan: air rushing (low noise), throbbing at the blades' pass (6 blades, ~2.4 turns a second), the motor's hum
                // under it, a faint whistle off the guard
                float lp = 0f, lp2 = 0f, ph = 0f;
                float pass = 14f + 1.5f * R();
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, wob = 1f + 0.01f * MathF.Sin(t * 1.7f);
                    lp += (N() - lp) * 0.10f; lp2 += (lp - lp2) * 0.025f;
                    float throb = 0.55f + 0.45f * MathF.Pow(0.5f + 0.5f * MathF.Sin(2f * MathF.PI * pass * wob * t), 2f);
                    ph += 2f * MathF.PI * 50f * wob / Rate;
                    float hum = 0.22f * MathF.Sin(ph) + 0.12f * MathF.Sin(2f * ph + 0.3f) + 0.06f * MathF.Sin(3f * ph + 1.2f);
                    float whistle = 0.025f * MathF.Sin(2f * MathF.PI * 940f * wob * t);
                    o[i] += (lp * 1.3f + lp2 * 1.8f) * throb + MathF.Sin(2f * MathF.PI * pass * t) * 0.18f * throb + hum + whistle;
                }
                break;
            }
            case FanChop:
            {
                // its blades hacking into him: three or four heavy whacks at the blades' pass, each a dull thud, a wet slap and a tick of steel,
                // then a spatter of wet bits
                int hits = 3 + (int)(2f * R());
                for (int h = 0; h < hits; h++)
                {
                    int a = (int)((0.012f + h * (0.065f + 0.01f * R())) * Rate);
                    float k = 1f - 0.18f * h;
                    Ring(a, 80f + 40f * R(), 0.045f, 0.9f * k);
                    Ring(a, 2300f + 900f * R(), 0.008f, 0.3f * k);
                    float lp = 0f;
                    int w = 260 + (int)(200f * R());
                    for (int j = 0; j < w && a + j < n; j++) { lp += (N() - lp) * 0.35f; o[a + j] += lp * 1.4f * k * (1f - j / (float)w); }
                }
                float tt = 0.25f;
                while (tt < len * 0.9f) { tt += -MathF.Log(1f - R() * 0.999f) / 28f; Ring((int)(tt * Rate), 400f + 1500f * R(), 0.006f + 0.01f * R(), 0.22f * MathF.Exp(-tt * 3f)); }
                break;
            }
            case Belt:
            {
                // a conveyor running: its motor's whine, the rollers under the belt clacking past, a dry rumble
                float lp = 0f, lp2 = 0f, ph = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, wob = 1f + 0.005f * MathF.Sin(t * 2.3f);
                    ph += 2f * MathF.PI * 118f * wob / Rate;
                    lp += (N() - lp) * 0.05f; lp2 += (lp - lp2) * 0.01f;
                    o[i] += 0.16f * MathF.Sin(ph) + 0.08f * MathF.Sin(2f * ph + 0.9f) + 0.04f * MathF.Sin(2f * MathF.PI * 1420f * wob * t) + (lp - lp2) * 0.9f;
                }
                for (float t = 0.05f * R(); t < len; t += 0.11f + 0.04f * R())
                {
                    int a = (int)(t * Rate);
                    Ring(a, 900f + 500f * R(), 0.004f, 0.28f);
                    Ring(a, 170f + 60f * R(), 0.015f, 0.25f);
                }
                break;
            }
            case Rollers:
            {
                // the crusher turning: a heavy low drone, the flutes grinding past each other (~8 a second), a knock now and then
                float lp = 0f, lp2 = 0f, ph = 0f, bp = 0f, bpv = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, wob = 1f + 0.008f * MathF.Sin(t * 2.9f);
                    ph += 2f * MathF.PI * 33f * wob / Rate;
                    float motor = MathF.Tanh((0.6f * MathF.Sin(ph) + 0.35f * MathF.Sin(2f * ph + 0.5f) + 0.25f * MathF.Sin(3f * ph + 1.4f)) * 1.8f);
                    float flute = 0.5f + 0.5f * MathF.Sin(2f * MathF.PI * 8f * wob * t);
                    float f = 2f * MathF.Sin(MathF.PI * (240f + 90f * flute) / Rate);
                    float x = N();
                    bp += f * bpv; bpv += f * (x - bp - 0.22f * bpv);
                    lp += (N() - lp) * 0.04f; lp2 += (lp - lp2) * 0.015f;
                    o[i] += motor * 0.5f + bpv * 0.3f * (0.4f + 0.6f * flute) + (lp - lp2 * 0.7f) * 0.8f;
                }
                float tk = 0.2f;
                while (tk < len) { tk += -MathF.Log(1f - R() * 0.999f) / 2.5f; Ring((int)(tk * Rate), 95f + 40f * R(), 0.04f, 0.45f); Ring((int)(tk * Rate), 1300f + 900f * R(), 0.006f, 0.2f); }
                break;
            }
            case Switch:
            {
                // a heavy push button: a sharp click, a contactor clunking in behind it
                for (int k = 0; k < 70; k++) o[k] += N() * (1f - k / 70f) * 0.7f;
                Ring(0, 3100f + 600f * R(), 0.004f, 0.4f);
                int a = (int)((0.035f + 0.015f * R()) * Rate);
                Ring(a, 160f + 40f * R(), 0.03f, 0.7f);
                Ring(a, 850f + 200f * R(), 0.012f, 0.3f);
                for (int k = 0; k < 140 && a + k < n; k++) o[a + k] += N() * (1f - k / 140f) * 0.35f;
                break;
            }
            case Skewer:
            {
                // a bar punched into him: a dull thump, the skin giving (a short tear of noise falling in pitch), the wet slide down it, the steel ringing softly
                Ring(0, 74f + 18f * R(), 0.05f, 0.75f);
                float lp = 0f, bp = 0f, bpv = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, tear = t < 0.012f ? t / 0.012f : MathF.Exp(-(t - 0.012f) * 26f), slide = t < 0.05f ? 0f : MathF.Exp(-(t - 0.05f) * 5.5f);
                    float hz = 2100f * MathF.Exp(-t * 9f) + 330f + 130f * MathF.Sin(t * 41f), f = 2f * MathF.Sin(MathF.PI * Math.Min(hz, 5000f) / Rate), x = N();
                    bp += f * bpv; bpv += f * (x - bp - 0.35f * bpv);
                    lp += (x - lp) * 0.12f;
                    o[i] += bpv * (0.42f * tear + 0.62f * slide * (0.6f + 0.4f * MathF.Sin(t * 93f))) + lp * 0.8f * tear;
                }
                float b = 640f + 160f * R();
                Ring((int)(0.004f * Rate), b, 0.09f, 0.10f); Ring((int)(0.004f * Rate), b * 2.76f, 0.05f, 0.06f);
                for (int k = 0; k < 2; k++) { int a = (int)((0.015f + 0.05f * R()) * Rate); for (int j = 0; j < 110 && a + j < n; j++) o[a + j] += N() * 0.5f * (1f - j / 110f); Ring(a, 190f + 90f * R(), 0.012f, 0.35f); }
                break;
            }
            case TableSaw:
            {
                // a circular saw running free: the motor (100 Hz and up), the teeth's even high whirr, air hissing off it
                float lp = 0f, lp2 = 0f, ph = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, wob = 1f + 0.003f * MathF.Sin(t * 6.3f);
                    ph += 2f * MathF.PI * 98f * wob / Rate;
                    float motor = 0.4f * MathF.Sin(ph) + 0.28f * MathF.Sin(2f * ph + 0.4f) + 0.18f * MathF.Sin(4f * ph + 1.2f);
                    float whirr = 0.14f * MathF.Sin(ph * 11.5f) + 0.10f * MathF.Sin(ph * 23f + 0.8f) + 0.05f * MathF.Sin(ph * 34.5f);
                    lp += (N() - lp) * 0.5f; lp2 += (lp - lp2) * 0.08f;
                    o[i] += motor * 0.6f + whirr * (0.8f + 0.2f * MathF.Sin(t * 19f)) + (lp - lp2) * 0.3f;
                }
                break;
            }
            case Mixer:
            {
                // the mixer: a small engine chugging, the drum's gear ticking round, a wet load sliding and slapping over in it ~0.8 times a second
                float lp = 0f, lp2 = 0f, ph = 0f;
                float turn = 0.8f + 0.06f * R();
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, wob = 1f + 0.012f * MathF.Sin(t * 4.1f);
                    ph += 2f * MathF.PI * 27f * wob / Rate;
                    float chug = MathF.Pow(0.5f + 0.5f * MathF.Sin(ph), 3f);
                    float eng = MathF.Tanh((MathF.Sin(ph) + 0.5f * MathF.Sin(2f * ph + 0.6f) + 0.35f * MathF.Sin(4f * ph + 1.9f)) * 1.3f);
                    float cyc = (t * turn) % 1f, slosh = cyc < 0.45f ? MathF.Sin(MathF.PI * cyc / 0.45f) : 0f;
                    lp += (N() - lp) * 0.16f; lp2 += (lp - lp2) * 0.03f;
                    o[i] += eng * 0.34f + (lp - lp2) * (0.45f * chug + 1.0f * slosh * slosh);
                }
                for (float t = 0f; t < len; t += 0.082f + 0.01f * R()) Ring((int)(t * Rate), 1050f + 300f * R(), 0.004f, 0.10f);
                for (float t = 0.45f / turn; t < len; t += 1f / turn) { Ring((int)(t * Rate), 105f + 30f * R(), 0.04f, 0.45f); for (int k = 0; k < 4; k++) Ring((int)((t + 0.03f * k + 0.02f * R()) * Rate), 260f + 380f * R(), 0.015f, 0.18f); }
                break;
            }
            case Blocks:
            {
                // half a ton of concrete blocks coming down: a deep boom, a crack, then blocks knocking and tumbling over each other, grit settling
                Ring(0, 38f + 6f * R(), 0.16f, 0.9f); Ring(0, 71f + 10f * R(), 0.09f, 0.55f);
                float lp = 0f, lp2 = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate;
                    lp += (N() - lp) * (0.08f + 0.5f * MathF.Exp(-t * 22f)); lp2 += (lp - lp2) * 0.05f;
                    o[i] += lp * 1.3f * MathF.Exp(-t * 11f) + (lp - lp2) * 1.1f * MathF.Exp(-t * 1.9f);
                }
                int knocks = 26 + (int)(8f * R());
                for (int k = 0; k < knocks; k++)
                {
                    float t = 0.02f + 1.5f * MathF.Pow(R(), 1.4f), a = 0.95f * MathF.Exp(-t * 1.0f) * (0.45f + 0.55f * R());
                    int at = (int)(t * Rate); float b = 420f + 520f * R();
                    Ring(at, b, 0.011f, a * 0.6f); Ring(at, b * 2.13f, 0.006f, a * 0.35f); Ring(at, 120f + 60f * R(), 0.02f, a * 0.8f);
                    for (int j = 0; j < 150 && at + j < n; j++) o[at + j] += N() * a * 0.5f * (1f - j / 150f);
                }
                break;
            }
            case Plop:
            {
                // something heavy into thick wet concrete: a soft thud, the hole closing with a gulp falling and rising in pitch, a slap of slurry
                float lp = 0f, ph = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, env = t < 0.006f ? t / 0.006f : MathF.Exp(-(t - 0.006f) * 15f);
                    lp += (N() - lp) * 0.10f;
                    o[i] += lp * 2.0f * env;
                    float g = t < 0.05f ? 0f : MathF.Sin(MathF.PI * Math.Min(1f, (t - 0.05f) / 0.16f)), hz = 210f - 900f * MathF.Max(0f, t - 0.05f) * (t < 0.12f ? 1f : 0f) + (t >= 0.12f ? 1500f * (t - 0.12f) : 0f);
                    ph += 2f * MathF.PI * Math.Clamp(hz, 90f, 420f) / Rate;
                    if (t < 0.21f) o[i] += MathF.Sin(ph) * g * 0.8f;
                }
                Ring(0, 82f + 15f * R(), 0.045f, 0.9f);
                for (int k = 0; k < 6; k++) Ring((int)((0.1f + 0.3f * R()) * Rate), 300f + 600f * R(), 0.008f + 0.008f * R(), 0.2f);
                break;
            }
            case Snap:
            {
                // a sling parting under load: a whip crack, the rope thrumming as it springs back
                for (int k = 0; k < 220 && k < n; k++) o[k] += N() * 1.3f * MathF.Exp(-k / 55f);
                Ring(0, 1700f + 600f * R(), 0.006f, 0.6f);
                float b = 62f + 14f * R();
                for (int h = 1; h < 7; h++) Ring((int)(0.004f * Rate), b * h * (1f + 0.004f * h * h), 0.16f / h, 0.5f / h);
                float lp = 0f;
                for (int i = 0; i < n; i++) { float t = i / (float)Rate; lp += (N() - lp) * 0.3f; o[i] += lp * 0.5f * MathF.Exp(-MathF.Pow((t - 0.09f) / 0.045f, 2f)); }
                break;
            }
            case WoodKnock:
            {
                // a board breaking out of its nails: the knock, a splintering creak, nails squealing
                Ring(0, 240f + 60f * R(), 0.022f, 0.9f); Ring(0, 610f + 120f * R(), 0.012f, 0.5f); Ring(0, 118f, 0.03f, 0.6f);
                for (int k = 0; k < 130; k++) o[k] += N() * (1f - k / 130f) * 0.8f;
                float t = 0.012f;
                while (t < 0.24f) { t += 0.004f + 0.022f * R(); int a = (int)(t * Rate); float w = 0.55f * MathF.Exp(-t * 9f); for (int j = 0; j < 45 && a + j < n; j++) o[a + j] += N() * w * (1f - j / 45f); Ring(a, 900f + 1700f * R(), 0.004f, w * 0.5f); }
                float ph = 0f;
                for (int i = (int)(0.03f * Rate); i < (int)(0.15f * Rate) && i < n; i++) { float u = (i / (float)Rate - 0.03f) / 0.12f; ph += 2f * MathF.PI * (1350f + 500f * u + 60f * MathF.Sin(u * 60f)) / Rate; o[i] += MathF.Sin(ph) * 0.12f * MathF.Sin(MathF.PI * u); }
                break;
            }
            case TrainRun:
            {
                // steel on steel: a deep roll, a grinding hiss over it, wheels over the rail joints in pairs
                float a = 0f, b1 = 0f, b2 = 0f, h = 0f, ph = 0f, amp = 1f, to = 1f;
                for (int i = 0; i < n; i++)
                {
                    if (i % 700 == 0) to = 0.6f + 0.8f * R();
                    amp += (to - amp) * 0.003f;
                    float x = N(); a += (x - a) * 0.012f; b1 += (x - b1) * 0.08f; b2 += (b1 - b2) * 0.03f; h += (x - h) * 0.5f;
                    ph += 2f * MathF.PI * (47f + 3f * amp) / Rate;
                    o[i] += (a * 5.5f + (b1 - b2) * 1.1f + (x - h) * 0.10f + MathF.Sin(ph) * 0.16f) * amp;
                }
                for (float t = 0.12f + 0.1f * R(); t < len - 0.2f; t += 0.55f + 0.1f * R())
                    foreach (var e in new[] { 0f, 0.13f }) { int at = (int)((t + e) * Rate); Ring(at, 74f + 10f * R(), 0.035f, 0.75f); Ring(at, 310f + 60f * R(), 0.012f, 0.35f); Ring(at, 1150f + 300f * R(), 0.006f, 0.16f); }
                break;
            }
            case Horn:
            {
                // two reeds a little out of tune with one another, swelling and falling off, the tunnel answering
                float f1 = 311f, f2 = variant == 0 ? 370f : 415f, p1 = 0f, p2 = 0f;
                var dry = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, e = Math.Clamp(t / 0.09f, 0f, 1f) * Math.Clamp((1.25f - t) / 0.12f, 0f, 1f), bend = 1f - 0.03f * MathF.Exp(-t * 12f);
                    p1 += f1 * bend / Rate; p2 += f2 * bend / Rate; p1 -= MathF.Floor(p1); p2 -= MathF.Floor(p2);
                    float s = 0f; for (int k = 1; k <= 7; k++) s += (MathF.Sin(2f * MathF.PI * p1 * k) + MathF.Sin(2f * MathF.PI * p2 * k)) / (k < 3 ? 1.6f : k);
                    dry[i] = MathF.Tanh(s * 0.7f) * e;
                }
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float w = dry[i]; foreach (var (d, g) in new[] { (1900, 0.35f), (4300, 0.28f), (7700, 0.2f), (11900, 0.13f) }) if (i >= d) w += dry[i - d] * g;
                    lp += (w - lp) * 0.45f; o[i] = lp;
                }
                break;
            }
            case Squeal:
            {
                // brake shoes on the wheels: a few high tones that wander and beat, hiss under them
                float p1 = 0f, p2 = 0f, p3 = 0f, f = 2150f + 300f * R(), hp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, w = 1f + 0.012f * MathF.Sin(t * 21f) + 0.02f * MathF.Sin(t * 5.3f), am = 0.6f + 0.4f * MathF.Sin(t * 63f + 3f * MathF.Sin(t * 9f));
                    p1 += 2f * MathF.PI * f * w / Rate; p2 += 2f * MathF.PI * f * 1.335f * w / Rate; p3 += 2f * MathF.PI * f * 0.51f / Rate;
                    float x = N(); hp += (x - hp) * 0.4f;
                    o[i] = (MathF.Sin(p1) * 0.5f + MathF.Sin(p2) * 0.28f + MathF.Sin(p3) * 0.12f) * am + (x - hp) * 0.16f;
                }
                break;
            }
            case ArcBuzz:
            {
                // mains hum torn to shreds: the arc strikes a hundred times a second, crackling
                float ph = 0f, lp = 0f, g = 1f;
                for (int i = 0; i < n; i++)
                {
                    if (i % 190 == 0) g = R() < 0.2f ? 0.15f : 0.5f + 0.7f * R();
                    ph += 60f / Rate; ph -= MathF.Floor(ph);
                    float saw = ph < 0.5f ? 4f * ph - 1f : 3f - 4f * ph, st = MathF.Pow(MathF.Abs(saw), 6f);
                    float x = N(); lp += (x - lp) * 0.6f;
                    o[i] = g * (MathF.Sign(saw) * MathF.Pow(MathF.Abs(saw), 0.35f) * 0.35f + (x - lp * 0.7f) * st * 0.9f);
                }
                for (int k = 0; k < 26; k++) { int at = (int)(R() * (n - 300)); float w = 0.5f + R(); for (int j = 0; j < 40; j++) o[at + j] += N() * w * MathF.Exp(-j / 9f); }
                break;
            }
            case Zap:
            {
                // the first strike: a crack, a falling snarl
                for (int k = 0; k < 500; k++) o[k] += N() * 1.5f * MathF.Exp(-k / 120f);
                float ph = 0f, lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, e = MathF.Exp(-t * 6.5f); ph += (120f + 40f * e) / Rate; ph -= MathF.Floor(ph);
                    float x = N(); lp += (x - lp) * 0.35f; o[i] += e * ((ph < 0.32f ? 0.7f : -0.3f) + (x - lp) * (ph < 0.32f ? 1.1f : 0.15f));
                }
                Ring(0, 68f, 0.05f, 1.1f);
                break;
            }
            case EscRun:
            {
                // chain and rollers: a low motor, a tick at every step, a dry squeak somewhere in it
                float ph = 0f, ph2 = 0f, lp = 0f, lp2 = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate; ph += 2f * MathF.PI * 49f / Rate; ph2 += 2f * MathF.PI * 98.6f / Rate; float x = N(); lp += (x - lp) * 0.05f; lp2 += (lp - lp2) * 0.02f;
                    o[i] = MathF.Sin(ph) * 0.25f + MathF.Sin(ph2) * 0.16f + (lp - lp2) * 1.5f * (0.8f + 0.2f * MathF.Sin(t * 17f));
                }
                for (float t = 0.05f; t < len - 0.1f; t += 0.2f) { Ring((int)(t * Rate), 420f + 90f * R(), 0.007f, 0.35f); Ring((int)(t * Rate), 1500f + 500f * R(), 0.003f, 0.14f); }
                { float s = 0f; int a0 = (int)((0.7f + 0.6f * R()) * Rate); for (int i = 0; i < 0.16f * Rate && a0 + i < n; i++) { float u = i / (0.16f * Rate); s += 2f * MathF.PI * (1240f + 260f * u) / Rate; o[a0 + i] += MathF.Sin(s) * 0.10f * MathF.Sin(MathF.PI * u); } }
                break;
            }
            case CombChew:
            {
                // teeth going through something that isn't a shoe: a run of cracks, wet between them, the motor sagging
                float ph = 0f, lp = 0f, lp2 = 0f;
                for (int i = 0; i < n; i++) { float t = i / (float)Rate, e = MathF.Sin(MathF.PI * Math.Clamp(t / len, 0f, 1f)); ph += 2f * MathF.PI * (43f - 9f * e) / Rate; float x = N(); lp += (x - lp) * 0.07f; lp2 += (lp - lp2) * 0.25f; o[i] = MathF.Sin(ph) * 0.3f * e + lp2 * 2.2f * e * (0.5f + 0.5f * MathF.Sin(t * 88f)); }
                for (float t = 0.03f; t < len * 0.8f; t += 0.03f + 0.06f * R()) { int at = (int)(t * Rate); float w = 0.5f + 0.8f * R(); for (int j = 0; j < 90; j++) o[at + j] += N() * w * MathF.Exp(-j / 22f); Ring(at, 240f + 380f * R(), 0.006f, w * 0.7f); }
                break;
            }
            case TrainHit:
            {
                // tons of steel against a body: one flat boom, the front's sheet metal ringing, things that were inside him
                Ring(0, 52f, 0.10f, 1.6f); Ring(0, 96f, 0.05f, 1.1f); Ring(0, 187f, 0.09f, 0.35f); Ring(0, 431f, 0.05f, 0.2f); Ring(0, 760f, 0.03f, 0.14f);
                float lp = 0f, lp2 = 0f;
                for (int i = 0; i < n; i++) { float t = i / (float)Rate; float x = N(); lp += (x - lp) * 0.22f; lp2 += (x - lp2) * 0.05f; o[i] += lp * 2.0f * MathF.Exp(-t * 26f) + lp2 * 3.2f * MathF.Exp(-MathF.Pow((t - 0.16f) / 0.09f, 2f)) * (0.6f + 0.4f * MathF.Sin(t * 150f)); }
                for (int k = 0; k < 9; k++) Ring((int)((0.02f + 0.25f * R() * R()) * Rate), 260f + 500f * R(), 0.007f, 0.5f);
                break;
            }
            case Servo:
            {
                // a geared motor starting, turning evenly, stopping: a whine with its gears' teeth on it
                float p1 = 0f, p2 = 0f, lp = 0f, f = 410f + 60f * R();
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)n, e = Math.Clamp(t / 0.12f, 0f, 1f) * Math.Clamp((1f - t) / 0.2f, 0f, 1f), w = f * (0.72f + 0.28f * e);
                    p1 += 2f * MathF.PI * w / Rate; p2 += 2f * MathF.PI * w * 3.02f / Rate; float x = N(); lp += (x - lp) * 0.3f;
                    o[i] = (MathF.Sin(p1) * 0.5f + MathF.Sin(p2) * 0.18f * (0.7f + 0.3f * MathF.Sin(t * 260f)) + (x - lp) * 0.05f) * e;
                }
                break;
            }
            case DrillRun:
            {
                // a small motor at full speed: a buzz with many harmonics, a thin hiss over it
                float p1 = 0f, lp = 0f, f = 232f + 12f * R();
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate; p1 += f * (1f + 0.006f * MathF.Sin(t * 31f)) / Rate; p1 -= MathF.Floor(p1); float x = N(); lp += (x - lp) * 0.45f;
                    o[i] = MathF.Tanh((p1 < 0.35f ? 1.1f : -0.6f) + 0.8f * MathF.Sin(2f * MathF.PI * p1 * 5f)) * 0.42f + (x - lp) * 0.22f;
                }
                { float s = 0f; for (int i = 0; i < n; i++) { s += (o[i] - s) * 0.42f; o[i] = s; } }
                break;
            }
            case Buckle:
            {
                // webbing pulled tight, a click
                float lp = 0f; int at = (int)(0.17f * Rate);
                for (int i = 0; i < at; i++) { float u = i / (float)at; float x = N(); lp += (x - lp) * (0.12f + 0.3f * u); o[i] += lp * 0.5f * u; }
                for (int k = 0; k < 60; k++) o[at + k] += N() * (1f - k / 60f);
                Ring(at, 2100f + 400f * R(), 0.012f, 0.8f); Ring(at, 890f, 0.016f, 0.6f); Ring(at + 900, 1500f, 0.01f, 0.4f);
                break;
            }
            case LiftRun:
            {
                // the winding motor overhead and the car's shoes in their rails
                float p1 = 0f, p2 = 0f, lp = 0f, lp2 = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate; p1 += 2f * MathF.PI * 73f / Rate; p2 += 2f * MathF.PI * 219.4f / Rate; float x = N(); lp += (x - lp) * 0.06f; lp2 += (lp - lp2) * 0.02f;
                    o[i] = MathF.Sin(p1) * 0.3f + MathF.Sin(p2) * 0.08f + (lp - lp2) * 1.2f * (0.75f + 0.25f * MathF.Sin(t * 11f));
                }
                break;
            }
            case Ding:
            {
                // a bell bar struck once
                float b = 1046f; Ring(0, b, 0.26f, 0.8f); Ring(0, b * 2.756f, 0.09f, 0.3f); Ring(0, b * 5.4f, 0.03f, 0.15f); Ring(0, b * 1.003f, 0.24f, 0.4f);
                break;
            }
            case MagnetHum:
            {
                // the scanner: a deep hum, its pump chirping once a second or so
                float p1 = 0f, p2 = 0f, p3 = 0f, lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, beat = 0.7f + 0.3f * MathF.Sin(t * 6.5f); p1 += 2f * MathF.PI * 50f / Rate; p2 += 2f * MathF.PI * 100.4f / Rate; p3 += 2f * MathF.PI * 301f / Rate; float x = N(); lp += (x - lp) * 0.03f;
                    o[i] = (MathF.Sin(p1) * 0.5f + MathF.Sin(p2) * 0.35f + MathF.Sin(p3) * 0.08f) * beat + lp * 0.9f;
                }
                for (float t = 0.35f; t < len - 0.3f; t += 0.95f) { Ring((int)(t * Rate), 640f, 0.03f, 0.22f); Ring((int)((t + 0.11f) * Rate), 520f, 0.03f, 0.18f); }
                break;
            }
            case RipFlesh:
            {
                // skin and meat parting: a wet tear made of many small ones, quicker and then slower, low wet noise under it
                float lp = 0f, bp = 0f, bv = 0f, t = 0.01f;
                while (t < len - 0.12f)
                {
                    float u = t / len, rate = 0.0035f + 0.010f * R() * (0.4f + 1.2f * MathF.Abs(u - 0.45f));
                    t += rate;
                    int a = (int)(t * Rate), m = 30 + (int)(70f * R());
                    float w = (0.30f + 0.70f * R()) * MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.15f)), y = 0f, k = 0.18f + 0.35f * R();
                    for (int j = 0; j < m && a + j < n; j++) { y += (N() - y) * k; o[a + j] += y * w * (1f - j / (float)m); }
                }
                for (int i = 0; i < n; i++)
                {
                    float s = i / (float)n, f = 420f + 260f * MathF.Sin(s * 9f + variant) + 500f * s;
                    lp += (N() - lp) * 0.08f;
                    float q = 2f * MathF.Sin(MathF.PI * f / Rate); bv += q * (lp * 1.6f - bp - 0.55f * bv); bp += q * bv;
                    o[i] = o[i] * 0.8f + (lp * 0.9f + bp * 0.35f) * MathF.Sin(MathF.PI * s);
                }
                break;
            }
            case BonePop:
            {
                // a joint giving: a dull hollow pop, a crack of gristle over it, a wet suck after it
                float b = 92f + 22f * R(), ph = 0f;
                for (int i = 0; i < (int)(0.09f * Rate); i++) { float t = i / (float)Rate; ph += 2f * MathF.PI * (b + 130f * MathF.Exp(-t * 90f)) / Rate; o[i] += MathF.Sin(ph) * 1.3f * MathF.Exp(-t * 34f); }
                for (int k = 0; k < 5; k++) { int a = (int)((0.001f + 0.012f * k * R()) * Rate); float y = 0f; for (int j = 0; j < 70 && a + j < n; j++) { y += (N() - y) * 0.55f; o[a + j] += y * (1.0f - 0.15f * k) * (1f - j / 70f); } }
                Ring((int)(0.002f * Rate), 430f + 120f * R(), 0.007f, 0.6f);
                float lp = 0f, bp = 0f, bv = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, e = MathF.Exp(-MathF.Pow((t - 0.15f) / 0.06f, 2f)), f = 380f + 900f * MathF.Max(0f, t - 0.08f) / 0.2f, q = 2f * MathF.Sin(MathF.PI * MathF.Min(f, 2600f) / Rate);
                    lp += (N() - lp) * 0.2f; bv += q * (lp - bp - 0.5f * bv); bp += q * bv;
                    o[i] += bp * 0.45f * e;
                }
                break;
            }
            case ClawMove:
            {
                // the heavy arm: a hydraulic pump's whine under load, oil hissing through a valve
                float p1 = 0f, p2 = 0f, lp = 0f, hp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, f = 118f + 5f * MathF.Sin(t * 5.1f) + 2f * MathF.Sin(t * 23f), x = N();
                    p1 += 2f * MathF.PI * f / Rate; p2 += 2f * MathF.PI * f * 4.02f / Rate; lp += (x - lp) * 0.12f; hp += (x - hp) * 0.6f;
                    o[i] = MathF.Sin(p1) * 0.42f + MathF.Sin(p1 * 2f) * 0.22f + MathF.Sin(p2) * 0.10f * (1f + 0.4f * MathF.Sin(t * 41f)) + lp * 0.35f + (x - hp) * 0.05f;
                }
                break;
            }
            case ClawShut:
            {
                // its jaws closing: a rush of oil, steel meeting, something soft between it
                float lp = 0f;
                for (int i = 0; i < n; i++) { float t = i / (float)Rate; lp += (N() - lp) * 0.45f; o[i] += lp * 0.35f * MathF.Exp(-MathF.Pow((t - 0.07f) / 0.045f, 2f)); }
                int a = (int)(0.13f * Rate);
                Ring(a, 210f + 40f * R(), 0.03f, 0.8f); Ring(a, 640f + 90f * R(), 0.018f, 0.35f); Ring(a, 1480f, 0.008f, 0.2f); Ring(a, 88f, 0.05f, 0.7f);
                for (int k = 0; k < 90 && a + k < n; k++) o[a + k] += N() * 0.5f * (1f - k / 90f);
                break;
            }
            case Fizz:
            {
                // countless tiny bubbles bursting on a thin wet hiss
                float hp = 0f, lp = 0f;
                for (int i = 0; i < n; i++) { float x = N(); lp += (x - lp) * 0.45f; hp += (lp - hp) * 0.10f; o[i] += (lp - hp) * 0.20f * (0.8f + 0.2f * MathF.Sin(i * 0.0011f)); }
                int pops = (int)(len * 260f);
                for (int j = 0; j < pops; j++) { float a = R(); Ring((int)(R() * (n - 200)), 1400f + 3800f * R(), 0.0012f + 0.0022f * R(), 0.10f + 0.34f * a * a * a); }
                for (int j = 0; j < 14; j++) Ring((int)(R() * (n - 900)), 320f + 420f * R(), 0.007f + 0.006f * R(), 0.14f);
                break;
            }
            case Creak:
            {
                // ice taking hold: short dull cracks, closer and closer, and a groan under them
                float t0 = 0.02f;
                while (t0 < len - 0.12f)
                {
                    int from = (int)(t0 * Rate); float amp = 0.18f + 0.40f * R() * R(), hz = 700f + 1700f * R();
                    for (int k = 0; k < 160 && from + k < n; k++) o[from + k] += N() * amp * MathF.Exp(-k / 26f);
                    Ring(from, hz, 0.006f, amp * 0.8f); Ring(from, hz * 1.73f, 0.004f, amp * 0.5f);
                    t0 += 0.025f + 0.13f * R() * (1f - 0.5f * t0 / len);
                }
                float ph = 0f;
                for (int i = 0; i < n; i++) { float u = i / (float)n; ph += (90f + 60f * u) / Rate; o[i] += 0.10f * MathF.Sin(6.283f * ph + 2.2f * MathF.Sin(6.283f * ph * 2.01f)) * MathF.Sin(3.1416f * u); }
                break;
            }
            case Shatter:
            {
                // a heavy crack, then pieces, bright ones and thick ones, scattering and coming to rest
                float lp = 0f;
                for (int k = 0; k < n && k < Rate * 0.25f; k++) { lp += (N() - lp) * 0.35f; o[k] += lp * 1.5f * MathF.Exp(-k / (0.030f * Rate)); }
                Ring(0, 120f + 30f * R(), 0.05f, 0.7f);
                for (int j = 0; j < 90; j++)
                {
                    float w = R() * R(), hz = R() < 0.6f ? 1500f + 2900f * R() : 550f + 700f * R();
                    int from = (int)((0.004f + w * (len - 0.15f)) * Rate);
                    float amp = (0.10f + 0.26f * R()) * (1f - 0.75f * w);
                    Ring(from, hz, 0.008f + 0.022f * R(), amp); Ring(from, hz * (1.5f + 0.4f * R()), 0.006f + 0.01f * R(), amp * 0.6f);
                    for (int k = 0; k < 40 && from + k < n; k++) o[from + k] += N() * amp * 0.6f * (1f - k / 40f);
                }
                break;
            }
            case StapleShot:
            {
                // ka-chunk: the spring let go, the staple driven home, the lever back
                for (int k = 0; k < 240; k++) o[k] += N() * 0.7f * MathF.Exp(-k / 45f);
                Ring(0, 1850f + 200f * R(), 0.010f, 0.35f); Ring(0, 240f, 0.018f, 0.8f);
                int b = (int)(0.055f * Rate);
                for (int k = 0; k < 500 && b + k < n; k++) o[b + k] += N() * 0.8f * MathF.Exp(-k / 90f);
                Ring(b, 165f, 0.030f, 0.9f); Ring(b, 2600f, 0.012f, 0.25f);
                int c = (int)((0.15f + 0.02f * R()) * Rate);
                for (int k = 0; k < 120 && c + k < n; k++) o[c + k] += N() * 0.25f * MathF.Exp(-k / 30f);
                Ring(c, 1300f, 0.010f, 0.15f);
                break;
            }
            case Siren:
            {
                // a hand-cranked horn: up, held, down again, a second one a little out of tune, the valley answering
                float p1 = 0f, p2 = 0f, top = variant == 0 ? 640f : 610f;
                var dry = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, u = t < 1.5f ? t / 1.5f : t < 2.2f ? 1f : Math.Clamp(1f - (t - 2.2f) / 1.5f, 0f, 1f);
                    u = u * u * (3f - 2f * u);
                    float hz = 190f + (top - 190f) * u, e = Math.Clamp(t / 0.25f, 0f, 1f) * Math.Clamp((3.75f - t) / 0.5f, 0f, 1f) * (0.35f + 0.65f * u);
                    p1 += hz / Rate; p2 += hz * 1.012f / Rate; p1 -= MathF.Floor(p1); p2 -= MathF.Floor(p2);
                    float v = 0f; for (int k = 1; k <= 6; k++) v += (MathF.Sin(6.2832f * p1 * k) + MathF.Sin(6.2832f * p2 * k)) / (k * (k % 2 == 0 ? 1.7f : 1f));
                    dry[i] = MathF.Tanh(v * 0.9f) * e;
                }
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float x = dry[i]; foreach (var (d, g) in new[] { (0.31f, 0.28f), (0.57f, 0.18f), (0.93f, 0.10f) }) { int q = i - (int)(d * Rate); if (q >= 0) x += dry[q] * g; }
                    lp += (x - lp) * 0.42f; o[i] += lp;
                }
                break;
            }
            case Rumble:
            {
                // tons of snow: a roll one feels, a dull roar over it, lumps breaking in it
                float a = 0f, b1 = 0f, b2 = 0f, h = 0f, amp = 1f, to = 1f;
                for (int i = 0; i < n; i++)
                {
                    if (i % 900 == 0) to = 0.55f + 0.9f * R();
                    amp += (to - amp) * 0.0016f;
                    float x = N(); a += (x - a) * 0.006f; b1 += (x - b1) * 0.05f; b2 += (b1 - b2) * 0.012f; h += (x - h) * 0.22f;
                    o[i] += (a * 8.5f + (b1 - b2) * 1.5f + h * 0.16f) * amp;
                }
                for (int j = 0; j < 9; j++)
                {
                    int from = (int)(R() * (n - 3000)); float g = 0.3f + 0.6f * R(), lp = 0f, k0 = 0.02f + 0.05f * R();
                    for (int k = 0; k < 2600 && from + k < n; k++) { lp += (N() - lp) * k0; o[from + k] += lp * 3.2f * g * MathF.Exp(-k / 620f); }
                    Ring(from, 44f + 30f * R(), 0.06f, 0.5f * g);
                }
                break;
            }
            case SledRun:
            {
                // two runners over hard snow: a thin hiss, its grain, a knock of wood now and then
                float lp = 0f, hp = 0f, b = 0f, amp = 1f, to = 1f;
                for (int i = 0; i < n; i++)
                {
                    if (i % 260 == 0) to = 0.5f + 0.9f * R();
                    amp += (to - amp) * 0.008f;
                    float x = N(); lp += (x - lp) * 0.34f; hp += (lp - hp) * 0.09f; b += (x - b) * 0.03f;
                    o[i] += ((lp - hp) * 0.8f + b * 1.1f) * amp;
                }
                for (float t = 0.15f + 0.2f * R(); t < len - 0.2f; t += 0.25f + 0.35f * R()) { int at = (int)(t * Rate); Ring(at, 210f + 120f * R(), 0.012f, 0.5f); Ring(at, 540f + 260f * R(), 0.006f, 0.25f); }
                break;
            }
            case SnowStep: case SnowStep + 1: case SnowStep + 2:
            {
                // a foot into cold dry snow (183, owner: "a little too wet"): it was grains ringing in the middle, where water does. Now a short dull push and a dry crunch: thousands of tiny
                // clicks with nothing sounding on after them, in bursts as it packs in steps under the heel, then under the ball of the foot
                float a2 = 0.085f + 0.040f * R(), g2 = 0.65f + 0.35f * R();
                var bursts = new (float At, float Len, float K)[9];
                for (int k = 0; k < bursts.Length; k++)
                {
                    bool heel = k < 4;
                    bursts[k] = ((heel ? 0f : a2) + (heel ? k : k - 4) * (0.011f + 0.008f * R()), 0.005f + 0.007f * R(), (heel ? 1f : g2) * (1f - 0.14f * (heel ? k : k - 4)) * (0.6f + 0.5f * R()));
                }
                float hp1 = 0f, hp2 = 0f, soft = 0f, body = 0f, body2 = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, e = 0f;
                    foreach (var b in bursts) { float u = t - b.At; if (u >= 0f) e += b.K * Math.Min(1f, u / 0.0012f) * MathF.Exp(-u / b.Len); }
                    // sparse clicks, not a hiss: most samples are nothing at all
                    float x = R() < 0.10f + 0.16f * Math.Min(e, 1f) ? N() * (0.35f + 0.9f * R() * R()) : 0f;
                    hp1 += (x - hp1) * 0.42f; hp2 += (hp1 - hp2) * 0.42f;           // (most of what lies under ~2 kHz taken out: that was the wet of it)
                    float y = N(); body += (y - body) * 0.045f; body2 += (body - body2) * 0.045f;
                    float push = MathF.Exp(-t / 0.030f) * Math.Min(1f, t / 0.004f) + g2 * 0.8f * (t > a2 ? MathF.Exp(-(t - a2) / 0.036f) * Math.Min(1f, (t - a2) / 0.006f) : 0f);
                    soft += (MathF.Tanh((x - 0.55f * hp2) * 2.4f * e) - soft) * 0.55f;       // (no single click sticking out, and not too bright)
                    o[i] += soft + body2 * 1.9f * push;
                }
                break;
            }
            case SnowWade: case SnowWade + 1:
            {
                // legs pushing through dry powder: a soft low whumpf, over it a thin dry sift of falling grains (183: it was a wet rush, and too loud)
                float a = 0f, b = 0f, c1 = 0f, c2 = 0f, soft = 0f, sw = 1f, swTo = 1f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)n, rise = Math.Clamp(t / 0.16f, 0f, 1f), e = rise * rise * (3f - 2f * rise) * MathF.Pow(1f - t, 1.6f), x = N();
                    if (i % 700 == 0) swTo = 0.5f + 0.8f * R();
                    sw += (swTo - sw) * 0.004f;
                    a += (x - a) * 0.035f; b += (a - b) * 0.035f;                    // (under ~150 Hz .. 250 Hz)
                    float g = R() < 0.10f + 0.10f * e ? N() * R() : 0f;
                    c1 += (g - c1) * 0.45f; c2 += (c1 - c2) * 0.45f;
                    float late = Math.Clamp((t - 0.10f) / 0.25f, 0f, 1f) * MathF.Pow(1f - t, 1.1f);
                    soft += (MathF.Tanh((g - 0.7f * c2) * 2.2f * late) - soft) * 0.50f;
                    o[i] += b * 2.8f * e * sw + soft * sw;
                }
                break;
            }
            case SnowBurst:
            {
                // it strikes and bursts: a deep soft blow, snow thrown out of it, clods pattering down
                float a = 0f, lp = 0f;
                for (int i = 0; i < n; i++) { float t = i / (float)Rate, x = N(); a += (x - a) * 0.014f; lp += (x - lp) * 0.16f; o[i] += a * 9f * MathF.Exp(-t * 9f) + lp * 1.5f * MathF.Exp(-t * 6f) * Math.Clamp(t / 0.012f, 0f, 1f); }
                Ring(0, 46f, 0.10f, 1.6f); Ring(0, 71f, 0.06f, 0.9f);
                for (int j = 0; j < 60; j++) { int from = (int)((0.15f + (len - 0.35f) * R() * R()) * Rate); float g = 0.08f + 0.22f * R(), q = 0f; for (int k = 0; k < 420 && from + k < n; k++) { q += (N() - q) * 0.12f; o[from + k] += q * g * 4f * MathF.Exp(-k / 90f); } }
                break;
            }
            case Charge:
            {
                // a whine climbing, a tick at the top as it is ready
                float ph = 0f, ph2 = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)n, hz = 420f + 1750f * t * t; ph += hz / Rate; ph2 += hz * 2.01f / Rate;
                    o[i] += (MathF.Sin(6.2832f * ph) * 0.6f + MathF.Sin(6.2832f * ph2) * 0.2f) * (0.25f + 0.75f * t) * (t > 0.96f ? (1f - t) / 0.04f : 1f) + N() * 0.03f;
                }
                Ring((int)(0.86f * n), 2100f, 0.02f, 0.6f);
                break;
            }
            case Thump:
            {
                // the jolt: a blow from inside, his body coming down on the table, a snap at its start
                for (int k = 0; k < 160; k++) o[k] += N() * 1.1f * MathF.Exp(-k / 34f);
                Ring(0, 74f, 0.055f, 1.5f); Ring(0, 121f, 0.030f, 0.7f);
                int b = (int)((0.19f + 0.02f * R()) * Rate);
                float lp = 0f;
                for (int k = 0; b + k < n; k++) { lp += (N() - lp) * 0.10f; o[b + k] += lp * 2.2f * MathF.Exp(-k / (0.035f * Rate)); }
                Ring(b, 96f, 0.040f, 0.8f); Ring(b + 200, 310f, 0.030f, 0.18f);
                break;
            }
            case Bonk:
            {
                // steel on somebody: hollow, short, a little comical
                float hz = 235f + 45f * R();
                for (int k = 0; k < 90; k++) o[k] += N() * 0.6f * (1f - k / 90f);
                Ring(0, hz, 0.030f, 1f); Ring(0, hz * 2.63f, 0.014f, 0.45f); Ring(0, 92f, 0.030f, 0.8f); Ring(0, 2350f, 0.030f, 0.10f);
                float lp = 0f;
                for (int i = 0; i < n; i++) { lp += (N() - lp) * 0.16f; o[i] += lp * 0.9f * MathF.Exp(-i / (0.022f * Rate)); }
                break;
            }
            case Beep:
            case Flat:
            {
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, e = Math.Min(1f, Math.Min(i, n - 1 - i) / (0.006f * Rate));
                    o[i] += e * (MathF.Sin(6.2832f * 962f * t) + 0.18f * MathF.Sin(6.2832f * 1924f * t));
                }
                break;
            }
            case BlockKnock:
            {
                // one concrete block against another
                float b = 480f + 380f * R();
                for (int k = 0; k < 120; k++) o[k] += N() * (1f - k / 120f) * 0.7f;
                Ring(0, b, 0.012f, 0.7f); Ring(0, b * 2.17f, 0.007f, 0.4f); Ring(0, 135f + 40f * R(), 0.022f, 0.8f);
                float lp = 0f;
                for (int i = 0; i < n; i++) { float t = i / (float)Rate; lp += (N() - lp) * 0.35f; o[i] += lp * 0.35f * MathF.Exp(-t * 22f); }
                break;
            }
            case Clink:
            {
                // a splinter: high, thin, a few bounces
                int at = 0;
                for (int k = 0; k < 3; k++)
                {
                    float hz = 3100f + 3800f * R(), a = 1f / (1 + 1.4f * k);
                    Ring(at, hz, 0.022f + 0.02f * R(), 0.6f * a); Ring(at, hz * 1.52f, 0.014f, 0.35f * a); Ring(at, hz * 0.61f, 0.010f, 0.25f * a);
                    for (int j = 0; j < 40 && at + j < n; j++) o[at + j] += N() * (1f - j / 40f) * 0.30f * a;
                    at += (int)((0.05f + 0.07f * R()) * Rate);
                }
                break;
            }
            case Moo:
            case Growl:
            {
                // a throat: harmonics of a wandering low note, louder where the mouth rings, opening and closing
                bool cow = kind == Moo;
                float ph = 0f, rough = 0f, lp = 0f, off = 0.94f + 0.12f * R();
                for (int i = 0; i < n; i++)
                {
                    float u = i / (float)n, open = cow ? MathF.Min(1f, u * 4f) * MathF.Min(1f, (1f - u) * 2.6f) : MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.1f));
                    float hz = (cow ? 98f + 46f * MathF.Sin(MathF.PI * MathF.Pow(u, 0.7f)) + 3f * MathF.Sin(u * 45f) : 58f + 20f * open) * off;
                    if (i % 60 == 0) rough += (N() - rough) * 0.35f;
                    ph += hz * (1f + rough * (cow ? 0.02f : 0.12f)) / Rate; ph -= MathF.Floor(ph);
                    float f1 = cow ? 230f + 330f * open : 330f + 250f * open, f2 = cow ? 700f + 260f * open : 900f + 200f * open, x = 0f;
                    for (int h = 1; h <= 22; h++)
                    {
                        float fh = h * hz, a = MathF.Exp(-(fh - f1) * (fh - f1) / 16000f) + 0.42f * MathF.Exp(-(fh - f2) * (fh - f2) / 30000f) + (h < 3 ? 0.30f : 0f);
                        if (a > 0.01f) x += a * MathF.Sin(6.2832f * ph * h + h * 0.7f) / MathF.Sqrt(h);
                    }
                    lp += (N() - lp) * 0.2f;
                    o[i] += (x * (cow ? 1f : 0.75f + 0.5f * rough) + lp * (cow ? 0.10f : 0.9f)) * (0.12f + 0.88f * open) * MathF.Min(1f, (1f - u) * 6f);
                }
                break;
            }
            case Squeak:
            {
                float ph = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, c = (t % 0.14f) / 0.14f, e = t < 0.42f ? MathF.Sin(MathF.PI * MathF.Min(1f, c * 1.5f)) : 0f;
                    ph += (2500f + 1500f * MathF.Sin(MathF.PI * c) + 250f * variant) / Rate;
                    o[i] += e * (MathF.Sin(6.2832f * ph) + 0.3f * MathF.Sin(12.566f * ph)) * (0.9f + 0.1f * N());
                }
                break;
            }
            case Warble:
            {
                float a = 0f, b = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, w = MathF.Sin(6.2832f * 5.0f * t);
                    a += (330f + 70f * w) / Rate; b += (497f - 60f * w) / Rate;
                    o[i] += 0.6f * MathF.Sin(6.2832f * a) + 0.4f * MathF.Sin(6.2832f * b) + 0.35f * MathF.Sin(6.2832f * 55f * t);
                }
                break;
            }
            case Squawk:
            {
                // (185) a rubber chicken: the reed in it as it is squeezed, up and down again, cracking; then a thin wheeze as it fills
                float ph = 0f, lp = 0f, hp = 0f, off = variant == 0 ? 1f : 0.90f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, a = t / 0.50f, b = (t - 0.54f) / 0.22f;
                    float hz = a < 1f ? off * (430f + 520f * MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(a, 0.62f)), 1.3f)) * (1f + 0.030f * MathF.Sin(6.2832f * 31f * t)) : 1250f + 420f * b;
                    ph += hz / Rate; ph -= MathF.Floor(ph);
                    float e = a < 1f ? MathF.Min(1f, a * 18f) * MathF.Min(1f, (1f - a) * 7f) : b > 0f && b < 1f ? 0.16f * MathF.Sin(MathF.PI * b) : 0f;
                    float reed = (ph < 0.34f ? 1f : -0.5f) + 0.30f * N() * (a < 1f ? 0.5f : 2.2f);
                    lp += (reed - lp) * 0.42f; hp += (lp - hp) * 0.10f;
                    o[i] += (lp - hp) * e;
                }
                break;
            }
            case Buzzer:
            {
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate, sq = (t * 122f) % 1f < 0.5f ? 1f : -1f, sq2 = (t * 183.5f) % 1f < 0.5f ? 1f : -1f;
                    lp += (sq + 0.5f * sq2 - lp) * 0.38f;
                    o[i] += lp * (0.85f + 0.15f * MathF.Sin(6.2832f * 28f * t));
                }
                break;
            }
            default:
            {
                // a heavy piece of metal landing: a dull thunk, a short rattle
                float b = 140f + 60f * R();
                Ring(0, b, 0.07f, 0.9f);
                Ring(0, b * 2.7f, 0.04f, 0.45f);
                Ring(0, b * 6.1f, 0.02f, 0.3f);
                for (int k = 0; k < 4; k++) Ring((int)((0.08f + 0.09f * k + 0.04f * R()) * Rate), 600f + 1400f * R(), 0.012f, 0.25f / (1 + k));
                for (int k = 0; k < 160; k++) o[k] += N() * (1f - k / 160f) * 0.5f;
                break;
            }
        }

        float most = 1e-4f;
        for (int i = 0; i < n; i++) most = MathF.Max(most, MathF.Abs(o[i]));
        if (kind == Skewer || kind == Blocks || kind == WoodKnock || kind == BlockKnock || kind == Snap || kind == TrainHit)
        {
            // (their first hit held down, so what comes after it is heard)
            float g = (kind == Blocks ? 4f : 2.6f) / most;
            most = 1e-4f;
            for (int i = 0; i < n; i++) { o[i] = MathF.Tanh(o[i] * g); most = MathF.Max(most, MathF.Abs(o[i])); }
        }
        bool loop = kind == Gush || kind == Hiss || kind == Roar || kind == Saw || kind == Grind || kind == FanDrone || kind == Belt || kind == Rollers || kind == TableSaw || kind == Mixer || kind == Warble || kind == EscRun || kind == TrainRun || kind == DrillRun || kind == LiftRun || kind == MagnetHum || kind == ClawMove || kind == Rumble || kind == SledRun;
        int fadeIn = (int)((loop ? 0.25f : 0.004f) * Rate), fadeOut = (int)((loop ? 0.3f : 0.06f) * Rate);
        for (int i = 0; i < n; i++)
        {
            float e = MathF.Min(1f, MathF.Min(i / (float)Math.Max(1, fadeIn), (n - 1 - i) / (float)fadeOut));
            o[i] = o[i] / most * 0.85f * e;
        }
        return o;
    }
}
