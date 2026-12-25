using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (146) The steel works' machines ("Night Shift", OurMaps.Factory; [Interaction] FactoryMachines). Found by name in the map, as the editor
/// (Factory.cs) lays them out. Each is started and stopped at its own controls (163: FlowCore.Controls.cs): "Switch X on / off / flip" (X = Line, Crusher, Shredder, Fan),
/// a lamp "Lamp X" lit while it runs. The buttons are the game's own MachineButton (added to them here), so the game's grab presses them as it
/// presses its own machines' buttons; if that can't be made, a ray of ours does it from the grab.
///  - the line: the conveyor ("Conveyor belt", "Conveyor start/end/tile") carries what lies on it into the hydraulic press, which is the game's own
///    (HydraulicPress.Build at "Press spot", its panel at "Press panel", painted as "Press paint"): it goes up and down by itself while the line runs
///    (its repeat), and its own buttons work as on any of the game's presses. Blood on the belt goes along with it and drips off its end.
///  - the crusher ("Crusher roller A/B", "Crusher nip/min/max"): what falls into the hopper is pulled into the nip, drawn down between the rollers
///    end first and crushed (Sanguine's machine-crushing gore: his head caves in and is crushed flat, his trunk and limbs burst), then cut off at
///    the nip bit by bit and taken in; crushed flesh drops out under it into the bin.
///  - the shredder ("Shredder shaft A/B", "Shredder min/max/nip"): the same, torn rather than crushed; shreds and blood are thrown up out of the pit,
///    strips of him caught on its cutters go round with the shafts.
///  - the exhaust fan ("Fan blades", "Fan hub"): running, it sucks CARLs in (harder the nearer they are) and its blades cut what reaches them: cut
///    off at the blades' plane by the game's blade, small pieces shredded, big ones flung back out into the hall, to be sucked in again; blood thrown
///    off in a ring, the blades going red and flinging it off as they spin.
///  - the molten metal ("Molten pit", "Molten min/max") and the furnace pot ("Furnace mouth"): what goes in burns (the game's own heat and fire),
///    floats a while on the pit and sinks, and is gone; the pot takes it at once. Both are heat for blood (FlowCore.FireBlood.cs).
/// Nothing of these is a surface for the fluid (FactoryLoose): blood landing on the belt is a stain going with it, on the molten metal it hisses.
/// </summary>
internal sealed partial class FlowCore
{
    internal static bool FactoryLive;
    private IntPtr fcMap;
    private Transform fcRoot;
    private bool fcBroken;
    private int fcErrors;
    private string fcHow = "";

    // ---------------------------------------------------------------- the start / stop boxes
    private sealed class Station
    {
        public string Name;
        public Transform On, Off;
        public MachineButton BOn, BOff;
        public int SeenOn, SeenOff, Pending, Switched;
        public Material Lamp;
        public Color Lamp0;
        public bool Running, Flash;
        public bool? Lit;                   // (its lamp says something else than that it runs)
        public int Shown = -1;
    }
    private readonly ControlBoard fcBoard = new();
    private Station fcLine, fcCrusherSt, fcShredderSt, fcFanSt;

    // ---------------------------------------------------------------- what the fluid never lies on
    private static readonly HashSet<IntPtr> fcLoose = new();
    private static IntPtr fcBeltCol, fcMoltenCol;
    private static readonly List<(Vector3 P, float Ml)> fcBeltBlood = new(), fcMoltenBlood = new();
    private static int fcDepositsLeftOut;

    /// <summary>never a floor or wall for the fluid: the belt, rollers, shafts, fan, molten metal (QueueDeposit, IsLoose, WallSurfaceOk)</summary>
    internal static bool IsFactoryLoose(Collider c)
    {
        if (fcLoose.Count == 0 || c == null) return false;
        try { return fcLoose.Contains(c.Pointer); } catch { return false; }
    }

    /// <summary>blood the game lays on one of them: on the belt it becomes a stain going with it, on the molten metal it hisses; else left out</summary>
    internal static bool FactoryDeposit(Vector3 p, Collider c, float ml)
    {
        if (fcLoose.Count == 0 || c == null) return false;
        IntPtr cp;
        try { cp = c.Pointer; } catch { return false; }
        if (!fcLoose.Contains(cp)) return false;
        if (cp == fcBeltCol) { if (fcBeltBlood.Count < 64) fcBeltBlood.Add((p, ml)); }
        else if (cp == fcMoltenCol) { if (fcMoltenBlood.Count < 32) fcMoltenBlood.Add((p, ml)); }
        fcDepositsLeftOut++;
        return true;
    }

    // a ray of ours from the grab, when the game's MachineButton couldn't be put on the buttons (GameHooks.GrabPrefix)
    internal static void PressFactorySwitch()
    {
        var s = self;
        if (s != null && FactoryLive) s.PressBoard(s.fcBoard);
    }

    // ---------------------------------------------------------------- the line: conveyor and press
    private Transform beltT;
    private Vector3 beltA, beltB, beltDir, beltLocalDir;
    private float beltTile = 1f, beltS, beltSpeedNow, beltHumAt, beltFF = 5.5f, beltLen;
    private Material beltMat;
    private bool beltSlick;
    private const float BeltSpeed = 0.42f;
    private Il2CppReferenceArray<Collider> beltBuf;
    private readonly HashSet<IntPtr> beltSeen = new();
    private sealed class BeltStain { public PlateStain St; public float Ml; }
    private readonly List<BeltStain> beltStains = new();
    private float beltStainAt;
    private HydraulicPress fcPress;
    private string fcPressHow = "not built";
    private Bounds fcBed;
    private bool fcBedOk;
    private int beltPartsSL, beltStainsSL, beltDripsSL, bedPushedSL, pressCyclesAt0;

    // ---------------------------------------------------------------- crusher and shredder
    private sealed class Mill
    {
        public string Name, Why;
        public bool Rollers;
        public Transform A, B, Mark;
        public Quaternion A0, B0;
        public Collider CA, CB;
        public Vector3 Nip, Min, Max;
        public float Half, Ang, Rev, Spin, HumAt, MinceAt, Queue;
        public int Sound;
        public float Pitch = 1f;
        public Station St;
        public IntPtr QueueBody;
        public int QueueId;
        public readonly Dictionary<IntPtr, float> BiteAt = new(), GripAt = new(), HeldAt = new(), HoldTo = new();
        public float NextBite, ShakeAt;
        public readonly Dictionary<IntPtr, int> Crushes = new(), Fails = new();
        public readonly Dictionary<IntPtr, float> Flat = new();      // (177) how flat the rollers have squeezed a part so far
        public readonly HashSet<IntPtr> Eaten = new();
        public readonly Dictionary<IntPtr, Collider> Through = new();
        public readonly List<FleshBit> Mince = new();
        public readonly List<Tail> Caught = new();
        public int BitesSL, CrushSL, CutsSL, EatenSL, HeadsSL, PulledSL, MinceSL, WholeSL, EatenAll, CaughtSL, CarriedSL;
        public float KgSL;
    }
    private Mill fcCrusher, fcShredder;

    // ---------------------------------------------------------------- the fan
    private Transform fanBl, fanHubT;
    private Quaternion fanB0;
    private Vector3 fanHub, fanAxis;
    private float fanAng, fanSpin, fanHumAt, fanBlood, fanBloodShown = -1f, fanCastDue, fanHitAt = -9f;
    private const float FanR = 1.25f, FanFar = 8f;
    private readonly Dictionary<IntPtr, float> fanPartAt = new(), fanBodyAt = new();
    private readonly Dictionary<IntPtr, int> fanTimes = new(), fanFails = new();
    private int fanSuckSL, fanHitsSL, fanCutsSL, fanShredSL, fanFlungSL, fanHeadsSL, fanCastSL, fanKnockSL;

    // ---------------------------------------------------------------- molten metal
    private Transform molT;
    private Vector3 molMin, molMax;
    private float molY;
    private bool molOk;
    // round tubs of it: the furnace's pot and the ladle beside the pit (152: the ladle had none of this, only its look). Col: the shell round it
    private sealed class Vat { public string Name; public Transform T; public Vector3 C; public float R, Top, Bot; public Collider Col; }
    private readonly List<Vat> vats = new();
    private readonly Dictionary<IntPtr, (Collider Sh, Vat Of)> vatThrough = new();
    private readonly List<IntPtr> vatDone = new();
    private Collider molCol;
    private const float PotR = 0.78f, LadleR = 0.52f;
    private readonly Dictionary<IntPtr, float> bodyMelt = new(), partInAt = new();
    private readonly HashSet<IntPtr> molIgnored = new(), molLit = new(), molKilled = new();
    private Il2CppSystem.Nullable<UnityEngine.Vector3> fcNone;
    private bool fcNoneMade, fcHeatBroken;
    private float molFxDue, molHissAt;
    private int molPartsSL, molMeltedSL, molKilledSL, molLitSL, molBloodSL;

    // ======================================================================== each frame
    private void UpdateFactory(float dt, float now)
    {
        if (fcBroken) { FactoryLive = false; fcBeltBlood.Clear(); fcMoltenBlood.Clear(); return; }
        try
        {
            var m = OurMaps.Factory;
            var live = m.Live;
            bool on = Settings.FactoryMachines.Value && m.Ours && live != null && !live.WasCollected;
            if (!on)
            {
                if (fcMap != IntPtr.Zero) DropFactory();
                FactoryLive = false;
                fcBeltBlood.Clear(); fcMoltenBlood.Clear();
                return;
            }
            if (live.Pointer != fcMap) SetupFactory(live);
            FactoryLive = true;
            var session = player != null && !player.WasCollected ? player.Session : null;
            bool paused = dt <= 0f || (session != null && (session.InMenu || session.Paused));
            if (paused) return;
            dt = Math.Min(dt, 0.05f);
            StepControls(fcBoard, dt, now, SetStation);
            StepBelt(dt, now);
            StepMill(fcCrusher, dt, now);
            StepMill(fcShredder, dt, now);
            StepFan(dt, now);
            StepMolten(dt, now);
            fcBeltBlood.Clear();
            fcMoltenBlood.Clear();
        }
        catch (Exception e)
        {
            fcBeltBlood.Clear(); fcMoltenBlood.Clear();
            if (++fcErrors < 3) { Plugin.L.LogWarning($"Sanguine: the steel works' machines: {e}"); return; }
            fcBroken = true;
            FactoryLive = false;
            Plugin.L.LogWarning($"Sanguine: the steel works' machines turned off: {e.Message}");
        }
    }

    // ======================================================================== found in the map
    private void SetupFactory(GameObject live)
    {
        DropFactory();
        fcMap = live.Pointer;
        fcRoot = live.transform;
        Transform bStart = null, bEnd = null, bTile = null, crA = null, crB = null, crNip = null, crMin = null, crMax = null,
                  shA = null, shB = null, shNip = null, shMin = null, shMax = null, mMin = null, mMax = null, mouth = null, furnace = null, ladle = null,
                  pSpot = null, pPanel = null, pPaint = null;
        void Walk(Transform t, int depth)
        {
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm.StartsWith("Switch ") || nm.StartsWith("Lamp ") || nm.StartsWith("Needle ")) continue;
                switch (nm)
                {
                    case "Conveyor belt": beltT = c; break;
                    case "Conveyor start": bStart = c; break;
                    case "Conveyor end": bEnd = c; break;
                    case "Conveyor tile": bTile = c; break;
                    case "Crusher roller A": crA = c; break;
                    case "Crusher roller B": crB = c; break;
                    case "Crusher nip": crNip = c; break;
                    case "Crusher min": crMin = c; break;
                    case "Crusher max": crMax = c; break;
                    case "Shredder shaft A": shA = c; break;
                    case "Shredder shaft B": shB = c; break;
                    case "Shredder nip": shNip = c; break;
                    case "Shredder min": shMin = c; break;
                    case "Shredder max": shMax = c; break;
                    case "Fan blades": fanBl = c; break;
                    case "Fan hub": fanHubT = c; break;
                    case "Molten pit": molT = c; break;
                    case "Molten min": mMin = c; break;
                    case "Molten max": mMax = c; break;
                    case "Furnace mouth": mouth = c; break;
                    case "Furnace": if (c.childCount == 0) furnace = c; break;      // (its mesh; the group it is in has the same name)
                    case "Ladle": ladle = c; break;
                    case "Press spot": pSpot = c; break;
                    case "Press panel": pPanel = c; break;
                    case "Press paint": pPaint = c; break;
                }
                if (depth < 7) Walk(c, depth + 1);
            }
        }
        Walk(fcRoot, 0);

        // their colliders and renderers (no GetComponent in this game: listed, matched by their object)
        var wantCol = new Dictionary<IntPtr, string>();
        void WantCol(Transform t, string what) { if (t != null) wantCol[t.gameObject.Pointer] = what; }
        WantCol(beltT, "belt"); WantCol(crA, "crA"); WantCol(crB, "crB"); WantCol(shA, "shA"); WantCol(shB, "shB"); WantCol(fanBl, "fan"); WantCol(molT, "molten"); WantCol(furnace, "furnace"); WantCol(ladle, "ladle");
        var cols = new Dictionary<string, Collider>();
        foreach (var type in new[] { Il2CppType.Of<BoxCollider>(), Il2CppType.Of<CapsuleCollider>(), Il2CppType.Of<MeshCollider>() })
        {
            try
            {
                var all = Object.FindObjectsByType(type, FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; all != null && i < all.Length; i++)
                {
                    if (all[i] == null) continue;
                    var col = new Collider(all[i].Pointer);
                    if (wantCol.TryGetValue(col.gameObject.Pointer, out var what)) cols[what] = col;
                }
            }
            catch { }
        }
        var wantR = new Dictionary<IntPtr, string>();
        if (beltT != null) wantR[beltT.gameObject.Pointer] = "belt";
        if (fanBl != null) wantR[fanBl.gameObject.Pointer] = "fan";
        if (pPaint != null) wantR[pPaint.gameObject.Pointer] = "paint";
        var rends = new Dictionary<string, MeshRenderer>();
        try
        {
            var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; rs != null && i < rs.Length; i++)
            {
                if (rs[i] == null) continue;
                var r = new MeshRenderer(rs[i].Pointer);
                if (wantR.TryGetValue(r.gameObject.Pointer, out var what)) rends[what] = r;
            }
        }
        catch { }

        // what works them
        ReadControls(fcBoard, fcRoot);
        fcLine = fcBoard.Of("Line"); fcCrusherSt = fcBoard.Of("Crusher"); fcShredderSt = fcBoard.Of("Shredder"); fcFanSt = fcBoard.Of("Fan");
        foreach (var st in fcBoard.Stations) ShowLamp(st);

        // the belt
        string beltHow = "MISSING";
        if (beltT != null && bStart != null && bEnd != null)
        {
            beltA = (Vector3)bStart.position; beltB = (Vector3)bEnd.position;
            beltLen = (beltB - beltA).magnitude;
            beltDir = Unit(beltB - beltA);
            beltLocalDir = (Vector3)beltT.InverseTransformDirection(beltDir);
            if (bTile != null) { float tl = bTile.localScale.x; if (tl > 0.05f && tl < 20f) beltTile = tl; }
            if (rends.TryGetValue("belt", out var br)) { try { beltMat = br.material; } catch { beltMat = null; } }
            if (cols.TryGetValue("belt", out var bcol))
            {
                fcBeltCol = bcol.Pointer; fcLoose.Add(bcol.Pointer);
                // (a slick belt: what lies on it is moved by us, and a rubber belt's grip would hold it back)
                try
                {
                    var pm = new PhysicsMaterial("Sanguine belt") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
                    bcol.sharedMaterial = pm;
                    beltSlick = true; beltFF = 0.25f;
                }
                catch { beltSlick = false; beltFF = 5.5f; }
            }
            beltHow = $"belt {beltLen:0.0} m{(beltMat != null ? "" : " (its texture not found)")}{(beltSlick ? "" : " (its grip couldn't be taken off: pushed harder)")}";
        }

        // the press: the game's own, built where the map left room for it
        BuildFactoryPress(pSpot, pPanel, rends.TryGetValue("paint", out var paint) ? paint : null);

        // the crusher and the shredder
        fcCrusher = MakeMill("crusher", "the crusher's rollers", true, crA, crB, crNip, crMin, crMax, cols, "crA", "crB", fcCrusherSt, 0.14f, HazardSound.Rollers, 1f);
        fcShredder = MakeMill("shredder", "the shredder", false, shA, shB, shNip, shMin, shMax, cols, "shA", "shB", fcShredderSt, 0.34f, HazardSound.Grind, 0.62f);

        // the fan
        string fanHow = "MISSING";
        if (fanBl != null && fanHubT != null)
        {
            fanB0 = fanBl.rotation;
            fanHub = (Vector3)fanHubT.position;
            fanAxis = Unit((Vector3)fanHubT.forward);
            if (cols.TryGetValue("fan", out var fc)) fcLoose.Add(fc.Pointer);
            if (rends.TryGetValue("fan", out var fr)) { FanTakesBlood(fr); }
            fanHow = $"fan of {FanR * 2f:0.0} m";
        }

        // molten metal
        string molHow = "MISSING";
        if (molT != null && mMin != null && mMax != null)
        {
            Vector3 a = (Vector3)mMin.position, b = (Vector3)mMax.position;
            molMin = new Vector3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
            molMax = new Vector3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
            molY = molT.position.y;
            if (cols.TryGetValue("molten", out var mc)) { molCol = mc; fcMoltenCol = mc.Pointer; fcLoose.Add(mc.Pointer); }
            molOk = true;
            molHow = $"molten pit {(molMax.x - molMin.x):0.0} x {(molMax.z - molMin.z):0.0} m{(molCol != null ? "" : " (its surface not found: nothing floats on it)")}";
        }
        if (mouth != null)
        {
            var c = (Vector3)mouth.position;
            vats.Add(new Vat { Name = "furnace pot", T = mouth, C = c, R = PotR, Top = c.y, Bot = c.y - 1.42f, Col = cols.TryGetValue("furnace", out var fcol) ? fcol : null });
        }
        if (ladle != null)
        {
            var c = (Vector3)ladle.position + new Vector3(0f, 0.4f, 0f);
            vats.Add(new Vat { Name = "ladle", T = ladle, C = c, R = LadleR, Top = c.y, Bot = c.y - 0.85f, Col = cols.TryGetValue("ladle", out var lcol) ? lcol : null });
        }
        string vatHow = "";
        foreach (var v in vats) vatHow += $"; {v.Name} {v.R * 2f:0.0} m across, its melt at {v.Top:0.00}{(v.Col != null ? "" : " (its shell not found)")}";

        fcHow = $"{fcBoard.How}, " +
                $"line: {beltHow}, press {fcPressHow}; {MillHow(fcCrusher)}; {MillHow(fcShredder)}; {fanHow}; {molHow}{(vats.Count > 0 ? vatHow : "; furnace pot MISSING")}";
        Plugin.L.LogInfo($"Sanguine: the steel works' machines ready: {fcHow}");
    }

    private Mill MakeMill(string name, string why, bool rollers, Transform a, Transform b, Transform nip, Transform min, Transform max, Dictionary<string, Collider> cols, string ka, string kb, Station st, float rev, int sound, float pitch)
    {
        if (a == null || b == null || nip == null || min == null || max == null) return new Mill { Name = name, Why = why };
        Vector3 p = (Vector3)min.position, q = (Vector3)max.position;
        var m = new Mill
        {
            Name = name, Why = why, Rollers = rollers, A = a, B = b, Mark = nip, A0 = a.rotation, B0 = b.rotation,
            Nip = (Vector3)nip.position, Min = new Vector3(Math.Min(p.x, q.x), Math.Min(p.y, q.y), Math.Min(p.z, q.z)), Max = new Vector3(Math.Max(p.x, q.x), Math.Max(p.y, q.y), Math.Max(p.z, q.z)),
            St = st, Rev = rev, Sound = sound, Pitch = pitch
        };
        m.Half = (m.Max.x - m.Min.x) * 0.5f;
        cols.TryGetValue(ka, out m.CA);
        cols.TryGetValue(kb, out m.CB);
        if (m.CA != null) fcLoose.Add(m.CA.Pointer);
        if (m.CB != null) fcLoose.Add(m.CB.Pointer);
        return m;
    }
    private static string MillHow(Mill m) => m == null || m.A == null ? $"{m?.Name ?? "a mill"} MISSING" : $"{m.Name} {(m.Max.x - m.Min.x):0.0} m wide{(m.CA != null && m.CB != null ? "" : " (its colliders not found)")}";

    private void BuildFactoryPress(Transform spot, Transform panel, MeshRenderer paint)
    {
        if (spot == null || panel == null) { fcPressHow = "MISSING (no place for it in the map)"; return; }
        try
        {
            try { Contraption.Mats(); } catch { }
            Material steel = null;
            try { if (paint != null) steel = paint.sharedMaterial; } catch { }
            if (steel == null) { try { steel = Contraption.Steel; } catch { } }
            Vector3 at = (Vector3)spot.position, pan = (Vector3)panel.position;
            var toward = pan - at; toward.y = 0f;
            toward = toward.sqrMagnitude > 1e-4f ? Unit(toward) : new Vector3(-1f, 0f, 0f);
            float yaw = spot.eulerAngles.y;
            fcPress = HydraulicPress.Build("Press P-2", fcRoot, at, yaw, pan, toward, steel);
            if (fcPress == null) { fcPressHow = "NOT built (the game gave nothing back)"; return; }
            try { var bed = fcPress.Bed; if (bed != null) { fcBed = bed.bounds; fcBedOk = true; } } catch { }
            try { pressCyclesAt0 = fcPress.Cycles1013; } catch { }
            Vector3 got = (Vector3)fcPress.transform.position;
            string bedHow = fcBedOk ? $", bed {fcBed.min.x:0.00}..{fcBed.max.x:0.00} x {fcBed.min.z:0.00}..{fcBed.max.z:0.00}, top {fcBed.max.y:0.00}" : "";
            float top = 0f, bottom = 0f;
            try { top = fcPress.Top; bottom = fcPress.Bottom; } catch { }
            fcPressHow = $"the game's own built at {got.x:0.00} {got.y:0.00} {got.z:0.00} (asked {at.x:0.00} {at.y:0.00} {at.z:0.00}, turned {yaw:0}){bedHow}, plate {bottom:0.00}..{top:0.00}, painted {(steel != null ? steel.name : "with nothing")}";
        }
        catch (Exception e) { fcPress = null; fcPressHow = $"NOT built ({e.Message})"; }
    }

    private void DropFactory()
    {
        fcBoard.Clear();
        fcLine = fcCrusherSt = fcShredderSt = fcFanSt = null;
        fcLoose.Clear(); fcBeltCol = fcMoltenCol = IntPtr.Zero;
        foreach (var bs in beltStains) { if (bs.St != null) { bs.St.Holder = null; try { if (bs.St.Go != null) bs.St.Go.SetActive(false); } catch { } } }
        beltStains.Clear(); beltSeen.Clear();
        beltT = null; beltMat = null; beltSpeedNow = 0f;
        fcPress = null; fcPressHow = "not built"; fcBedOk = false;
        fcCrusher = fcShredder = null;
        if (fanBl != null) blockBlood.Remove(fanBl.Pointer); fanMats.Clear(); fanBl = fanHubT = null; fanSpin = 0f; fanBlood = 0f; fanBloodShown = -1f;
        fanPartAt.Clear(); fanBodyAt.Clear(); fanTimes.Clear(); fanFails.Clear();
        molT = null; molCol = null; molOk = false;
        vats.Clear(); vatThrough.Clear(); molHeld.Clear(); molPairs.Clear(); goneAt.Clear();
        bodyMelt.Clear(); partInAt.Clear(); molIgnored.Clear(); molLit.Clear(); molKilled.Clear();
        fcMap = IntPtr.Zero; fcRoot = null;
    }

    // ======================================================================== the buttons
    private void SetStation(Station s, int want, string by)
    {
        bool on = want > 0;
        if (want == 2 || s.Running == on) return;
        s.Running = on;
        ShowLamp(s);
        if (s == fcLine) LineSwitched(on);
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the steel works' {StationWhat(s)} switched {(on ? "ON" : "off")} ({by})");
    }

    private string StationWhat(Station s) => s == fcLine ? "line (conveyor and press)" : s == fcCrusherSt ? "crusher" : s == fcShredderSt ? "shredder" : s == fcFanSt ? "exhaust fan" : s.Name;

    private void LineSwitched(bool on)
    {
        if (fcPress == null || fcPress.WasCollected) return;
        try
        {
            if (on)
            {
                fcPress.RepeatStart1013();
                if (!fcPress.Repeat1013) { fcPress.Repeat1013 = true; fcPress.Push(HydraulicPress.Key.Lower); }
            }
            else
            {
                fcPress.Repeat1013 = false;
                fcPress.Push(HydraulicPress.Key.Raise);
            }
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the steel works' press can't be run from the line: {e.Message}"); }
    }

    // ======================================================================== the conveyor
    private void StepBelt(float dt, float now)
    {
        if (beltT == null || beltT.WasCollected) return;
        bool run = fcLine != null && fcLine.Running;
        beltSpeedNow = Approach(beltSpeedNow, run ? BeltSpeed : 0f, dt * 0.9f);
        LayBeltBlood(now);
        if (beltSpeedNow <= 0.002f) return;
        float step = beltSpeedNow * dt;
        beltS += step;
        if (beltMat != null)
        {
            try { beltMat.SetVector(Id("_MainTex_ST"), new Vector4(1f, 1f, -((beltS / beltTile) % 1f), 0f)); } catch { beltMat = null; }
        }
        MoveBeltStains(step, now);
        Vector3 mid = (beltA + beltB) * 0.5f;
        if (run && now >= beltHumAt) { beltHumAt = now + 1.95f; HazSound(HazardSound.Belt, mid, 0.2f, 16f, 1f); }
        // what lies on it goes with it (a slick belt: pushed to its speed; held on it across)
        beltBuf ??= new Il2CppReferenceArray<Collider>(64);
        var side = Unit(Cross(Vector3.up, beltDir));
        float halfLen = beltLen * 0.5f + 0.05f;
        var center = mid + new Vector3(0f, 0.22f, 0f);
        var half = new Vector3(MathF.Abs(beltDir.x) * halfLen + MathF.Abs(side.x) * 0.47f, 0.22f, MathF.Abs(beltDir.z) * halfLen + MathF.Abs(side.z) * 0.47f);
        int n = Physics.OverlapBoxNonAlloc(center, half, beltBuf, Quaternion.identity, ~(1 << 2), QueryTriggerInteraction.Ignore);
        RefreshPlayerRoots();
        beltSeen.Clear();
        float top = beltA.y;
        for (int i = 0; i < n && i < 64; i++)
        {
            var c = beltBuf[i];
            if (c == null) continue;
            var rb = c.attachedRigidbody;
            if (rb == null || rb.isKinematic || !beltSeen.Add(rb.Pointer)) continue;
            IntPtr root = c.transform.root.Pointer;
            if (root != IntPtr.Zero && (root == playerRootPtr || root == playerBodyRootPtr)) continue;
            var bb = c.bounds;
            if (bb.min.y > top + 0.06f) continue;                       // (only what lies on it)
            Vector3 v = (Vector3)rb.linearVelocity, p = (Vector3)rb.worldCenterOfMass;
            float along = Dot(v, beltDir), across = Dot(p - mid, side);
            float a = Math.Clamp(beltFF + 30f * (beltSpeedNow - along), -5f, 20f);     // (lying across it he drags on its sides)
            var acc = beltDir * a + side * (MathF.Abs(across) > 0.3f ? -across * 6f - Dot(v, side) * 2f : -Dot(v, side) * 1.5f);
            Drive(rb, acc, dt);
            rb.WakeUp();
            beltPartsSL++;
        }
        // off its end onto the press's bed: pushed on to the middle of it
        if (fcBedOk && run)
        {
            Vector3 bc = (Vector3)fcBed.center;
            float bedIn = Dot(bc - beltB, beltDir);
            float bh = (bedIn + 0.3f) * 0.5f;
            var c2 = beltB + beltDir * bh + new Vector3(0f, 0.3f, 0f);
            var h2 = new Vector3(MathF.Abs(beltDir.x) * bh + MathF.Abs(side.x) * 0.9f, 0.3f, MathF.Abs(beltDir.z) * bh + MathF.Abs(side.z) * 0.9f);
            int m2 = Physics.OverlapBoxNonAlloc(c2, h2, beltBuf, Quaternion.identity, ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < m2 && i < 64; i++)
            {
                var c = beltBuf[i];
                if (c == null) continue;
                var rb = c.attachedRigidbody;
                if (rb == null || rb.isKinematic || IsPlaten(rb) || !beltSeen.Add(rb.Pointer)) continue;
                IntPtr root = c.transform.root.Pointer;
                if (root != IntPtr.Zero && (root == playerRootPtr || root == playerBodyRootPtr)) continue;
                Vector3 v = (Vector3)rb.linearVelocity, p = (Vector3)rb.worldCenterOfMass;
                if (Dot(p - beltB, beltDir) > bedIn + 0.25f) continue;     // (well under the plate)
                float along = Dot(v, beltDir);
                Drive(rb, beltDir * Math.Clamp(6f + 24f * (BeltSpeed - along), -4f, 15f), dt);
                rb.WakeUp();
                bedPushedSL++;
            }
        }
    }

    // blood the game laid on the belt: a stain on it that goes along with it
    private void LayBeltBlood(float now)
    {
        if (fcBeltBlood.Count == 0 || beltT == null || printMat == null) return;
        foreach (var (p, ml) in fcBeltBlood)
        {
            // (several a second at most: the rest goes into the last one laid near it)
            BeltStain near = null;
            foreach (var bs in beltStains) if (bs.St?.Go != null && bs.St.Holder != null && ((Vector3)bs.St.Go.transform.position - p).magnitude < 0.07f) { near = bs; break; }
            if (near != null) { near.Ml += ml; continue; }
            if (now < beltStainAt) continue;
            beltStainAt = now + 0.12f;
            float size = Math.Clamp(0.02f + 0.045f * MathF.Sqrt(Math.Max(ml, 0.01f)), 0.02f, 0.08f);
            var st = PutStuckStain(beltT, new Vector3(p.x, beltA.y, p.z), Vector3.up, size, Math.Clamp(0.6f + ml, 0.6f, 1.2f), default);
            if (st == null) continue;
            beltStains.RemoveAll(b => b.St == st);
            beltStains.Add(new BeltStain { St = st, Ml = ml });
            if (beltStains.Count > 48) beltStains.RemoveAt(0);
            beltStainsSL++;
        }
    }

    private void MoveBeltStains(float step, float now)
    {
        if (beltStains.Count == 0) return;
        var dl = beltLocalDir * step;
        for (int i = beltStains.Count - 1; i >= 0; i--)
        {
            var bs = beltStains[i];
            var st = bs.St;
            if (st == null || st.Go == null || st.Holder == null || st.Holder.Pointer != beltT.Pointer) { beltStains.RemoveAt(i); continue; }
            st.Lp += dl;
            var w = (Vector3)beltT.TransformPoint(st.Lp);
            if (Dot(w - beltB, beltDir) < 0f) continue;
            // over the end: what is left of it drips off
            st.Holder = null;
            st.Go.SetActive(false);
            beltStains.RemoveAt(i);
            float ml = Math.Clamp(bs.Ml * 0.5f, 0.05f, 1.5f);
            int k = 1 + (int)Math.Min(3f, ml * 3f);
            for (int j = 0; j < k; j++)
                if (Droplets.Launch(w + beltDir * 0.01f + new Vector3((Rand() - 0.5f) * 0.03f, -0.02f, (Rand() - 0.5f) * 0.03f), beltDir * BeltSpeed + new Vector3(0f, -0.1f, 0f), 0.0025f + 0.002f * Rand(), BloodDroplets.Kind.Drip, ml / k))
                    beltDripsSL++;
        }
    }

    // ======================================================================== crusher and shredder
    // our pushes are given every frame, as velocity (push x time): the same however many frames there are to one of the game's physics steps
    // (it runs 90 a second; given as forces they added up, 1.6 x too strong at 144 fps)
    private static void Drive(Rigidbody rb, Vector3 acc, float dt) => rb.AddForce(acc * dt, ForceMode.VelocityChange);

    private const float MillHang = 0.24f;                    // as far as a part hangs through the nip before it is held there to be bitten off
    private const float StepFall = 9.81f / 90f;              // what one physics step adds to a fall (taken off what is held)
    private readonly List<(HitZone Z, Rigidbody Rb, Collider Sh, Vector3 E, float Sunk)> millDue = new();

    private void StepMill(Mill m, float dt, float now)
    {
        if (m == null || m.A == null || m.A.WasCollected) return;
        bool run = m.St != null && m.St.Running;
        m.Spin = Approach(m.Spin, run ? 1f : 0f, dt * (run ? 0.7f : 0.45f));
        if (m.Spin > 0.002f)
        {
            m.Ang = (m.Ang + m.Rev * 360f * m.Spin * dt) % 360f;
            m.A.rotation = Quaternion.AngleAxis(m.Ang, UnityEngine.Vector3.right) * m.A0;
            if (m.B != null && !m.B.WasCollected) m.B.rotation = Quaternion.AngleAxis(-m.Ang, UnityEngine.Vector3.right) * m.B0;
        }
        if (m.Spin > 0.2f && now >= m.HumAt) { m.HumAt = now + 1.95f; HazSound(m.Sound, m.Nip, (m.Rollers ? 0.22f : 0.18f) * (0.4f + 0.6f * m.Spin), 22f, m.Pitch * (0.75f + 0.25f * m.Spin)); }
        StepMillOut(m, now);
        if (m.Spin < 0.6f) return;
        IntPtr own = OwnBody();
        Vector3 nip = m.Nip;
        bool shake = now >= m.ShakeAt;
        if (shake) m.ShakeAt = now + 0.24f + 0.2f * Rand();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null || ((Vector3)ch.transform.position - nip).magnitude > 3.2f) continue;
            var parts = b.Parts;
            if (parts == null) continue;
            int id = 0; try { id = b.Id; } catch { }
            int inIt = 0;
            millDue.Clear();
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                Pull(z, z.Body, z.Shape);
                int k = 0;
                for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) Pull(z, q.Body, q.Shape);
            }
            void Pull(HitZone z, Rigidbody rb, Collider sh)
            {
                if (rb == null || sh == null || m.Eaten.Contains(rb.Pointer) || !rb.detectCollisions) return;
                if (spatTill.Count > 0 && spatTill.TryGetValue(rb.Pointer, out float spat)) { if (now < spat) return; spatTill.Remove(rb.Pointer); }      // (174: thrown back out)
                Vector3 c = (Vector3)rb.worldCenterOfMass;
                if (c.x < m.Min.x - 0.45f || c.x > m.Max.x + 0.45f || c.z < m.Min.z - 0.5f || c.z > m.Max.z + 0.5f || c.y > m.Max.y + 0.6f) return;
                // (what has come out under it is left alone, unless it only just went through)
                if (c.y < nip.y - (m.Through.ContainsKey(sh.Pointer) ? 1.1f : 0.45f)) return;
                inIt++;
                var at = new Vector3(Math.Clamp(c.x, nip.x - m.Half + 0.1f, nip.x + m.Half - 0.1f), nip.y, nip.z);
                var e = (Vector3)sh.ClosestPoint(at + new Vector3(0f, -0.4f, 0f));   // its lowest end over the nip
                Vector3 to = at - c, v = (Vector3)rb.linearVelocity;
                rb.WakeUp();
                // over the nip: gripped (also what only lies across their tops: bench: he lay bridged on them for 26 s, and held up by the parts
                // that weren't gripped he was trimmed 5 cm at a time). Not there yet: pulled down and in, shaken about by the rollers' ribs
                bool past = c.y < nip.y - 0.05f && MathF.Abs(c.z - nip.z) < 0.45f;      // (its middle is through already)
                if (!past && (MathF.Abs(e.z - nip.z) > 0.15f || e.y > nip.y + 0.36f))
                {
                    m.GripAt.Remove(rb.Pointer);
                    if (Carried(m, sh, c, v, out var carry)) { Drive(rb, carry + new Vector3(to.x * 2.5f, 0f, to.z * 4f), dt); m.CarriedSL++; }
                    else Drive(rb, new Vector3(to.x * 2.5f, -4.5f, to.z * 9f) - v * 1.1f, dt);
                    if (shake) rb.AddForce(RandomDir() * 0.3f + new Vector3(0f, 0.25f, 0f), ForceMode.VelocityChange);
                    return;
                }
                float sunk = nip.y - e.y;
                // no collisions with them while it goes through (by its collider: a cut gives what is left of a part a new one)
                if (!m.Through.ContainsKey(sh.Pointer) && m.Through.Count < 200)
                {
                    try { if (m.CA != null) Physics.IgnoreCollision(sh, m.CA, true); if (m.CB != null) Physics.IgnoreCollision(sh, m.CB, true); } catch { }
                    m.Through[sh.Pointer] = sh;
                }
                // drawn down at their pace, end first; held once it hangs through as far as it is bitten off (his head not so far: it is crushed
                // first; what is through already is drawn on down behind the rollers, so that what still hangs on it follows)
                bool head = RegionOf(z) == BodyRegion.Head;
                float hang = head && m.Rollers && PressK > 0f && !HeadOf(id).Off ? 0.11f : past ? 0.55f : MillHang;
                float want = -(m.Rollers ? 0.34f : 0.28f) * Math.Clamp(1f - sunk / hang, -0.4f, 1f);
                float ease = Math.Min(1f, dt * 12f);
                rb.linearVelocity = new Vector3(v.x * (1f - Math.Min(1f, dt * 4f)), want + StepFall, v.z + ((nip.z - e.z) * 4f - v.z) * ease);
                var way = at + new Vector3(0f, -hang - 0.1f, 0f) - e;
                float wm = way.magnitude;
                if (wm > 0.01f) rb.AddForceAtPosition(way * (rb.mass * 8f * dt / wm), e, ForceMode.Impulse);
                if (!m.Rollers && sunk > 0.02f) Chew(m, b, id, z, rb, e, now);
                // (177, owner: rollers "stretch or pop": he went flat all at once when he was through. Squeezed flat as he goes in, bit by bit)
                if (m.Rollers && PressK > 0f && !head && sunk > 0.02f && z.Body != null && z.Body.Pointer == rb.Pointer)
                {
                    m.Flat.TryGetValue(rb.Pointer, out float was);
                    float flat = Math.Min(0.9f, sunk / 0.26f);
                    if (flat > was + 0.09f)
                    {
                        if (m.Flat.Count > 300) m.Flat.Clear();
                        m.Flat[rb.Pointer] = flat;
                        FlattenUnder(b, z, rb, flat, false, new Vector3(0f, 0f, 1f));
                    }
                }
                IntPtr key = rb.Pointer;
                if (!m.GripAt.TryGetValue(key, out float since)) { m.GripAt[key] = since = now; if (!m.BiteAt.TryGetValue(key, out float was) || was < now + 0.22f) m.BiteAt[key] = now + 0.22f; }
                if (now < m.NextBite || (m.HoldTo.TryGetValue(key, out float hold) && now < hold)) return;
                if (past && !head) { if (now - since < 0.12f) return; }          // (crushed through: taken in at once)
                else if ((m.BiteAt.TryGetValue(key, out float due) && now < due) || (sunk < 0.04f && now - since < 0.9f)) return;
                millDue.Add((z, rb, sh, e, sunk));
            }
            if (inIt > 0) m.PulledSL++;
            if (millDue.Count == 0 || now < m.NextBite) continue;
            // one bite a frame, the one farthest through first (after the walk: a cut changes his pieces)
            millDue.Sort((x, y) => y.Sunk.CompareTo(x.Sunk));
            foreach (var d in millDue)
            {
                var region = RegionOf(d.Z);
                bool trunk = region == BodyRegion.Chest || region == BodyRegion.Pelvis;
                if (!MillBite(m, b, id, d.Z, d.Rb, d.Sh, d.E, d.Sunk, trunk, now)) { m.HoldTo[d.Rb.Pointer] = now + 0.1f; continue; }     // (held: more of him hangs on it)
                m.BiteAt[d.Rb.Pointer] = now + (trunk ? 0.5f : 0.38f);
                break;
            }
        }
        // parts that came back out (pulled out again): their collisions given back
        if (m.Through.Count > 0 && (Time.frameCount % 15) == 0)
        {
            List<IntPtr> back = null;
            foreach (var kv in m.Through)
            {
                var sh = kv.Value;
                bool gone = sh == null || sh.WasCollected;
                if (!gone)
                {
                    var bb = sh.bounds;
                    Vector3 p = (Vector3)bb.center;
                    if (bb.min.y < nip.y + 0.3f && p.x > m.Min.x - 0.6f && p.x < m.Max.x + 0.6f && p.z > m.Min.z - 0.6f && p.z < m.Max.z + 0.6f) continue;
                    try { if (m.CA != null) Physics.IgnoreCollision(sh, m.CA, false); if (m.CB != null) Physics.IgnoreCollision(sh, m.CB, false); } catch { }
                }
                (back ??= new List<IntPtr>()).Add(kv.Key);
            }
            if (back != null) foreach (var k in back) m.Through.Remove(k);
        }
        if (m.GripAt.Count > 500) m.GripAt.Clear();
        if (m.BiteAt.Count > 500) m.BiteAt.Clear();
        if (m.HeldAt.Count > 200) m.HeldAt.Clear();
        if (m.HoldTo.Count > 200) m.HoldTo.Clear();
        if (m.Crushes.Count > 500) m.Crushes.Clear();
        if (m.Fails.Count > 500) m.Fails.Clear();
    }

    // The surface of a roller carries what lies against its outer side along with it: up, over its top and in towards the nip (bench: a body
    // fallen beside the shredder's shafts lay there for 20 s). false: it lies against neither
    private static bool Carried(Mill m, Collider sh, Vector3 c, Vector3 v, out Vector3 acc)
    {
        acc = default;
        float R = m.Rollers ? 0.42f : 0.32f, speed = R * 6.2832f * m.Rev * m.Spin;
        for (int s = 0; s < 2; s++)
        {
            var tr = s == 0 ? m.A : m.B;
            if (tr == null) continue;
            var ax = (Vector3)tr.position;
            if (MathF.Abs(c.z - ax.z) > R + 0.4f) continue;
            var q = (Vector3)sh.ClosestPoint(new Vector3(c.x, ax.y, ax.z));
            float dy = q.y - ax.y, dz = q.z - ax.z, r = MathF.Sqrt(dy * dy + dz * dz), side = ax.z < m.Nip.z ? -1f : 1f;
            if (r > R + 0.08f || r < 1e-3f || dz * side < -0.02f || dy < -0.25f) continue;       // (over the nip it is gripped, not carried)
            var t = new Vector3(0f, dz * side, -dy * side) * (1f / r);                             // (the way its surface goes there)
            acc = t * Math.Clamp((speed * 1.6f - Dot(v, t)) * 14f, 0f, 24f) + new Vector3(0f, 9.81f * Math.Max(0f, t.y), 0f);
            return true;
        }
        return false;
    }

    // does anything of him still hang on this part that isn't through the nip yet itself? (his head, between the rollers: till it is crushed off)
    private bool StillOnIt(Mill m, RagdollBody b, Rigidbody rb, int id)
    {
        try
        {
            var parts = b.Parts;
            for (int i = 0; i < parts.Count; i++)
            {
                var q = parts[i];
                var qb = q?.Body;
                if (qb == null) continue;
                var j = q.Joint;
                if (j == null || j.WasCollected) continue;
                var con = j.connectedBody;
                if (con == null) continue;
                var o = qb.Pointer == rb.Pointer ? con : con.Pointer == rb.Pointer ? qb : null;
                if (o == null || m.Eaten.Contains(o.Pointer) || !o.detectCollisions) continue;
                if (m.Rollers && PressK > 0f && o.Pointer == qb.Pointer && RegionOf(q) == BodyRegion.Head && !HeadOf(id).Off) return true;
                var oc = (Vector3)o.worldCenterOfMass;
                if (oc.y < m.Nip.y - 0.03f && MathF.Abs(oc.z - m.Nip.z) < 0.45f) continue;
                return true;
            }
        }
        catch { }
        return false;
    }
    // one bite: squeezed (the rollers: Sanguine's machine-crushing gore), torn (both: it bursts), then cut off at the nip and taken in, or
    // in whole once it is through and nothing hangs on it any more. false: nothing done yet (held: more of him hangs on it, which follows)
    private bool MillBite(Mill m, RagdollBody b, int id, HitZone z, Rigidbody rb, Collider sh, Vector3 e, float sunk, bool trunk, float now)
    {
        bool isPiece = z.Body == null || z.Body.Pointer != rb.Pointer;
        bool head = RegionOf(z) == BodyRegion.Head;
        IntPtr key = rb.Pointer;
        var c = (Vector3)rb.worldCenterOfMass;
        var n = c - e;
        float reach = n.magnitude;                              // from its end to its middle
        n = reach > 1e-3f ? n * (1f / reach) : Vector3.up;
        if (n.y < 0.35f) n = Unit(n + Vector3.up * (0.35f - n.y));
        float size = 0.3f;
        try { var ex = sh.bounds.extents; size = 2f * Math.Max(ex.x, Math.Max(ex.y, ex.z)); } catch { }
        float slice = Math.Clamp((Math.Max(0f, sunk) + 0.015f) / Math.Max(n.y, 0.35f), 0.05f, MillHang + 0.08f);     // (cut at the nip: what is past it goes)
        bool through = c.y < m.Nip.y - 0.01f || (!trunk && reach < 0.1f);     // (its middle is through, or it is thin and lies along them)
        bool stub = reach < slice * 0.5f + 0.03f || size < slice + 0.05f;
        m.Crushes.TryGetValue(key, out int crushes);
        bool ownHead = head && !isPiece && (m.Rollers ? PressK > 0f : HeadsK > 0f) && !HeadOf(id).Off;               // (his head breaks its own way)
        bool first = m.Rollers && !isPiece && !head && !through && crushes == 0 && PressK > 0f;                       // (crushed first: it bursts before it goes through)
        // more of him hangs on it that isn't through yet: held and drawn on down, so that follows; if it takes too long, cut off at the nip
        bool whole = !ownHead && !first && (through || stub), atNip = false;
        if (whole)
        {
            if (StillOnIt(m, b, rb, id))
            {
                if (!m.HeldAt.TryGetValue(key, out float held)) m.HeldAt[key] = held = now;
                float wait = now - held;
                if (wait < 1.6f) return false;
                atNip = through && wait < 5f;
                whole = !atNip;
            }
            else m.HeldAt.Remove(key);
        }
        // (174: gone as its middle was through, half a thigh vanished in one frame) all the way down first
        if (whole && !m.Rollers && !stub)
        {
            float top = m.Nip.y;
            try { top = sh.bounds.max.y; } catch { }
            if (!throughSince.TryGetValue(key, out float ts) || now < ts || now - ts > 6f) { throughSince[key] = ts = now; if (throughSince.Count > 200) { throughSince.Clear(); throughSince[key] = now; } }
            if (top > m.Nip.y + 0.04f && now - ts < 1.5f) return false;
            throughSince.Remove(key);
        }
        m.BitesSL++;
        m.NextBite = now + 0.1f;
        string how = "";
        float kg = 0f;
        // squeezed / torn: the machine-crushing gore (FlowCore.Press.cs) as if a press held it, harder with each bite
        bool crushedHead = false;
        if (PressK > 0f && !isPiece && !whole && (!head || m.Rollers))
        {
            m.Crushes[key] = ++crushes;
            float cc = Math.Min(1f, 0.1f + 0.2f * crushes);      // (0.3, 0.5, 0.7 ..: each past the next step at which a part bursts open, FlowCore.Press.cs)
            // (squeezed from the side of the roller it is nearer: the way the gore is laid out)
            Vector3 from = new Vector3(0f, 0f, c.z >= m.Nip.z ? -1f : 1f);
            try
            {
                var inj = b.Injuries;
                if (inj != null)
                {
                    NoteMachineCrush(inj.Pointer, z.Pointer, false, cc, head ? c - from * 0.07f : e, head ? from * -1f : from, false, 0.5f, 9000f);
                    if (!head) NoteCrushOpen(inj.Pointer, z.Pointer, false, cc, from);
                    m.CrushSL++;
                    how = $"{(m.Rollers ? "crushed" : "torn")} ({cc:0.00} of the way)";
                }
            }
            catch { }
            if (head)
            {
                crushedHead = true;
                // (its caving in and crushing flat: PressHead; what is left goes in once it is off)
                if (!HeadOf(id).Off) { how += "; his head squeezed between the rollers"; GoreSound(crushes >= 3 ? GoreMix.Kind.Cave : GoreMix.Kind.Crunch, e, 0.8f, 0.85f + 0.1f * Rand()); }
            }
            else if (trunk && crushes >= 2) { try { if (!b.Dead) b.Kill(); } catch { } }
        }
        if (crushedHead && !HeadOf(id).Off && crushes < 9) { }
        else if (!isPiece && head && HeadsK > 0f && !m.Rollers && GrindHead(b, id, e, n, slice, now, out string hh, out bool broke, m.Why))
        {
            how = hh;
            m.HeadsSL++;
            if (broke) kg += 0.9f;
        }
        else if (first) how += "; to go through at the next bite";
        else if (whole)
        {
            if (m.Rollers) { kg += MillThrough(m, b, rb, z, id, now); how += (how.Length > 0 ? "; " : "") + "crushed through into the bin"; }
            else if (SpitOut(m, b, rb, z, id, now)) { kg += 0.6f; how += (how.Length > 0 ? "; " : "") + "thrown back out"; }
            else kg += MillSwallow(m, b, rb, z);
            m.WholeSL++;
            how += $"{(how.Length > 0 ? "; " : "")}{(through ? "through: " : "")}what was left of it ({size * 100f:0} cm) taken in";
        }
        else
        {
            string words = "";
            m.NextBite = now + 0.24f;                          // (the game's cut costs far more than the rest)
            if (atNip) n = Vector3.up;
            var p = atNip ? new Vector3(c.x, m.Nip.y - 0.01f, m.Nip.z) : e + n * slice;
            var move = Unit(Cross(n, RandomDir()) + new Vector3(0.001f, 0f, 0f));
            float half = trunk ? 0.34f : head ? 0.2f : 0.16f;
            int made = Chop(b, rb, p, n, move, half, true, false, ref words, half, true);
            if (made <= 0) made = Chop(b, rb, p, n, move, half, false, true, ref words, half, true);
            int taken = 0;
            if (made > 0)
            {
                ownChopAt = -9f;                              // (a machine's blade: cut ends of ours, FlowCore.Strands.cs)
                sawCutBody = b.Pointer; sawCutAt = now; TornCut(b, now);
                m.CutsSL++;
                m.Fails.Remove(key);
                void Take(Rigidbody q)
                {
                    if (q == null || m.Eaten.Contains(q.Pointer)) return;
                    var qc = (Vector3)q.worldCenterOfMass;
                    if (Dot(qc - p, n) < 0f && MathF.Abs(qc.z - m.Nip.z) < 0.5f)
                    {
                        if (m.Rollers) { kg += MillThrough(m, b, q, z, id, now); taken++; }
                        else if (SpitOut(m, b, q, z, id, now)) kg += 0.6f;
                        else { kg += MillSwallow(m, b, q, z); taken++; }
                    }
                }
                Take(z.Body);
                int k = 0;
                for (var q = z.Piece; q != null && k < 24; q = q.Next, k++) Take(q.Body);
            }
            else
            {
                m.Fails.TryGetValue(key, out int f);
                m.Fails[key] = ++f;
                if ((f >= 3 && size < 0.28f) || f >= 6) { kg += MillSwallow(m, b, rb, z); taken++; m.WholeSL++; m.Fails.Remove(key); }
            }
            how += $"{(how.Length > 0 ? "; " : "")}{(made > 0 ? $"cut off {(atNip ? "at the nip, the rest still hanging above it" : $"{slice * 100f:0} cm from its end")} ({words}), {taken} piece(s) taken in" : taken > 0 ? $"not cut by the game ({words}) after several tries: in whole" : $"not cut by the game ({words})")}";
        }
        if (kg > 0f)
        {
            m.KgSL += kg;
            m.Queue = Math.Min(m.Queue + Math.Clamp(kg * 6f, 3f, 40f), 140f);
            m.QueueBody = b.Pointer; m.QueueId = id;
        }        // blood squeezed up out of the nip, bones cracking
        var up = Vector3.up;
        if (m.Rollers)
        {
            HeadBlood(m.Nip + new Vector3(Math.Clamp(e.x - m.Nip.x, -m.Half, m.Half), 0.04f, 0f), Unit(up + new Vector3(0f, 0f, (Rand() - 0.5f) * 1.6f)), 0.55f, 18 + (int)(16 * Math.Min(1f, kg)), now);
            HazSound(HazardSound.GrindBite, m.Nip, 0.6f, 18f, 0.72f + 0.12f * Rand());
            GoreSound(GoreMix.Kind.Crunch, e, 0.55f, 0.8f + 0.15f * Rand());
        }
        else
        {
            HeadBlood(e + up * 0.08f, Unit(up + RandomDir() * 0.5f), 0.7f, 22 + (int)(20 * Math.Min(1f, kg)), now);
            Remains(e + up * 0.12f, up, 3.2f, 1.2f, kg, head, trunk, b.Pointer, id, now);
            if (trunk) RemainsInside(b, id, z, e + up * 0.1f, up, now, m.Why);
            HazSound(HazardSound.GrindBite, e, 0.65f, 20f, 0.8f + 0.15f * Rand());
            GoreSound(Rand() < 0.5f ? GoreMix.Kind.Burst : GoreMix.Kind.Squish, e, 0.6f, 0.85f + 0.1f * Rand());
            // torn bits thrown up out of the pit, strips of him caught on the cutters
            if (Settings.Gore(Settings.FleshChunks) > 0f)
                for (int i = 0; i < 3; i++)
                {
                    var bit = Throw(e + up * 0.1f + RandomDir() * 0.04f, (up * (1.6f + 2.2f * Rand()) + RandomDir() * 1.1f) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), 0.005f + 0.008f * Rand(), i == 2 && Rand() < 0.5f ? (byte)2 : (byte)0, b.Pointer, id, now);
                    if (bit != null) bit.Quiet = true;
                }
            CatchOnCutters(m, e, now);
        }
        NoteBleeding(e);
        if (Settings.DebugLog.Value && fcLogs++ < 60)
            Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}{(isPiece ? " (a piece of it)" : "")} INTO {m.Why.ToUpperInvariant()} ({size * 100f:0} cm, {sunk * 100f:0} cm past the nip): {how}{(kg > 0f ? $"; {kg:0.0} kg of him taken in" : "")}");
        return true;
    }
    private int fcLogs;

    // strips of him caught on the shredder's cutters: going round with its shafts
    private void CatchOnCutters(Mill m, Vector3 e, float now)
    {
        if (StrandK <= 0f || m.A == null) return;
        m.Caught.RemoveAll(t => t == null || t.Until < now);
        int k = 1 + (Rand() < 0.5f ? 1 : 0);
        for (int i = 0; i < k && m.Caught.Count < 14; i++)
        {
            var shaft = Rand() < 0.5f ? m.A : m.B;
            if (shaft == null) continue;
            Vector3 sc = (Vector3)shaft.position;
            float x = Math.Clamp(e.x + (Rand() - 0.5f) * 0.3f, m.Nip.x - m.Half + 0.1f, m.Nip.x + m.Half - 0.1f);
            float a = 6.2832f * Rand();
            var off = new Vector3(0f, MathF.Cos(a), MathF.Sin(a));
            var at = new Vector3(x, sc.y, sc.z) + off * 0.33f;
            var t = HangTag(shaft, at, off, now);
            if (t == null) continue;
            t.Rest = 0.04f + 0.1f * Rand();
            t.R = 0.0018f + 0.0022f * Rand();
            t.Until = now + 25f + 20f * Rand();
            m.Caught.Add(t);
            m.CaughtSL++;
        }
    }

    // what it took in comes out: crushed flesh dropping out under the rollers into the bin, shreds and blood thrown up out of the shredder's pit
    private void StepMillOut(Mill m, float now)
    {
        if (m.Queue <= 0f || now < m.MinceAt) return;
        m.MinceAt = now + 0.1f + 0.1f * Rand();
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f);
        int k = 1 + (m.Queue > 30f ? 1 : 0);
        for (int i = 0; i < k && m.Queue > 0f; i++)
        {
            m.Queue -= 1f;
            if (Settings.Gore(Settings.FleshChunks) <= 0f) continue;
            Vector3 at, v;
            float size;
            if (m.Rollers)
            {
                at = new Vector3(m.Nip.x + (Rand() - 0.5f) * 2f * (m.Half - 0.1f), m.Nip.y - 0.75f, m.Nip.z + (Rand() - 0.5f) * 0.3f);
                v = new Vector3((Rand() - 0.5f) * 0.3f, -0.4f - 0.6f * Rand(), (Rand() - 0.5f) * 0.3f);
                size = 0.012f + 0.014f * Rand();
            }
            else
            {
                at = m.Nip + new Vector3((Rand() - 0.5f) * 2f * (m.Half - 0.15f), 0.15f, (Rand() - 0.5f) * 0.4f);
                v = (Vector3.up * (1.8f + 2.4f * Rand()) + RandomDir() * 0.9f) * far;
                size = 0.006f + 0.01f * Rand();
            }
            var bit = Throw(at, v, size, Rand() < 0.1f ? (byte)2 : (byte)0, m.QueueBody, m.QueueId, now);
            if (bit == null) continue;
            bit.Quiet = true;
            m.MinceSL++;
            m.Mince.Add(bit);
            while (m.Mince.Count > 70)
            {
                var old = m.Mince[0];
                m.Mince.RemoveAt(0);
                int idx = chunks.IndexOf(old);
                if (idx >= 0) { PutAway(old); chunks.RemoveAt(idx); }
            }
        }
        if (Rand() < 0.55f)
        {
            if (m.Rollers)
            {
                var at = new Vector3(m.Nip.x + (Rand() - 0.5f) * 1.4f, m.Nip.y - 0.7f, m.Nip.z);
                int n = 3 + rng.Next(4);
                for (int j = 0; j < n; j++)
                {
                    var p = at + new Vector3((Rand() - 0.5f) * 0.2f, 0f, (Rand() - 0.5f) * 0.25f);
                    var dv = new Vector3((Rand() - 0.5f) * 0.4f, -0.5f - Rand(), (Rand() - 0.5f) * 0.4f);
                    float ml = 0.2f + 0.6f * Rand();
                    if (Droplets.Launch(p, dv, 0.003f + 0.003f * Rand(), BloodDroplets.Kind.Spurt, ml, 0x3D000000 + rng.Next(0xFFFFF))) TrackDrop(p, dv, ml);
                }
            }
            else HeadBlood(m.Nip + new Vector3((Rand() - 0.5f) * 1.6f, 0.1f, 0f), Vector3.up, 0.8f, 6 + rng.Next(6), now);
        }
    }

    private float MillSwallow(Mill m, RagdollBody b, Rigidbody rb, HitZone z)
    {
        if (rb == null || m.Eaten.Contains(rb.Pointer)) return 0f;
        float kg = 1f;
        try { kg = Math.Clamp(rb.mass, 0.2f, 20f); } catch { }
        m.Eaten.Add(rb.Pointer);
        if (m.Eaten.Count > 2000) m.Eaten.Clear();
        m.Through.Remove(rb.Pointer);
        PutPieceAway(rb, m.Mark, new Vector3(0f, -0.6f, 0f), b);
        m.EatenSL++; m.EatenAll++;
        KillIfVital(b, z, rb);
        return kg;
    }

    // his chest, belly or head gone into a machine: he is dead
    private void KillIfVital(RagdollBody b, HitZone z, Rigidbody rb)
    {
        try
        {
            if (z == null || z.Body == null || z.Body.Pointer != rb.Pointer) return;
            var r = z.Region;
            if ((r == BodyRegion.Chest || r == BodyRegion.Pelvis || r == BodyRegion.Head) && !b.Dead) b.Kill();
        }
        catch { }
    }

    private static BodyRegion RegionOf(HitZone z) { try { return z.Region; } catch { return BodyRegion.Chest; } }
    private static float Approach(float a, float b, float step) => a < b ? Math.Min(b, a + step) : Math.Max(b, a - step);

    // ======================================================================== the exhaust fan
    private void StepFan(float dt, float now)
    {
        if (fanBl == null || fanBl.WasCollected || fanHubT == null) return;
        bool run = fcFanSt != null && fcFanSt.Running;
        fanSpin = Approach(fanSpin, run ? 1f : 0f, dt * (run ? 0.35f : 0.2f));
        if (fanSpin > 0.001f)
        {
            fanAng = (fanAng + 2.2f * 360f * fanSpin * dt) % 360f;
            fanBl.rotation = Quaternion.AngleAxis(fanAng, fanAxis) * fanB0;
        }
        if (fanSpin > 0.06f && now >= fanHumAt) { fanHumAt = now + 2.2f; HazSound(HazardSound.FanDrone, fanHub, 0.1f + 0.3f * fanSpin, 34f, 0.55f + 0.5f * fanSpin); }
        // the blood on its blades: they go red, and fling it off as they spin
        if (MathF.Abs(fanBlood - fanBloodShown) > 0.02f || (fanBlood <= 0f && fanBloodShown > 0f)) ShowFanBlood();
        ShowBlockBlood();
        if (fanBlood > 0f)
        {
            fanBlood = Math.Max(0f, fanBlood - dt * (0.002f + 0.01f * fanSpin * fanBlood));
            if (fanSpin > 0.3f)
            {
                fanCastDue += dt * 14f * Math.Min(1f, fanBlood) * fanSpin;
                while (fanCastDue >= 1f)
                {
                    fanCastDue -= 1f;
                    float a = 6.2832f * Rand(), r = 0.5f + 0.72f * Rand();
                    var rad = RadialAt(a);
                    var p = fanHub + rad * r + fanAxis * 0.03f;
                    var v = Unit(Cross(fanAxis, rad)) * (2.2f * 6.2832f * r * fanSpin * (0.6f + 0.3f * Rand())) + fanAxis * (0.5f + 1.5f * Rand());
                    float ml = 0.03f + 0.1f * Rand();
                    if (Droplets.Launch(p, v, 0.0015f + 0.0015f * Rand(), BloodDroplets.Kind.Spray, ml, 0x3C800000 + rng.Next(0xFFFFF))) { TrackDrop(p, v, ml); fanCastSL++; }
                }
            }
        }
        if (fanSpin < 0.15f) return;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null) continue;
            var cp0 = (Vector3)ch.transform.position;
            if ((cp0 - fanHub).magnitude > FanFar + 1f || Dot(cp0 - fanHub, fanAxis) < -0.8f) continue;
            var parts = b.Parts;
            if (parts == null) continue;
            HitZone hitZ = null; Rigidbody hitRb = null; Collider hitSh = null; Vector3 hitP = default; float hitDeep = 0.07f;     // (the pitched blades' front edges stand 8 cm out)
            HitZone stillZ = null; Rigidbody stillRb = null; Collider stillSh = null;
            bool wasHit = fanBodyAt.ContainsKey(b.Pointer);
            HitZone nearZ = null; Rigidbody nearRb = null; Collider nearSh = null; Vector3 nearP = default; float nearDeep = 0.32f;
            bool sucked = false;
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                Suck(z, z.Body, z.Shape);
                int k = 0;
                for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) Suck(z, q.Body, q.Shape);
            }
            void Suck(HitZone z, Rigidbody rb, Collider sh)
            {
                if (rb == null || sh == null || !rb.detectCollisions) return;
                Vector3 c = (Vector3)rb.worldCenterOfMass, rel = c - fanHub;
                float dist = rel.magnitude, front = Dot(rel, fanAxis);
                // (174: parts shot through between two blades uncut, and what was behind them was erased: 15 of 17) the blades turn back what they
                // have not cut small: it stays before them till it is
                bool turned = false;
                if (fanSpin > 0.3f && dist < FanR + 0.6f && front > -0.45f && front < 0.5f && (rel - fanAxis * front).magnitude < FanR)
                {
                    float deep = Dot((Vector3)sh.ClosestPoint(c - fanAxis * 1f) - fanHub, fanAxis);
                    if (deep < 0.015f)
                    {
                        var vv = (Vector3)rb.linearVelocity;
                        float along = Dot(vv, fanAxis), want = Math.Clamp(-deep * 12f, 0.5f, 5f);
                        if (along < want) rb.linearVelocity = vv + fanAxis * (want - along);
                        turned = true;
                    }
                }
                // (149) through the blades and out behind them, or wedged between their tips and the housing: they have it
                if (wasHit && fanSpin > 0.3f && dist < 4f && front < -0.3f) { stillZ = z; stillRb = rb; stillSh = sh; return; }
                if (wasHit && fanSpin > 0.55f && dist < 2.4f)
                {
                    // (or going round before them for 6 s without ever meeting them: a cut-off arm did, 23 s in the bench)
                    bool known = fanStillSince.TryGetValue(rb.Pointer, out var ss);
                    if (known && now - ss.In > 6f) { stillZ = z; stillRb = rb; stillSh = sh; }
                    else if (!known || (c - ss.P).sqrMagnitude > 0.05f) fanStillSince[rb.Pointer] = (now, c, known ? ss.In : now);
                    else if (now - ss.At > 1.3f) { stillZ = z; stillRb = rb; stillSh = sh; }
                }
                else fanStillSince.Remove(rb.Pointer);
                if (dist > FanFar || front < -0.9f) return;
                float k = fanSpin * MathF.Pow(Math.Clamp(1f - (dist - 0.3f) / (FanFar - 0.3f), 0f, 1f), 1.2f);
                if (k > 0.002f)
                {
                    // (149: towards the blades' reach, not the hub's middle: what was drawn there lay against its nose, 12 cm out, and nothing
                    // cut it any more. Owner: "they pull him into the middle then stop")
                    var flat = rel - fanAxis * front;
                    float fm = flat.magnitude;
                    var ring = fm > 0.05f ? flat * (0.55f / fm) : RadialAt((rb.Pointer.GetHashCode() >> 4 & 1023) * 0.37f) * 0.55f;
                    var goal = dist > 1.6f ? default : ring - fanAxis * 0.05f;
                    var gd = goal - rel;
                    float gm = gd.magnitude;
                    var dir = gm > 1e-3f ? gd * (1f / gm) : fanAxis * -1f;
                    var sw = Cross(fanAxis, rel);
                    float swm = sw.magnitude;
                    var v = (Vector3)rb.linearVelocity;
                    if (Dot(v, dir) < 7f)
                    {
                        var acc = dir * ((turned ? 6f : 36f) * k) + (swm > 1e-3f ? sw * (8f * k / swm) : default) + new Vector3(0f, dist > 1.5f ? 4.5f * fanSpin * Math.Min(1f, k * 6f) : 0f, 0f);
                        Drive(rb, acc, dt);
                        rb.WakeUp();
                    }
                    sucked = true;
                }
                // the blades: what reaches their plane within their reach
                if (dist > FanR + 0.7f || fanSpin < 0.3f) return;
                if (fanPartAt.TryGetValue(rb.Pointer, out float pt) && now < pt) return;
                var q2 = c - fanAxis * front;
                var cp = (Vector3)sh.ClosestPoint(q2 - fanAxis * 0.08f);
                float cf = Dot(cp - fanHub, fanAxis);
                var cr = cp - fanHub - fanAxis * cf;
                if (cr.magnitude > FanR) return;
                if (cf < nearDeep) { nearDeep = cf; nearZ = z; nearRb = rb; nearSh = sh; nearP = cp; }
                if (cf > hitDeep) return;
                hitDeep = cf; hitZ = z; hitRb = rb; hitSh = sh; hitP = cp;
            }
            if (sucked) fanSuckSL++;
            // (149) lying against the hub, or held off the blades by a stump of his own: after half a second they catch him all the same
            if (hitRb != null || nearRb == null || fanSpin < 0.55f) fanNearSince.Remove(b.Pointer);
            else if (!fanNearSince.TryGetValue(b.Pointer, out float ns)) fanNearSince[b.Pointer] = now;
            else if (now - ns > 0.5f) { hitZ = nearZ; hitRb = nearRb; hitSh = nearSh; hitP = nearP; fanNearSince[b.Pointer] = now - 0.2f; fanCaughtSL++; }
            if (stillRb != null && now >= fanHitAt && stillRb.detectCollisions)
            {
                fanStillSince.Remove(stillRb.Pointer);
                Vector3 sc = stillRb.worldCenterOfMass;
                bool main = stillZ.Body != null && stillZ.Body.Pointer == stillRb.Pointer;
                if (main && RegionOf(stillZ) == BodyRegion.Head && HeadsK > 0f && Dot(sc - fanHub, fanAxis) > -0.3f)
                {
                    stillRb.linearVelocity = Unit(fanHub - sc + fanAxis * 0.9f) * 3.5f;      // (out and in again: his head breaks at the blades)
                }
                else
                {
                    fanHitAt = now + 0.1f;
                    fanWedgedSL++;
                    FanShred(b, stillRb, stillZ, sc, Unit(Cross(fanAxis, sc - fanHub)), now);
                    HazSound(HazardSound.FanChop, sc, 0.8f, 28f, 0.85f + 0.2f * Rand());
                }
            }
            if (hitRb != null && now >= fanHitAt && !(fanBodyAt.TryGetValue(b.Pointer, out float bt) && now < bt))
            {
                fanHitAt = now + 0.1f;
                fanBodyAt[b.Pointer] = now + 0.13f;
                FanHit(b, hitZ, hitRb, hitSh, hitP, now);
            }
        }
        if (fanPartAt.Count > 400) fanPartAt.Clear();
        if (fanBodyAt.Count > 100) fanBodyAt.Clear();
        if (fanNearSince.Count > 100) fanNearSince.Clear();
        if (fanStillSince.Count > 400) fanStillSince.Clear();
    }
    private readonly Dictionary<IntPtr, float> fanNearSince = new();
    private readonly Dictionary<IntPtr, (float At, Vector3 P, float In)> fanStillSince = new();
    private readonly Dictionary<IntPtr, int> fanSever = new();
    private int fanCaughtSL, fanWedgedSL;

    // a way out from the hub in the blades' plane (angle a)
    private Vector3 RadialAt(float a)
    {
        var u = Unit(Cross(fanAxis, MathF.Abs(fanAxis.y) < 0.9f ? Vector3.up : new Vector3(1f, 0f, 0f)));
        var w = Cross(fanAxis, u);
        return u * MathF.Cos(a) + w * MathF.Sin(a);
    }

    private void FanHit(RagdollBody b, HitZone z, Rigidbody rb, Collider sh, Vector3 cp, float now)
    {
        fanHitsSL++;
        int id = 0; try { id = b.Id; } catch { }
        var rad = cp - fanHub - fanAxis * Dot(cp - fanHub, fanAxis);
        float rm = rad.magnitude;
        var radU = rm > 1e-3f ? rad * (1f / rm) : RadialAt(6.2832f * Rand());
        var t = Unit(Cross(fanAxis, radU));
        bool isPiece = z.Body == null || z.Body.Pointer != rb.Pointer;
        var region = RegionOf(z);
        bool trunk = region == BodyRegion.Chest || region == BodyRegion.Pelvis, head = region == BodyRegion.Head;
        fanPartAt[rb.Pointer] = now + 0.32f;
        float size = 0.3f;
        try { var ex = sh.bounds.extents; size = 2f * Math.Max(ex.x, Math.Max(ex.y, ex.z)); } catch { }
        string how = "";
        int shred = 0, flung = 0;
        fanTimes.TryGetValue(rb.Pointer, out int times);
        fanTimes[rb.Pointer] = ++times;
        fanFails.TryGetValue(rb.Pointer, out int fails);
        if (fanTimes.Count > 400) { fanTimes.Clear(); fanFails.Clear(); }
        if (!isPiece && head && HeadsK > 0f && GrindHead(b, id, cp, fanAxis, 0.06f, now, out string hh, out bool broke, "the fan's blades"))
        {
            how = hh;
            fanHeadsSL++;
        }
        else if (size < 0.15f || (times >= 9 && size < 0.36f) || times >= 16 || (fails >= 5 && !trunk) || fails >= 9)
        {
            FanShred(b, rb, z, cp, t, now);
            shred++;
            how = $"shredded ({size * 100f:0} cm{(times > 1 ? $", hit {times}x" : "")}{(fails > 0 ? $", not cut by the game {fails}x" : "")})";
        }
        else
        {
            // cut off where the blades' front edges are, at least 5 cm into what reached them (bench: cut 1 cm in, a limb was trimmed for ever)
            var c = (Vector3)rb.worldCenterOfMass;
            var pc = c - fanAxis * Dot(c - fanHub, fanAxis);
            var p0 = cp - fanAxis * Dot(cp - fanHub, fanAxis);
            var dpc = pc - p0;
            float dm = dpc.magnitude;
            var p = p0 + (dm > 0.06f ? dpc * (0.06f / dm) : dpc) + fanAxis * Math.Max(0.06f, Dot(cp - fanHub, fanAxis) + 0.05f);
            float half = trunk ? 0.32f : head ? 0.2f : 0.16f;
            string words = "";
            int made = Chop(b, rb, p, fanAxis, t, half, true, false, ref words, half, true);
            if (made <= 0) made = Chop(b, rb, p, fanAxis, t, half, false, true, ref words, half, true);
            if (made > 0)
            {
                ownChopAt = -9f;                              // (a machine's blade: cut ends of ours)
                sawCutBody = b.Pointer; sawCutAt = now; TornCut(b, now);
                fanCutsSL++;
                fanFails.Remove(rb.Pointer);
                // what is now past the blades: small bits shredded, the rest flung back out into the hall
                void Past(Rigidbody q)
                {
                    if (q == null || !q.detectCollisions) return;
                    var qc = (Vector3)q.worldCenterOfMass;
                    if (Dot(qc - p, fanAxis) > 0f) return;
                    float qs = 0.3f;
                    try { var sq = FindShapeOf(z, q); if (sq != null) { var ex = sq.bounds.extents; qs = 2f * Math.Max(ex.x, Math.Max(ex.y, ex.z)); } } catch { }
                    if (qs < 0.16f || Rand() < 0.12f) { FanShred(b, q, z, qc, t, now); shred++; }
                    else { Fling(q, qc); flung++; }
                }
                Past(z.Body);
                int k = 0;
                for (var q = z.Piece; q != null && k < 24; q = q.Next, k++) Past(q.Body);
            }
            else fanFails[rb.Pointer] = fails + 1;
            // (174) every blade opens him: torn where it struck, his insides with it
            if (!isPiece && times <= 7 && MachineTear(b, id, z, cp, fanAxis * -1f + t * 0.5f, 2.2f + 0.8f * times, "the fan's blades", now) && trunk && times >= 2) RemainsInside(b, id, z, cp, fanAxis, now, "the fan's blades");
            Remains(cp + fanAxis * 0.05f, Unit(t + fanAxis * 0.6f), 5f, 1.4f, trunk ? 2.5f : 1f, head, trunk, b.Pointer, id, now);
            if (trunk && times >= 4) { try { if (!b.Dead) b.Kill(); } catch { } }
            how = made > 0 ? $"cut at the blades ({words}): {shred} piece(s) shredded, {flung} flung back out" : $"not cut by the game ({words}): knocked back";
        }
        // what is still in front of them is knocked back out (to be sucked in again)
        try { if (rb.detectCollisions && Dot((Vector3)rb.worldCenterOfMass - fanHub, fanAxis) > -0.05f) { rb.AddForce(fanAxis * (2f + 2f * Rand()) + t * (1.2f + 1.5f * Rand()), ForceMode.VelocityChange); fanKnockSL++; } } catch { }
        // blood thrown off in a ring, bits of him across the hall
        HeadBlood(cp + fanAxis * 0.02f, Unit(t * 0.9f + fanAxis * 0.55f), 0.9f, 30, now);
        HeadBlood(cp + fanAxis * 0.02f, Unit(t * -0.25f + fanAxis * 1f + radU * 0.3f), 0.7f, 14, now);
        fanBlood = Math.Min(1.2f, fanBlood + 0.07f);
        BloodyFan(cp, trunk || head ? 1.3f : 1f);
        if (Settings.Gore(Settings.FleshChunks) > 0f)
        {
            float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f);
            for (int i = 0; i < 3 + rng.Next(3); i++)
            {
                var v = (t * (3f + 4f * Rand()) + fanAxis * (1f + 2f * Rand()) + radU * (Rand() * 1.5f) + RandomDir() * 0.6f) * far;
                var bit = Throw(cp + fanAxis * 0.04f + RandomDir() * 0.03f, v, 0.005f + 0.01f * Rand(), head && Rand() < 0.4f ? (byte)1 : Rand() < 0.2f ? (byte)2 : (byte)0, b.Pointer, id, now);
                if (bit != null) bit.Quiet = i > 0;
            }
        }
        HazSound(HazardSound.FanChop, cp, 0.85f, 28f, 0.9f + 0.2f * Rand());
        GoreSound(shred > 0 ? GoreMix.Kind.Blast : GoreMix.Kind.Burst, cp, 0.65f, 0.9f + 0.1f * Rand());
        NoteBleeding(cp);
        if (Settings.DebugLog.Value && fcLogs++ < 60)
            Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}{(isPiece ? " (a piece of it)" : "")} INTO THE FAN'S BLADES ({size * 100f:0} cm, {rm * 100f:0} cm out from its hub, the fan at {fanSpin * 100f:0}%): {how}");

        void Fling(Rigidbody q, Vector3 qc)
        {
            q.linearVelocity = t * (4f + 4f * Rand()) + radU * (1f + 2f * Rand()) + fanAxis * (2.5f + 3f * Rand());
            q.angularVelocity = RandomDir() * (10f + 15f * Rand());
            fanPartAt[q.Pointer] = now + 0.8f;
            fanFlungSL++;
        }
    }

    private static Collider FindShapeOf(HitZone z, Rigidbody rb)
    {
        if (z.Body != null && z.Body.Pointer == rb.Pointer) return z.Shape;
        int k = 0;
        for (var q = z.Piece; q != null && k < 24; q = q.Next, k++) if (q.Body != null && q.Body.Pointer == rb.Pointer) return q.Shape;
        return null;
    }

    // (186, owner: "the fan itself also appears to get no blood on it": only the first of its two materials was tinted, that of its hub) Patches of blood on its blades
    // (the map's shader, FlowCore.Site.Blood.cs), drops and streaks flung out along them (FlowCore.Marks.cs), and all of it a little red
    private readonly List<(Material M, Color C)> fanMats = new();
    private int fanSplatsSL;
    private void FanTakesBlood(MeshRenderer mr)
    {
        fanMats.Clear();
        try { var ms = mr.materials; for (int i = 0; ms != null && i < ms.Length; i++) if (ms[i] != null) fanMats.Add((ms[i], ms[i].GetColor("_Color"))); }
        catch { fanMats.Clear(); }
        blockBlood[fanBl.Pointer] = new BlockBlood { Mr = mr };
    }
    private void ShowFanBlood()
    {
        fanBloodShown = fanBlood;
        try { foreach (var (m, c) in fanMats) m.SetColor("_Color", Color.Lerp(c, new Color(0.24f, 0.015f, 0.012f), Math.Min(0.38f, 0.45f * Math.Max(0f, fanBlood)))); } catch { fanMats.Clear(); }
    }
    private void BloodyFan(Vector3 at, float k)
    {
        if (fanBl == null || fanBl.WasCollected || !Settings.BloodOn) return;
        try
        {
            Vector3 l = fanBl.InverseTransformPoint(at);
            if (!IsFiniteV(l)) return;
            const float step = 1.04719755f, cp = 0.88294759f, sp = 0.46947156f;      // (six blades, pitched 28 degrees)
            int hit = (int)MathF.Round(MathF.Atan2(l.y, l.x) / step);
            float r0 = Math.Clamp(MathF.Sqrt(l.x * l.x + l.y * l.y), 0.32f, 1.12f);
            var sheet = speckMat != null && !specksBroken && WallSpray > 0f ? SheetOn(fanBl) : null;
            for (int q = 0; q < 3; q++)
            {
                int blade = q == 0 ? hit : hit + rng.Next(1, 6);
                float a = blade * step, ca = MathF.Cos(a), sa = MathF.Sin(a), rr = q == 0 ? r0 : 0.3f + 0.85f * Rand();
                Vector3 On(float x, float y, float z) { float yy = y * cp - z * sp, zz = y * sp + z * cp; return new Vector3(ca * x - sa * yy, sa * x + ca * yy, zz); }
                // (its front face is the one towards the hall: he is thrown at that one)
                float face = Dot((Vector3)fanBl.TransformDirection(On(0f, 0f, 1f)), fanAxis) > 0f ? 1f : -1f;
                if (q < 2) { SplatOn(fanBl, fanBl.TransformPoint(On(rr, Gauss() * 0.06f, 0.010f * face)), (0.07f + 0.10f * Rand()) * k, 0.30f); fanSplatsSL++; }
                for (int i = 0, n = (int)((q == 0 ? 12 : 6) * k); sheet != null && i < n; i++)
                {
                    float x = Math.Clamp(rr + Gauss() * 0.16f, 0.24f, 1.20f), y = Math.Clamp(Gauss() * 0.08f, -0.155f, 0.155f), f = Rand() < 0.8f ? face : -face;
                    LayLocal(sheet, On(x, y, 0.0092f * f), On(0f, 0f, f), 0.01f + 0.30f * Rand() * Rand(), On(1f, 0.25f * Gauss(), 0f) * (2f + 3f * Rand()), 1.1f);
                }
            }
            // and its hub
            if (Rand() < 0.35f) SplatOn(fanBl, fanBl.TransformPoint(new Vector3(Gauss() * 0.08f, Gauss() * 0.08f, 0.12f * (Dot((Vector3)fanBl.TransformDirection(new Vector3(0f, 0f, 1f)), fanAxis) > 0f ? 1f : -1f))), 0.10f, 0.24f);
        }
        catch (Exception e) { if (doseErrors++ < 3) Plugin.L.LogWarning($"Sanguine: blood on the fan: {e.Message}"); }
    }

    // a bit of him gone through the blades: into the duct as mince, sprayed back out
    private void FanShred(RagdollBody b, Rigidbody rb, HitZone z, Vector3 at, Vector3 t, float now)
    {
        // (149: cut off what it hangs on first, a joint a hit; if the game won't, three times, it goes all the same)
        if (z.Body != null && z.Body.Pointer == rb.Pointer)
        {
            fanSever.TryGetValue(rb.Pointer, out int cuts);
            IntPtr was = IntPtr.Zero;
            for (int k = 0; k < 3 && cuts < 6; k++)
            {
                var o = HangsOn(b, rb, out var oz);
                // (still on it after the cut: this is the stub by the joint, the rest of it came off as a piece. It goes now: once he has been cut
                // his skin stretched to it is taken out of the game's cut mesh, StripGone)
                if (o == null || o.Pointer == was) break;
                was = o.Pointer;
                string words = "";
                fanSever[rb.Pointer] = ++cuts;
                if (CutBetween(b, rb, z, o, oz, now, ref words)) { fanCutsSL++; TornCut(b, now); continue; }
                cuts++;
                fanSever[rb.Pointer] = cuts;
                break;
            }
            if (fanSever.Count > 300) fanSever.Clear();
        }
        fanShredSL++;
        BloodyFan(at, 1.5f);
        { float kgs = 1f; try { kgs = rb.mass; } catch { } Remains(at + fanAxis * 0.08f, Unit(t + fanAxis * 0.8f), 5.5f, 1.8f, kgs, RegionOf(z) == BodyRegion.Head, Trunkish(RegionOf(z)), b.Pointer, b.Id, now); }
        PutPieceAway(rb, fanHubT, new Vector3(0f, 0f, -0.5f), b);
        KillIfVital(b, z, rb);
        int id = 0; try { id = b.Id; } catch { }
        HeadBlood(at + fanAxis * 0.03f, Unit(t + fanAxis * 0.7f), 1.1f, 26, now);
        if (Settings.Gore(Settings.FleshChunks) <= 0f) return;
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f);
        int n = 5 + rng.Next(5);
        for (int i = 0; i < n; i++)
        {
            var v = (t * (2.5f + 5f * Rand()) + fanAxis * (1.5f + 2.5f * Rand()) + RandomDir() * 1f) * far;
            var bit = Throw(at + fanAxis * 0.05f + RandomDir() * 0.04f, v, 0.004f + 0.008f * Rand(), Rand() < 0.15f ? (byte)2 : (byte)0, b.Pointer, id, now);
            if (bit != null) bit.Quiet = true;
        }
    }

    // ======================================================================== molten metal
    private readonly Dictionary<IntPtr, (float At, int Tries)> molHeld = new();
    private int molWaitSL, molCutSL;

    // (149) his part `rb` cut off what it hangs on, `o`, at the joint between them, by the game's blade with cut ends of ours. A part put away while
    // something still hung on it drew his skin out to where it had gone
    private bool CutBetween(RagdollBody b, Rigidbody rb, HitZone z, Rigidbody o, HitZone oz, float now, ref string words)
    {
        try
        {
            Vector3 c = rb.worldCenterOfMass, oc = o.worldCenterOfMass;
            var at = c + (oc - c) * 0.45f;
            var j = z.Joint;
            if (j == null || j.WasCollected || j.connectedBody == null || j.connectedBody.Pointer != o.Pointer) j = oz.Joint;
            if (j != null && !j.WasCollected && j.connectedBody != null && (j.connectedBody.Pointer == o.Pointer || j.connectedBody.Pointer == rb.Pointer)) at = j.transform.TransformPoint(j.anchor);
            var n = Unit(oc - c);
            bool trunk = Trunkish(RegionOf(oz)) && Trunkish(RegionOf(z));
            float half = trunk ? 0.32f : 0.16f;
            var move = Unit(Cross(n, RandomDir()) + new Vector3(0.001f, 0f, 0f));
            int made = Chop(b, rb, at - n * 0.015f, n, move, half, true, false, ref words, half, true);
            if (made <= 0) made = Chop(b, o, at + n * 0.015f, n, move, half, true, false, ref words, half, true);
            if (made <= 0) made = Chop(b, rb, at, n, move, half, false, true, ref words, half, true);
            if (made <= 0) return false;
            ownChopAt = -9f;                                  // (a machine's: cut ends of ours)
            sawCutBody = b.Pointer; sawCutAt = now;
            return true;
        }
        catch (Exception e) { words += e.Message; return false; }
    }

    // what still hangs on this part of his (null: nothing)
    private static Rigidbody HangsOn(RagdollBody b, Rigidbody rb, out HitZone oz)
    {
        oz = null;
        try
        {
            var parts = b.Parts;
            for (int i = 0; i < parts.Count; i++)
            {
                var q = parts[i];
                var qb = q?.Body;
                var j = q?.Joint;
                if (qb == null || j == null || j.WasCollected) continue;
                var con = j.connectedBody;
                if (con == null) continue;
                var o = qb.Pointer == rb.Pointer ? con : con.Pointer == rb.Pointer ? qb : null;
                if (o == null || !o.detectCollisions) continue;
                oz = q;
                if (o.Pointer != qb.Pointer) for (int k = 0; k < parts.Count; k++) { var w = parts[k]; if (w?.Body != null && w.Body.Pointer == o.Pointer) { oz = w; break; } }
                return o;
            }
        }
        catch { }
        return null;
    }

    // (152) what of him still hangs on this part, by the game's joints: how many of them are in the melt themselves, and those outside it.
    // (A pair burnt through, or whose joint we let go of, is none.)
    private readonly HashSet<(IntPtr, IntPtr)> molPairs = new();
    private readonly Dictionary<IntPtr, float> goneAt = new();
    private readonly HashSet<IntPtr> molPulled = new();
    private readonly List<(Rigidbody Rb, HitZone Z)> molOut = new();
    private int molLetGoSL, molCalmedSL, molVatSL, molTurnsSL;
    private static (IntPtr, IntPtr) PairOf(Rigidbody a, Rigidbody b) => a.Pointer.ToInt64() < b.Pointer.ToInt64() ? (a.Pointer, b.Pointer) : (b.Pointer, a.Pointer);
    private int HangsInMelt(RagdollBody b, Rigidbody rb, Func<Vector3, bool> under)
    {
        molOut.Clear();
        int inside = 0;
        try
        {
            var parts = b.Parts;
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                One(z.Joint, z.Body, z);
                int k = 0;
                for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) One(q.Joint, q.Body, z);
            }
            void One(ConfigurableJoint j, Rigidbody own, HitZone z)
            {
                if (j == null || own == null || j.WasCollected) return;
                var con = j.connectedBody;
                if (con == null) return;
                var o = own.Pointer == rb.Pointer ? con : con.Pointer == rb.Pointer ? own : null;
                if (o == null || !o.detectCollisions || molPairs.Contains(PairOf(o, rb))) return;
                if (jointsLetGo.Contains(j.Pointer) && IsLetGo(j)) return;
                if (under(o.worldCenterOfMass)) { inside++; return; }
                var oz = z;
                if (o.Pointer != own.Pointer) for (int k = 0; k < parts.Count; k++) { var w = parts[k]; if (w?.Body != null && w.Body.Pointer == o.Pointer) { oz = w; break; } }
                molOut.Add((o, oz));
            }
        }
        catch { }
        return inside;
    }
    // where the two hang together
    private static Vector3 JointAt(HitZone z, Rigidbody rb, HitZone oz, Rigidbody o)
    {
        Vector3 c = rb.worldCenterOfMass, oc = o.worldCenterOfMass;
        var at = c + (oc - c) * 0.45f;
        try
        {
            var j = z.Joint;
            if (j == null || j.WasCollected || j.connectedBody == null || j.connectedBody.Pointer != o.Pointer) j = oz.Joint;
            if (j != null && !j.WasCollected && j.connectedBody != null && (j.connectedBody.Pointer == o.Pointer || j.connectedBody.Pointer == rb.Pointer)) at = j.transform.TransformPoint(j.anchor);
        }
        catch { }
        return at;
    }
    private static void FreeBetween(RagdollBody b, Rigidbody rb, Rigidbody o)
    {
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            One(z.Joint, z.Body);
            int k = 0;
            for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) One(q.Joint, q.Body);
        }
        void One(ConfigurableJoint j, Rigidbody own)
        {
            if (j == null || own == null || j.WasCollected) return;
            var con = j.connectedBody;
            if (con != null && (own.Pointer == rb.Pointer && con.Pointer == o.Pointer || own.Pointer == o.Pointer && con.Pointer == rb.Pointer)) FreeJoint(j);
        }
    }

    private void StepMolten(float dt, float now)
    {
        if (!molOk && vats.Count == 0) return;
        // blood landing on it: it hisses and goes up as steam
        foreach (var (p, ml) in fcMoltenBlood)
        {
            molBloodSL++;
            for (int i = 0; i < 2; i++) SteamPuff(p + new Vector3((Rand() - 0.5f) * 0.05f, 0.01f, (Rand() - 0.5f) * 0.05f), 0.03f + 0.04f * Rand());
            if (now >= molHissAt) { molHissAt = now + 0.35f; SizzleSound(p, Math.Clamp(0.3f + ml, 0.3f, 0.8f)); }
        }
        bool camOk = CameraPos(out Vector3 cam);
        // its own life: smoke off the pit, a spark now and then (only while near)
        if (camOk && molOk && (cam - (molMin + molMax) * 0.5f).magnitude < 28f)
        {
            molFxDue += dt * 3f;
            while (molFxDue >= 1f)
            {
                molFxDue -= 1f;
                var p = new Vector3(molMin.x + (molMax.x - molMin.x) * Rand(), molY + 0.02f, molMin.z + (molMax.z - molMin.z) * Rand());
                if (Rand() < 0.6f) FxBit(0, p, new Vector3(0f, 0.25f + 0.2f * Rand(), 0f), 3f + 3f * Rand(), 0.12f + 0.1f * Rand());
                else FxBit(1, p, new Vector3((Rand() - 0.5f) * 0.6f, 1.2f + 1.5f * Rand(), (Rand() - 0.5f) * 0.6f), 0.6f + 0.8f * Rand(), 0.004f, molY);
            }
        }
        // (its shell touches a part again once that is well out of it)
        if (vatThrough.Count > 0)
        {
            vatDone.Clear();
            foreach (var kv in vatThrough)
            {
                var (sh, of) = kv.Value;
                if (sh == null || sh.WasCollected || of.Col == null || of.Col.WasCollected) { vatDone.Add(kv.Key); continue; }
                Vector3 c = sh.bounds.center;
                if (new Vector3(c.x - of.C.x, 0f, c.z - of.C.z).magnitude < of.R + 0.45f && c.y < of.Top + 0.45f && c.y > of.Bot - 0.6f) continue;
                try { Physics.IgnoreCollision(sh, of.Col, false); } catch { }
                vatDone.Add(kv.Key);
            }
            foreach (var k in vatDone) vatThrough.Remove(k);
        }
        IntPtr own = OwnBody();
        molPulled.Clear();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var parts = b.Parts;
            if (parts == null) continue;
            // near one of them, any part of him that is still there (his chest alone may be gone already, or metres off)
            bool nearPit = false;
            Vat nearVat = null;
            for (int i = 0; i < parts.Count && !(nearPit && nearVat != null); i++)
            {
                var z = parts[i];
                Near(z?.Body);
                int k = 0;
                for (var q = z?.Piece; q != null && k < 16; q = q.Next, k++) Near(q.Body);
            }
            void Near(Rigidbody rb)
            {
                if (rb == null || !rb.detectCollisions) return;
                Vector3 c = rb.worldCenterOfMass;
                if (molOk && c.x > molMin.x - 0.3f && c.x < molMax.x + 0.3f && c.z > molMin.z - 0.3f && c.z < molMax.z + 0.3f && c.y < molY + 0.6f && c.y > molMin.y - 1f) nearPit = true;
                if (nearVat == null) foreach (var v in vats) if (new Vector3(c.x - v.C.x, 0f, c.z - v.C.z).magnitude < v.R + 0.1f && c.y < v.Top + 0.5f && c.y > v.Bot - 0.4f) { nearVat = v; break; }
            }
            if (!nearPit && nearVat == null) continue;
            bool inAny = false, inVat = false;
            bodyMelt.TryGetValue(b.Pointer, out float melt);
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                Melt(z, i, z.Body, z.Shape);
                int k = 0;
                for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) Melt(z, i, q.Body, q.Shape);
            }
            void Melt(HitZone z, int i, Rigidbody rb, Collider sh)
            {
                if (rb == null || sh == null || !rb.detectCollisions) return;
                var c = (Vector3)rb.worldCenterOfMass;
                bool pit = molOk && c.x > molMin.x && c.x < molMax.x && c.z > molMin.z && c.z < molMax.z && c.y < molY + 0.4f && c.y > molMin.y - 0.6f;
                Vat vat = null;
                if (!pit) foreach (var v0 in vats) if (new Vector3(c.x - v0.C.x, 0f, c.z - v0.C.z).magnitude < v0.R + 0.03f && c.y < v0.Top + 0.2f && c.y > v0.Bot - 0.3f) { vat = v0; break; }
                if (!pit && vat == null) { partInAt.Remove(rb.Pointer); return; }
                inAny = true;
                inVat |= vat != null;
                molPartsSL++;
                float surf = pit ? molY : vat.Top;
                bool first = !partInAt.TryGetValue(rb.Pointer, out float inAt);
                if (first) { partInAt[rb.Pointer] = inAt = now; IntoMelt(c, surf, (Vector3)rb.linearVelocity, now); }
                Burn(b, z, i, dt);
                if (now - inAt > 0.1f) Sear(b, z, rb, sh, now);
                var v = (Vector3)rb.linearVelocity;
                // (nothing in it flies about: parts held under, others pushed out by the walls)
                if (v.magnitude > 5f) { v = Unit(v) * 5f; rb.linearVelocity = v; molCalmedSL++; }
                // it floats a while, burning, then sinks into it slowly (in a tub sooner)
                if (pit) { if (melt > 0.3f && molCol != null && molIgnored.Add(sh.Pointer)) { try { Physics.IgnoreCollision(sh, molCol, true); } catch { } } }
                else
                {
                    molVatSL++;
                    // (its shell is a skin without a bottom: what got a limb through it was pushed out one way and held the other. In the melt nothing of it touches him)
                    if (vat.Col != null && (c.y < vat.Top + 0.1f || now - inAt > 2.5f) && !vatThrough.ContainsKey(sh.Pointer)) { vatThrough[sh.Pointer] = (sh, vat); try { Physics.IgnoreCollision(sh, vat.Col, true); } catch { } }
                    var off = new Vector3(vat.C.x - c.x, 0f, vat.C.z - c.z);
                    float d = off.magnitude;
                    if (d > vat.R * 0.35f) Drive(rb, off * (14f * (d - vat.R * 0.35f) / Math.Max(d, 0.01f)), dt);
                }
                if (c.y < surf + 0.06f)
                {
                    float want = pit ? -(0.03f + 0.07f * melt) : -(0.10f + 0.12f * melt);
                    Drive(rb, new Vector3(-v.x * 3f, 9.81f + (want - v.y) * 6f, -v.z * 3f), dt);
                }
                float deep = pit ? 0.12f : 0.10f;
                // (lying on it for a while without going under, held up by what of him lies on its edge (the ladle is narrower than he is long): it is
                // drawn down and burns through there too)
                bool under = c.y < surf - deep;
                if ((under ? pit || now - inAt > 0.6f : now - inAt > (pit ? 9f : 3.5f)) && !Waits(z, rb, c, surf, pit, vat, under) && under) { Gone(z, rb, c, pit ? molT : vat.T, surf, pit, vat); return; }
                // smoke and sparks off it while it burns
                if (Rand() < dt * 8f) FxBit(0, c + new Vector3(0f, 0.05f, 0f), new Vector3((Rand() - 0.5f) * 0.1f, 0.4f + 0.3f * Rand(), (Rand() - 0.5f) * 0.1f), 2.5f + 2f * Rand(), 0.08f + 0.08f * Rand());
                if (Rand() < dt * 6f) FxBit(1, c, new Vector3((Rand() - 0.5f) * 0.8f, 1f + 1.5f * Rand(), (Rand() - 0.5f) * 0.8f), 0.5f + 0.6f * Rand(), 0.004f);
            }
            // (149) what hangs on it is still outside the melt: taken away now, his skin was drawn out from there to where it had gone (owner: "if hes
            // burned in the lava, his skin stretches"; capture 20261222-143117: his chest and head still up by the furnace, everything else gone).
            // So it waits just under the surface and what is outside is drawn in after it; if that hangs on something, it burns through there after
            // a while (cut by the game's blade, cut ends of ours)
            // (152) and he goes from his ends inwards, hands and feet first, his trunk last, one at a time: his pelvis gone first, the game's joints set
            // chest and thighs where it had been put (owner: "makes Carl glitch out and teleport away")
            bool Waits(HitZone z, Rigidbody rb, Vector3 c, float surf, bool pit, Vat vat, bool under)
            {
                float line = under ? surf - 0.04f : surf + 0.2f;
                bool Under(Vector3 q) => q.y < line && (pit ? q.x > molMin.x && q.x < molMax.x && q.z > molMin.z && q.z < molMax.z : new Vector3(q.x - vat.C.x, 0f, q.z - vat.C.z).magnitude < vat.R + 0.03f);
                int inside = HangsInMelt(b, rb, Under);
                bool turn = !goneAt.TryGetValue(b.Pointer, out float last) || now - last > 0.14f || now < last;
                if (molOut.Count == 0 && inside <= 1) { if (turn) { molHeld.Remove(rb.Pointer); return false; } }
                var v = (Vector3)rb.linearVelocity;
                Drive(rb, new Vector3(-v.x * 3f, (surf - 0.14f - c.y) * 30f, -v.z * 3f), dt);      // (its weight is off it already: with that taken off twice it hung at the surface)
                if (molOut.Count == 0) { molTurnsSL++; return true; }
                var (o, oz) = molOut[0];
                if (!molHeld.TryGetValue(rb.Pointer, out var held)) molHeld[rb.Pointer] = held = (now, 0);
                molWaitSL++;
                if (molPulled.Add(o.Pointer))                // (once a frame, however many parts of his wait for it)
                {
                    Vector3 oc = o.worldCenterOfMass, ov = o.linearVelocity, mid = pit ? new Vector3(0.5f * (molMin.x + molMax.x), surf, 0.5f * (molMin.z + molMax.z)) : new Vector3(vat.C.x, surf, vat.C.z);
                    var to = new Vector3(mid.x - oc.x, 0f, mid.z - oc.z);
                    float tm = to.magnitude;
                    if (ov.magnitude < 2.5f) Drive(o, (tm > 0.05f ? to * (9f / tm) : default) + new Vector3(0f, oc.y < surf + 0.25f && tm > 0.6f ? 5f : -3f, 0f), dt);
                    o.WakeUp();
                }
                if (now - held.At < (pit ? 5f : 3f)) return true;
                string words = "";
                var at = JointAt(z, rb, oz, o);
                SearAt(b, oz, o, at, 0.20f, now);
                bool made = CutBetween(b, rb, z, o, oz, now, ref words);
                bool let = false;
                if (made) molCutSL++;
                else if (held.Tries >= 2) { let = true; FreeBetween(b, rb, o); molLetGoSL++; }
                if (made || let) { if (molPairs.Count > 400) molPairs.Clear(); molPairs.Add(PairOf(o, rb)); }
                // (the next thing he hangs on by: sooner; the game wouldn't cut: once more in a moment)
                molHeld[rb.Pointer] = (now - (pit ? 5f : 3f) + (made || let ? 1.4f : 0.8f), made || let ? 0 : held.Tries + 1);
                if (Settings.DebugLog.Value && fcLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {b.Id}'s {z.name} in the molten metal, his {oz.name} still outside it: {(made ? "burnt through between them" : let ? "the game wouldn't cut there: its joint let go" : "not parted by the game: once more")} ({words})");
                return true;
            }
            void Gone(HitZone z, Rigidbody rb, Vector3 c, Transform to, float surf, bool pit, Vat vat)
            {
                partInAt.Remove(rb.Pointer);
                molMeltedSL++;
                goneAt[b.Pointer] = now;
                if (pit && z.Region is BodyRegion.Chest or BodyRegion.Pelvis) EggMelt(new Vector3(c.x, surf, c.z), now);
                Vector3 there = new Vector3(pit ? c.x : vat.C.x, surf - 0.5f, pit ? c.z : vat.C.z);
                PutPieceAway(rb, to, to.InverseTransformPoint(there), b);
                // (the melt closes over it: a gout of sparks and a hiss)
                for (int s = 0; s < 6; s++) FxBit(1, new Vector3(c.x, surf + 0.02f, c.z), new Vector3((Rand() - 0.5f) * 1.2f, 1.5f + 2f * Rand(), (Rand() - 0.5f) * 1.2f), 0.6f + 0.6f * Rand(), 0.005f);
                if (now >= molHissAt) { molHissAt = now + 0.3f; SizzleSound(c, 0.7f); }
                try
                {
                    var r = z.Region;
                    if (z.Body != null && z.Body.Pointer == rb.Pointer && (r == BodyRegion.Chest || r == BodyRegion.Pelvis || r == BodyRegion.Head) && !b.Dead && molKilled.Add(b.Pointer)) { b.Kill(); molKilledSL++; }
                }
                catch { }
            }
            if (inAny)
            {
                melt = Math.Min(1f, melt + dt / (inVat ? 4f : 16f));
                bodyMelt[b.Pointer] = melt;
            }
        }
        if (partInAt.Count > 600) partInAt.Clear();
        if (bodyMelt.Count > 64) bodyMelt.Clear();
        if (molHeld.Count > 200) molHeld.Clear();
        if (goneAt.Count > 64) goneAt.Clear();
    }

    // going in: a splash of sparks off the melt, steam, a roar of flame
    private void IntoMelt(Vector3 c, float surf, Vector3 v, float now)
    {
        float hard = Math.Clamp(-v.y / 3f, 0.3f, 1.5f);
        int n = (int)(8 + 14 * hard);
        for (int i = 0; i < n; i++)
            FxBit(1, new Vector3(c.x, surf + 0.03f, c.z), new Vector3((Rand() - 0.5f) * 2.4f * hard, (1.5f + 2.5f * Rand()) * hard, (Rand() - 0.5f) * 2.4f * hard), 0.6f + 0.9f * Rand(), 0.005f + 0.003f * Rand(), surf - 0.5f);
        for (int i = 0; i < 4; i++) FxBit(0, new Vector3(c.x + (Rand() - 0.5f) * 0.3f, surf + 0.05f, c.z + (Rand() - 0.5f) * 0.3f), new Vector3(0f, 0.5f + 0.4f * Rand(), 0f), 3f + 3f * Rand(), 0.15f + 0.15f * Rand());
        if (now >= molHissAt) { molHissAt = now + 0.3f; SizzleSound(c, 0.9f); }
        HazSound(HazardSound.Whoosh, c, 0.6f, 20f, 0.8f + 0.2f * Rand());
    }

    // the game's own heat on the part (its burns, our burnt skin follows), and its fire
    private void Burn(RagdollBody b, HitZone z, int i, float dt)
    {
        if (fcHeatBroken) return;
        try
        {
            var inj = b.Injuries;
            if (inj == null) return;
            if (!fcNoneMade)
            {
                fcNoneMade = true;
                if (Il2CppClassPointerStore<Il2CppSystem.Nullable<UnityEngine.Vector3>>.NativeClassPtr != IntPtr.Zero) fcNone = new Il2CppSystem.Nullable<UnityEngine.Vector3>();
            }
            inj.Heat(z, 1.6f, dt, false, fcNone, fcNone);
            if (molLit.Add(z.Pointer)) { inj.Ignite(z, 14f, fcNone); molLitSL++; }
            if (molLit.Count > 600) molLit.Clear();
        }
        catch (Exception e) { fcHeatBroken = true; Plugin.L.LogWarning($"Sanguine: the steel works' molten metal can't burn (the game's Heat / Ignite): {e.Message}"); }
    }

    // heat for blood (FlowCore.FireBlood.cs): the pit and the pot
    private void FactoryHeats(Vector3 cam)
    {
        if (!FactoryLive) return;
        if (molOk)
        {
            var p = new Vector3((molMin.x + molMax.x) * 0.5f, molY, (molMin.z + molMax.z) * 0.5f);
            float r = Math.Max(molMax.x - molMin.x, molMax.z - molMin.z) * 0.5f + 0.4f;
            float d = (p - cam).magnitude - r;
            if (d < 40f) heats.Add(new HeatSrc { P = p, R = r, K = 1f, D = d, Of = new IntPtr(0x5A0F01) });
        }
        for (int i = 0; i < vats.Count; i++)
        {
            var v = vats[i];
            var p = new Vector3(v.C.x, v.Top - 0.3f, v.C.z);
            float d = (p - cam).magnitude - 1f;
            if (d < 40f) heats.Add(new HeatSrc { P = p, R = v.R + 0.2f, K = 1f, D = d, Of = new IntPtr(0x5A0F02 + i) });
        }
    }
    // ======================================================================== status line
    private string FactoryStatus()
    {
        if (!Settings.FactoryMachines.Value) return "steel works machines off";
        if (fcMap == IntPtr.Zero) return fcBroken ? "steel works machines broken (see the warning)" : "steel works machines: not on that map";
        string Run(Station s) => s == null ? "MISSING" : s.Running ? "on" : "off";
        string M(Mill m) => m == null || m.A == null ? "MISSING" : $"{(m.St?.Running == true ? "on" : "off")}, bites {m.BitesSL} ({(m.Rollers ? "crushed" : "torn")} {m.CrushSL}, cut {m.CutsSL}, taken in {m.EatenSL} ({m.KgSL:0.0} kg; whole {m.WholeSL}; in all {m.EatenAll}), heads {m.HeadsSL}{(m.Rollers ? "" : $", strips caught on it {m.CaughtSL}")}; bodies pulled in {m.PulledSL} frames{(m.CarriedSL > 0 ? $", carried over its outer side {m.CarriedSL}" : "")}, out of it {m.MinceSL} lumps, still to come {m.Queue:0})";
        int cycles = 0;
        try { if (fcPress != null && !fcPress.WasCollected) cycles = fcPress.Cycles1013 - pressCyclesAt0; } catch { }
        string s = $"steel works: {fcHow}; {fcBoard.Status()}; " +
                   $"line {Run(fcLine)} (belt moved {beltPartsSL} part-frames, pushed onto the press's bed {bedPushedSL}, blood on it {beltStainsSL} stains (dripped off its end {beltDripsSL}), press cycles in all {cycles}); " +
                   $"crusher {M(fcCrusher)}; shredder {M(fcShredder)}; " +
                   $"fan {Run(fcFanSt)} at {fanSpin * 100f:0}% (sucked in {fanSuckSL} body-frames, blade hits {fanHitsSL}: cut {fanCutsSL}, shredded {fanShredSL}, flung back out {fanFlungSL}, caught lying against its hub {fanCaughtSL}, wedged in it or gone through it {fanWedgedSL}, heads {fanHeadsSL}, knocked back {fanKnockSL}; blood on its blades {fanBlood * 100f:0}%, flung off them {fanCastSL}); " +
                   SearStatus() + "; " + $"molten metal: parts in it {molPartsSL} part-frames, set alight {molLitSL}, melted away {molMeltedSL}, held back while more of him was outside {molWaitSL}, burnt through between {molCutSL} (joints let go {molLetGoSL}), waiting their turn {molTurnsSL}, in the pot or ladle {molVatSL}, slowed down {molCalmedSL}, killed {molKilledSL}{(fcHeatBroken ? " (the game's heat NOT usable)" : "")}, blood hissing on it {molBloodSL}; deposits left out on the machines {fcDepositsLeftOut}";
        beltPartsSL = bedPushedSL = beltStainsSL = beltDripsSL = 0;
        foreach (var m in new[] { fcCrusher, fcShredder }) if (m != null) { m.BitesSL = m.CrushSL = m.CutsSL = m.EatenSL = m.HeadsSL = m.PulledSL = m.MinceSL = m.WholeSL = m.CaughtSL = m.CarriedSL = 0; m.KgSL = 0f; }
        fanSuckSL = fanHitsSL = fanCutsSL = fanShredSL = fanFlungSL = fanHeadsSL = fanCastSL = fanKnockSL = 0;
        s += "; " + RemainsStatus();
        fanCaughtSL = fanWedgedSL = molWaitSL = molCutSL = molLetGoSL = molTurnsSL = molVatSL = molCalmedSL = 0;
        molPartsSL = molMeltedSL = molKilledSL = molLitSL = molBloodSL = 0;
        fcDepositsLeftOut = 0;
        return s;
    }
}
