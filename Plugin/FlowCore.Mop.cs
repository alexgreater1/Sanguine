using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// The player's mop (0.6.1). A key (MopKey) takes it out and puts it away; it is drawn in view,
/// held from low on the right, and its head rests on the floor where the player looks (within
/// reach; looking up lifts it). Like a real mop:
///  - moving it over pools soaks them up (negative splats under its path, so the sim loses that
///    blood) and scrubs dried blood off (the splats are marked, and the sim pass thins the stain
///    under them: CarlFlowSim's SplatAmount, whole part >= 2500);
///  - once it is soaked (over ~55 % of MopCapacity) it smears blood around in streaks instead;
///  - lifted, a wet mop drips; swung fast, it flings drops off;
///  - MopWringKey wrings it out: it lifts and everything it holds pours out under it.
/// It also pushes the liquid it moves through, like anything else dragged through a pool. The
/// strands go red from their tips as it soaks up, and keep a stain after wringing.
/// Drawn as camera-facing ribbons (shader Hidden/CarlFlow/Mop), rebuilt every frame.
/// </summary>
internal sealed partial class FlowCore
{
    private const int MopStrands = 28, MopSegs = 4;
    private const float MopCapacity = 600f;                // ml it holds (0.6.1 test: 150 filled far too soon)
    private const float MopReach = 2.1f;                   // hand to clamp, m (1.15 only reached the floor crouching)
    private const float MopSigma = 0.11f;                  // the head's soaking footprint (Gaussian sigma, m)
    private const float MopLift = 0.09f;                   // the clamp above the floor

    // while the mop is out the player's weapon is hidden and takes no input (GameHooks.WeaponInputPrefix)
    internal static bool MopHoldsHands;
    internal static IntPtr MopPlayerPtr;                  // the player holding it (only their input is held off)
    internal static Vector3 MopClampAt;                   // the handle's bottom end, for the arms (MopHand)
    private static int mopHandsSet, mopHandsLogged;
    private readonly List<Renderer> mopHidWeapon = new();
    private readonly HashSet<IntPtr> mopHidKeys = new();
    private float mopStroke, mopStrokeT, mopHover;                   // scrubbing: how much (0..1), and its clock
    private Vector3 mopLastHand, mopHandVel;

    private Material mopMat;
    private GameObject mopGo;
    private Mesh mopMesh;
    private Il2CppStructArray<UnityEngine.Vector3> mopPos, mopNor;
    private Il2CppStructArray<UnityEngine.Vector4> mopTan;
    private Il2CppStructArray<UnityEngine.Vector2> mopUv, mopUv2;
    private Il2CppStructArray<Color> mopCol;
    private int mopQuad;
    private bool mopOut, mopBroken, mopShown, mopOnFloor, mopPlaced;
    private Vector3 mopHead, mopLastHead, mopVel;
    private float mopMl, mopShownMl, mopStain, mopWring, mopDripIn, mopTwist;
    private readonly Vector3[] mopTip = new Vector3[MopStrands];
    private readonly float[] mopAngle = new float[MopStrands], mopLen = new float[MopStrands], mopSpread = new float[MopStrands], mopRnd = new float[MopStrands];
    // what the mop took per coarse wetness block, since the wetness map was last read (so the same
    // blood isn't counted twice before the map catches up)
    private readonly Dictionary<int, float> mopTaken = new();
    private int mopTakenFrame, coverageAskedFrame;
    private float mopSoakedSinceLog, mopSmearedSinceLog, mopWrungSinceLog, mopDrippedSinceLog;
    private int mopScrubsSinceLog;

    private static KeyCode MopKeyOf(string name)
    {
        string n = (name ?? "").Trim();
        if (n.Length == 0 || n.Equals("Off", StringComparison.OrdinalIgnoreCase)) return KeyCode.None;
        if (n.Equals("Mouse4", StringComparison.OrdinalIgnoreCase)) return KeyCode.Mouse3;
        if (n.Equals("Mouse5", StringComparison.OrdinalIgnoreCase)) return KeyCode.Mouse4;
        if (n == "`" || n.Equals("Backtick", StringComparison.OrdinalIgnoreCase)) return KeyCode.BackQuote;
        return Enum.TryParse(n, true, out KeyCode k) ? k : KeyCode.None;
    }

    private static bool KeyPressed(KeyCode k)
    {
        if (k == KeyCode.None) return false;
        if (LabControls.Typing975 || LabControls.Capturing) return false;
        return VrKeyPressed(k) || LabControls.KeyDown(k);
    }

    private static bool KeyIsHeld(KeyCode k)
    {
        if (k == KeyCode.None) return false;
        if (LabControls.Typing975 || LabControls.Capturing) return false;
        return VrKeyHeld(k) || LabControls.KeyHeld(k);
    }

    // the weapon out of sight while the mop is out (its renderers, as the game lists them)
    private void MopWeaponHidden(bool hide)
    {
        if (hide && player != null)
        {
            var rs = player.weaponRenderers;
            if (rs == null) return;
            IntPtr arms = FpArmsPtr();
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null || r.forceRenderingOff || r.Pointer == arms) continue;      // the arms hold the mop     // hidden already (by the game, or by us)
                r.forceRenderingOff = true;
                if (mopHidKeys.Add(r.Pointer)) mopHidWeapon.Add(r);
            }
        }
        else if (mopHidWeapon.Count > 0)
        {
            foreach (var r in mopHidWeapon)
                try { if (r != null && !r.WasCollected) r.forceRenderingOff = false; } catch { /* gone with the level */ }
            mopHidWeapon.Clear();
            mopHidKeys.Clear();
        }
        MopCullPlayer(hide);
    }

    // The renderers alone weren't enough (owner's test: weapon and body still drawn, though the log
    // showed 10 weapon parts switched off). CARL Silly Cat (player model swap) switches its cat model,
    // first-person body, glasses and weapon arms (and the stock weapon hands) on and off itself before
    // every camera draws, undoing forceRenderingOff; it sets their layers only when it builds them. So
    // while the mop is out every renderer of the player, its weapon and Silly Cat's models is moved to a
    // layer nothing else is drawn on, which every camera stops drawing; layers and cameras are put back
    // when the mop is put away. GameObjects with a collider keep their layer (it decides what they hit).
    private int mopHideLayer = -1;
    private float mopScanAt, mopCamsAt;
    private readonly List<GameObject> mopMovedGo = new();
    private readonly List<int> mopMovedLayer = new();
    private readonly HashSet<IntPtr> mopMovedKeys = new();
    private readonly Dictionary<IntPtr, bool> mopRendSeen = new();   // renderer -> ours? (looked at once)
    private HashSet<IntPtr> mopColliderGos;
    private readonly List<Camera> mopCams = new();
    private readonly HashSet<IntPtr> mopCamTook = new();
    private int mopMovedPlayer, mopMovedWeapon, mopMovedCat, mopKeptCollider, mopLoggedMoved = -1;
    private int mopCatLayer = -1;

    private void MopCullPlayer(bool hide)
    {
        if (!hide) { MopRestoreLayers(); return; }
        float now = Time.unscaledTime;
        if (now >= mopScanAt) { mopScanAt = now + 1.5f; MopMoveRenderers(); }
        if (mopHideLayer < 0) return;
        if (now >= mopCamsAt || mopCams.Count == 0)
        {
            mopCamsAt = now + 2f;
            mopCams.Clear();
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Camera>());
            if (all != null)
                for (int i = 0; i < all.Length; i++)
                    if (all[i] != null) mopCams.Add(new Camera(all[i].Pointer));
        }
        int bit = 1 << mopHideLayer;
        foreach (var c in mopCams)
        {
            if (c == null || c.WasCollected || !c.enabled) continue;
            int m = c.cullingMask;
            if ((m & bit) == 0) continue;
            c.cullingMask = m & ~bit;
            mopCamTook.Add(c.Pointer);
        }
    }

    private void MopRestoreLayers()
    {
        if (mopMovedGo.Count == 0 && mopCamTook.Count == 0) return;
        for (int i = 0; i < mopMovedGo.Count; i++)
            try
            {
                var go = mopMovedGo[i];
                if (go != null && !go.WasCollected && go.layer == mopHideLayer) go.layer = mopMovedLayer[i];
            }
            catch { /* gone with the level */ }
        if (mopHideLayer >= 0)
            foreach (var c in mopCams)
                try { if (c != null && !c.WasCollected && mopCamTook.Contains(c.Pointer)) c.cullingMask |= 1 << mopHideLayer; } catch { }
        mopMovedGo.Clear(); mopMovedLayer.Clear(); mopMovedKeys.Clear(); mopCamTook.Clear(); mopRendSeen.Clear();
        mopColliderGos = null;
        mopHideLayer = -1; mopCatLayer = -1;
        mopMovedPlayer = mopMovedWeapon = mopMovedCat = mopKeptCollider = 0;
        mopLoggedMoved = -1;
    }

    private IntPtr FpArmsPtr()
    {
        try { var s = player != null ? player.FirstPersonSkin : null; return s != null ? s.Pointer : IntPtr.Zero; }
        catch { return IntPtr.Zero; }
    }

    private static bool IsSillyCat(Transform t)
    {
        for (int up = 0; up < 2 && t != null; up++, t = t.parent)
        {
            string n = t.name;
            if (n != null && n.StartsWith("Silly Cat", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // finds the player's / weapon's / Silly Cat's renderers not moved yet and moves them (each renderer is
    // classified once; Silly Cat may build its models again, so this runs every 1.5 s while the mop is out)
    private void MopMoveRenderers()
    {
        if (player == null) return;
        Transform me = null, weapon = null, body = null;
        try { me = player.transform; } catch { }
        try { weapon = player.Weapon; } catch { }
        try { var mb = player.mine; if (mb != null) body = mb.transform; } catch { }
        var wr = new HashSet<IntPtr>();
        try
        {
            var rs = player.weaponRenderers;
            if (rs != null) for (int i = 0; i < rs.Length; i++) if (rs[i] != null) wr.Add(rs[i].Pointer);
        }
        catch { }
        IntPtr mopPtr = mopGo != null ? mopGo.Pointer : IntPtr.Zero;
        wr.Remove(FpArmsPtr());                                  // the game's first-person arms stay: they hold the mop
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Renderer>());
        if (all == null) return;
        bool pickLayer = mopHideLayer < 0;
        int[] othersOn = pickLayer ? new int[32] : null;
        var found = new List<(Renderer r, int kind)>();          // 0 player, 1 weapon, 2 Silly Cat
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            IntPtr rp = all[i].Pointer;
            bool known = mopRendSeen.TryGetValue(rp, out bool ours);
            if (known && !ours && !pickLayer) continue;
            var r = new Renderer(rp);
            var go = r.gameObject;
            if (go == null) continue;
            int kind = -1;
            if (!known || ours)
            {
                var tr = r.transform;
                if (go.Pointer == mopPtr) kind = -1;
                // only the weapon goes: the owner wants the arms and body (Silly Cat's cat too) to stay in view
                else if (rp == FpArmsPtr()) kind = -1;
                else if ((wr.Contains(rp) || (weapon != null && tr.IsChildOf(weapon))) && !IsSillyCat(tr)) kind = 1;
                mopRendSeen[rp] = kind >= 0;
            }
            if (kind >= 0) { if (!mopMovedKeys.Contains(go.Pointer)) found.Add((r, kind)); }
            else if (pickLayer && go.activeInHierarchy) othersOn[go.layer]++;
        }
        if (pickLayer)
        {
            // the highest layer nothing else is drawn on, unnamed ones first
            for (int pass = 0; pass < 2 && mopHideLayer < 0; pass++)
                for (int l = 31; l >= 8; l--)
                    if (othersOn[l] == 0 && (pass == 1 || string.IsNullOrEmpty(LayerMask.LayerToName(l)))) { mopHideLayer = l; break; }
            if (mopHideLayer < 0)
            {
                if (Settings.DebugLog.Value) Plugin.L.LogInfo("Sanguine: mop found no free layer to hide the player on");
                mopScanAt = float.MaxValue;
                return;
            }
        }
        if (found.Count == 0) return;
        if (mopColliderGos == null)
        {
            mopColliderGos = new HashSet<IntPtr>();
            var cols = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Collider>());
            if (cols != null)
                for (int i = 0; i < cols.Length; i++)
                    if (cols[i] != null)
                        try { var g = new Collider(cols[i].Pointer).gameObject; if (g != null) mopColliderGos.Add(g.Pointer); } catch { }
        }
        foreach (var (r, kind) in found)
        {
            var go = r.gameObject;
            IntPtr gp = go.Pointer;
            if (!mopMovedKeys.Add(gp)) continue;
            if (mopColliderGos.Contains(gp)) { mopKeptCollider++; continue; }
            int was = go.layer;
            if (was == mopHideLayer)                                   // built by Silly Cat from a model we had moved
                was = mopCatLayer >= 0 ? mopCatLayer : Math.Max(0, BloodDroplets.PlayerLayer);
            else if (kind == 2 && mopCatLayer < 0) mopCatLayer = was;
            mopMovedGo.Add(go);
            mopMovedLayer.Add(was);
            go.layer = mopHideLayer;
            if (kind == 0) mopMovedPlayer++; else if (kind == 1) mopMovedWeapon++; else mopMovedCat++;
        }
        int moved = mopMovedPlayer + mopMovedWeapon + mopMovedCat;
        if (Settings.DebugLog.Value && moved != mopLoggedMoved)
        {
            mopLoggedMoved = moved;
            Plugin.L.LogInfo($"Sanguine: mop hides the player on layer {mopHideLayer} ('{LayerMask.LayerToName(mopHideLayer)}'): " +
                             $"player {mopMovedPlayer}, weapon {mopMovedWeapon}, Silly Cat {mopMovedCat} renderers moved, " +
                             $"{mopKeptCollider} kept (they have a collider)");
        }
    }

    private void UpdateMop(float dt, float now)
    {
        if (mopBroken || mopMat == null) return;
        try
        {
            if (player == null || player.WasCollected) { if (now >= playerLookAt) FindPlayer(now); }
            var session = player != null ? player.Session : null;
            bool paused = session != null && (session.InMenu || session.Paused);
            if (!paused)
            {
                if (KeyPressed(MopKeyOf(Settings.MopKey.Value)))
                {
                    mopOut = !mopOut;
                    mopPlaced = false;
                    if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: mop {(mopOut ? "taken out" : "put away")}");
                }
                if (mopOut && KeyPressed(MopKeyOf(Settings.MopWringKey.Value)) && mopMl > 0.5f) mopWring = 1.4f;
            }
            MopHoldsHands = mopOut && player != null;
            MopPlayerPtr = player != null ? player.Pointer : IntPtr.Zero;
            MopWeaponHidden(MopHoldsHands);
            if (!mopOut || player == null || viewCam == null || !CameraPos(out Vector3 cam)) { HideMop(); return; }
            var ct = viewCam.transform;
            Vector3 fwd = ct.forward, right = ct.right, up = Vector3.up;

            // ---- where the head goes
            var hand = cam + right * 0.22f - ct.up * 0.30f + fwd * 0.30f;
            bool floor = MopTarget(cam, fwd, hand, out Vector3 target);

            // scrubbing (left mouse held, on a floor): pushed and pulled back and forth and swept side
            // to side round where you look, like mopping
            bool scrubbing = floor && !paused && mopWring <= 0f && KeyIsHeld(KeyCode.Mouse0);
            mopStroke = Math.Clamp(mopStroke + (scrubbing ? 5f : -4f) * dt, 0f, 1f);
            if (mopStroke > 0f && floor)
            {
                mopStrokeT += dt;
                var fh = new Vector3(fwd.x, 0f, fwd.z);
                float lh = fh.magnitude;
                fh = lh > 1e-3f ? fh / lh : Vector3.forward;
                var side = new Vector3(fh.z, 0f, -fh.x);
                float push = 0.34f * MathF.Sin(mopStrokeT * MathF.PI * 2f * 1.4f);
                float sweep = 0.26f * MathF.Sin(mopStrokeT * MathF.PI * 2f * 0.7f + 0.6f);
                // near the end of its reach the strokes centre a little closer, so the push forward
                // fits too (0.6.1 test: at full reach only the side to side sweep showed)
                var centre = target;
                if ((target + up * MopLift - hand).magnitude > MopReach - 0.4f) centre -= fh * 0.36f * mopStroke;
                var off = (fh * push + side * sweep) * mopStroke;
                for (int tries = 0; tries < 3; tries++, off *= 0.5f)
                {
                    var at = centre + off;
                    if (Physics.Raycast(at + up * 0.3f, Vector3.down, out RaycastHit sh, 0.8f, bakeMask, QueryTriggerInteraction.Ignore)
                        && sh.normal.y > 0.55f && (sh.point + up * MopLift - hand).magnitude <= MopReach + 0.25f)
                    {
                        target = sh.point;
                        break;
                    }
                }
            }
            // lifted: while wringing; right mouse held; and for a moment after wringing, so it doesn't
            // soak straight back up what it just wrung out
            bool lift = !paused && KeyIsHeld(KeyCode.Mouse1);
            if (mopHover > 0f) mopHover -= dt;
            if (mopWring > 0f) { target += up * 0.35f; floor = false; }
            else if (lift || mopHover > 0f)
            {
                if (floor) target += up * (lift ? 0.4f : 0.25f);
                floor = false;
            }
            if (!mopPlaced) { MopClampAt = target + up * MopLift; mopHead = target; mopLastHead = target; mopLastHand = hand; mopPlaced = true; ResetStrands(target, floor); }
            if (dt > 1e-5f)
            {
                mopLastHead = mopHead;
                mopHead += (target - mopHead) * (1f - MathF.Exp(-dt * 16f));
                mopVel = (mopHead - mopLastHead) / dt;
                mopHandVel = (hand - mopLastHand) / dt;
                mopLastHand = hand;
            }
            mopOnFloor = floor && MathF.Abs(mopHead.y - target.y) < 0.04f;

            if (dt > 1e-5f && !paused)
            {
                if (mopOnFloor) MopOnFloor(dt);
                MopDrips(dt);
                if (mopWring > 0f) MopWringOut(dt);
            }
            mopShownMl += (mopMl - mopShownMl) * Math.Clamp(dt * 6f, 0f, 1f);
            DrawMop(cam, hand, dt);
            MopClampAt = mopHead + up * MopLift;
        }
        catch (Exception e)
        {
            mopBroken = true;
            MopHoldsHands = false;
            try { MopWeaponHidden(false); } catch { /* nothing more to do */ }
            Plugin.L.LogWarning($"Sanguine: the mop is off in this game build: {e.Message}");
            HideMop();
        }
    }

    // Where the head goes: the floor where the player looks, within reach; looking ahead, the
    // floor as far out as it reaches; looking up, held up in the air in front. True = on a floor.
    private bool MopTarget(Vector3 cam, Vector3 fwd, Vector3 hand, out Vector3 target)
    {
        var up = Vector3.up;
        if (Physics.Raycast(cam, fwd, out RaycastHit hit, 3f, bakeMask, QueryTriggerInteraction.Ignore)
            && hit.normal.y > 0.55f && (hit.point + up * MopLift - hand).magnitude <= MopReach)
        {
            target = hit.point;
            return true;
        }
        if (fwd.y < 0.2f)
        {
            var fh = new Vector3(fwd.x, 0f, fwd.z);
            float lh = fh.magnitude;
            if (lh > 1e-3f)
            {
                fh /= lh;
                for (float d = 1.9f; d >= 0.3f; d -= 0.1f)
                {
                    var o = new Vector3(cam.x + fh.x * d, cam.y, cam.z + fh.z * d);
                    if (!Physics.Raycast(o, Vector3.down, out RaycastHit h2, 2.2f, bakeMask, QueryTriggerInteraction.Ignore)) continue;
                    if (h2.normal.y < 0.55f || (h2.point + up * MopLift - hand).magnitude > MopReach) continue;
                    target = h2.point;
                    return true;
                }
            }
        }
        target = hand + fwd * 1.0f - up * 0.45f;                   // held up
        return false;
    }

    private void ResetStrands(Vector3 head, bool floor)
    {
        for (int i = 0; i < MopStrands; i++)
        {
            mopAngle[i] = i * MathF.PI * 2f / MopStrands + ((float)rng.NextDouble() - 0.5f) * 0.25f;
            mopLen[i] = 0.26f + (float)rng.NextDouble() * 0.08f;
            mopSpread[i] = 0.13f + (float)rng.NextDouble() * 0.11f;
            mopRnd[i] = (float)rng.NextDouble();
            mopTip[i] = head + (floor ? Vector3.zero : Vector3.down * 0.25f);
        }
    }

    // ---- what it does to the blood

    private void MopOnFloor(float dt)
    {
        Vector3 a = mopLastHead, b = mopHead;
        float mx = b.x - a.x, mz = b.z - a.z;
        float moved = MathF.Sqrt(mx * mx + mz * mz);
        float speed = moved / dt;
        if (moved > 0.5f) { a = b; moved = 0f; speed = 0f; }          // jumped (teleport, new level)
        float vs = Math.Max(0.05f, Settings.VolumeScale.Value);
        float soaked = mopMl / MopCapacity;

        // how much liquid is under it (the coarse wetness map, less what the mop already took there)
        var t = FindTile(b);
        float wet = 0f;
        int block = -1;
        if (t != null && t.Ready && !t.IsWall)
        {
            wet = WetAt(t, b);
            block = CoverBlockOf(t, b);
        }
        if (mopTakenFrame < coverageAskedFrame) { mopTaken.Clear(); mopTakenFrame = coverageAskedFrame; }
        float taken = block >= 0 && mopTaken.TryGetValue(block, out float tk) ? tk : 0f;
        float blockMl = wet / vs * 0.5f * 9f * (S / CoverBlocks) * (S / CoverBlocks) * 1e6f;   // the 3 x 3 blocks round it
        float avail = Math.Max(0f, blockMl - taken);

        // soak up: up to the depth there, faster when moving, less as it fills
        float area = 2f * MathF.PI * MopSigma * MopSigma + moved * 2.5066f * MopSigma;
        float rate = (40f + 220f * Math.Min(speed, 2.5f)) * dt;        // ml this frame at most
        float gain = Math.Min(Math.Min(rate, avail), (MopCapacity - mopMl)) * Math.Clamp(1.15f - soaked, 0f, 1f);
        gain = Math.Max(0f, gain);
        float amp = 0f;
        if (wet > 2e-6f && soaked < 0.98f)
        {
            float want = gain * 1e-6f * vs / area;
            amp = -Math.Min(wet * 1.2f, Math.Max(want, wet * 0.35f * (1f - soaked)));
        }
        // scrub dried blood: harder when moving, worse with a dirty mop
        float scrub = Math.Clamp(dt * (0.8f + 4.5f * Math.Min(speed, 1.5f)), 0f, 0.5f) * (1f - 0.8f * soaked);
        if (amp < 0f || moved > 0.002f) MopSplat(a, b, amp, scrub);
        // footprints and paw prints are drawn apart from the fluid: wiped here
        PushGuts(b, 0.18f, mopVel * 0.6f, 0f);                  // organs lying about, and
        PushChunks(b, 0.2f, mopVel * 0.7f, Time.time);         // bits of flesh are swept along
        float printMl = MopWipePrints(a, b, dt, speed, MopSigma * 1.6f + 0.1f);
        if (printMl > 0f) { mopMl = Math.Min(MopCapacity, mopMl + printMl); mopStain = Math.Min(1f, mopStain + printMl / 2000f); }
        if (gain > 0f)
        {
            mopMl += gain;
            mopStain = Math.Min(1f, mopStain + gain / 2000f);
            mopSoakedSinceLog += gain;
            if (block >= 0) mopTaken[block] = taken + gain;
        }

        // soaked: smears it about in streaks instead
        if (soaked > 0.55f && moved > 0.002f && mopMl > 0.5f)
        {
            float k = Math.Clamp((soaked - 0.55f) / 0.45f, 0f, 1f);
            float give = mopMl * (1f - MathF.Exp(-moved / 0.5f)) * k * Math.Max(0.2f, Settings.Blood(Settings.SmearCarry));
            give = Math.Min(give, mopMl);
            float dxn = mx / Math.Max(moved, 1e-5f), dzn = mz / Math.Max(moved, 1e-5f);
            for (int j = 0; j < 3; j++)
            {
                float off = (j - 1) * 0.07f + (mopRnd[j] - 0.5f) * 0.03f;
                var o = new Vector3(-dzn * off, 0f, dxn * off);
                SmearLine(a + o, b + o, give / 3f, 0.016f);
            }
            mopMl -= give;
            mopSmearedSinceLog += give;
        }

        // it pushes the liquid it moves through too (first in the list: never dropped)
        float push = Math.Max(0f, Settings.DragPush.Value);
        if (push > 0f && speed > 0.04f)
            pushers.Insert(0, new Pusher
            {
                X = b.x, Z = b.z, Radius = 0.17f, Strength = push * 0.7f, Vx = mopVel.x, Vz = mopVel.z,
                FloorY = b.y, Press = 0f, Speed = speed, PX = a.x, PZ = a.z
            });
    }

    private int CoverBlockOf(Tile t, Vector3 p)
    {
        int size = T * CoverBlocks;
        int bx = Math.Clamp((int)MathF.Floor((p.x - t.X0) / S * CoverBlocks), 0, CoverBlocks - 1);
        int bz = Math.Clamp((int)MathF.Floor((p.z - t.Z0) / S * CoverBlocks), 0, CoverBlocks - 1);
        int tx = t.Index % T, tz = t.Index / T;
        return (tz * CoverBlocks + bz) * size + tx * CoverBlocks + bx;
    }

    // A negative splat along the head's path on every floor tile under it, marked as the mop's
    // (it scrubs the stain there too).
    private void MopSplat(Vector3 a, Vector3 b, float amp, float scrub)
    {
        float reach = 3f * MopSigma;
        int x0 = Cell(Math.Min(a.x, b.x) - reach), x1 = Cell(Math.Max(a.x, b.x) + reach);
        int z0 = Cell(Math.Min(a.z, b.z) - reach), z1 = Cell(Math.Max(a.z, b.z) + reach);
        float packed = 2500f + Math.Clamp(scrub, 0f, 0.999f);
        for (int ix = x0; ix <= x1; ix++)
            for (int iz = z0; iz <= z1; iz++)
            {
                var t = FindNear(ix, iz, b.y, 0.4f, CarrierAt(b));
                if (t == null || !t.Ready || t.IsWall) continue;
                int tx = t.Index % T, tz = t.Index / T;
                splatA.Add(new Vector4(tx * R + t.LocalU(a) / cell, tz * R + t.LocalV(a) / cell, MopSigma / cell, amp));
                splatB.Add(new Vector4(t.Index, packed, tx * R + t.LocalU(b) / cell, tz * R + t.LocalV(b) / cell));
                mopScrubsSinceLog++;
            }
    }

    // A wet mop drips when lifted (only once it is fairly soaked), and flings drops when swung
    // hard: measured against the hands, so walking or turning with it doesn't count, and never
    // while it is down on the floor (0.6.1 test: moving about with it made too much mess).
    private void MopDrips(float dt)
    {
        if (mopMl <= 0.3f || !Droplets.Available) return;
        float soaked = mopMl / MopCapacity;
        if (!mopOnFloor && mopWring <= 0f && soaked > 0.3f)
        {
            mopDripIn -= dt;
            if (mopDripIn <= 0f)
            {
                mopDripIn = Lerp(1.4f, 0.15f, (soaked - 0.3f) / 0.7f) * (0.6f + 0.8f * (float)rng.NextDouble());
                float vol = Math.Min(mopMl, 0.15f + 0.6f * soaked);
                var at = mopTip[rng.Next(MopStrands)] + Vector3.down * 0.005f;
                if (Droplets.Launch(at, mopVel * 0.3f + Vector3.down * 0.1f, DropDiameter(vol), BloodDroplets.Kind.Drip, vol))
                {
                    mopMl -= vol;
                    mopDrippedSinceLog += vol;
                }
            }
        }
        float sp = (mopVel - mopHandVel).magnitude;
        if (!mopOnFloor && sp > 3.5f && soaked > 0.15f)
        {
            int n = Math.Clamp((int)((sp - 3.5f) * 1.2f * soaked + (float)rng.NextDouble() * 0.6f), 0, 3);
            for (int i = 0; i < n && mopMl > 0.2f; i++)
            {
                float vol = Math.Min(mopMl, 0.12f + 0.35f * (float)rng.NextDouble());
                var jitter = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() * 0.5f, (float)rng.NextDouble() - 0.5f) * 0.8f;
                if (!Droplets.Launch(mopTip[rng.Next(MopStrands)], mopVel * 0.85f + jitter, DropDiameter(vol), BloodDroplets.Kind.Spray, vol)) break;
                mopMl -= vol;
                mopDrippedSinceLog += vol;
            }
        }
    }

    // wringing: lifted, twisted, and what it holds pours out under it over a second and a bit
    private void MopWringOut(float dt)
    {
        float pour = Math.Min(mopMl, Math.Max(mopMl / Math.Max(mopWring, dt), 12f) * dt);
        mopWring -= dt;
        mopTwist += dt * 9f;
        if (pour <= 0f) { mopWring = 0f; mopHover = 1.5f; return; }
        bool any = false;
        if (Droplets.Available)
        {
            int n = Math.Clamp((int)MathF.Ceiling(pour / 1.2f), 1, 6);
            for (int i = 0; i < n; i++)
            {
                float vol = pour / n;
                var at = mopHead + new Vector3(((float)rng.NextDouble() - 0.5f) * 0.08f, -0.08f, ((float)rng.NextDouble() - 0.5f) * 0.08f);
                any |= Droplets.Launch(at, new Vector3(0f, -0.4f, 0f), DropDiameter(vol), BloodDroplets.Kind.Spurt, vol);
            }
        }
        if (!any && Physics.Raycast(mopHead, Vector3.down, out RaycastHit hit, 2.5f, bakeMask, QueryTriggerInteraction.Ignore))
            Route(hit.point, pour);
        mopMl -= pour;
        mopWrungSinceLog += pour;
        if (mopMl <= 0.05f) { mopMl = 0f; mopWring = 0f; }
        if (mopWring <= 0f) mopHover = 1.5f;                            // held up a moment after
    }

    private static float DropDiameter(float ml) => MathF.Pow(6f * ml * 1e-6f / MathF.PI, 1f / 3f);
    private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);

    // ---- drawing

    private void DrawMop(Vector3 cam, Vector3 hand, float dt)
    {
        EnsureMopMesh();
        var up = Vector3.up;
        var clamp = mopHead + up * MopLift;
        var axis = hand - clamp;
        float al = axis.magnitude;
        axis = al > 1e-4f ? axis / al : up;
        var top = clamp + axis * Math.Max(1.5f, al + 0.2f);           // the handle runs on past the hand

        mopQuad = 0;
        var metal = new Color(0.62f, 0.64f, 0.68f, 0f);
        var plastic = new Color(0.12f, 0.28f, 0.62f, 0f);
        var cotton = new Color(0.86f, 0.83f, 0.75f, 1f);
        Ribbon(cam, clamp + axis * 0.08f, top, 0.03f, 0.03f, metal, 0f, 0f, 0.55f, 0f);
        Ribbon(cam, clamp - axis * 0.02f, clamp + axis * 0.09f, 0.11f, 0.07f, plastic, 0f, 0f, 0.35f, 0f);

        // the strands: roots round the bottom of the clamp, tips lagging behind on the floor (or
        // hanging, swinging, when lifted); never further from their root than their length
        float k = dt > 0f ? 1f - MathF.Exp(-dt * 9f) : 1f;
        var root0 = clamp - axis * 0.016f;
        for (int i = 0; i < MopStrands; i++)
        {
            float ang = mopAngle[i] + mopTwist;
            var dir = new Vector3(MathF.Cos(ang), 0f, MathF.Sin(ang));
            var root = root0 + dir * 0.038f;
            Vector3 want = mopOnFloor
                ? new Vector3(mopHead.x + dir.x * mopSpread[i], mopHead.y + 0.004f, mopHead.z + dir.z * mopSpread[i])
                : root + dir * 0.05f + Vector3.down * mopLen[i] * 0.95f;
            var tip = mopTip[i] + (want - mopTip[i]) * k;
            var d = tip - root;
            float l = d.magnitude;
            if (l > mopLen[i]) tip = root + d * (mopLen[i] / l);
            if (mopOnFloor && tip.y < mopHead.y + 0.003f) tip.y = mopHead.y + 0.003f;
            mopTip[i] = tip;

            // a curve from the root, bending down onto the floor
            var ctrl = root + (tip - root) * 0.3f;
            ctrl.y = tip.y + (root.y - tip.y) * (mopOnFloor ? 0.25f : 0.6f);
            var prev = root;
            for (int s = 1; s <= MopSegs; s++)
            {
                float u = s / (float)MopSegs, iu = 1f - u;
                var p = root * (iu * iu) + ctrl * (2f * iu * u) + tip * (u * u);
                Ribbon(cam, prev, p, Lerp(0.016f, 0.0125f, (s - 1) / (float)MopSegs), Lerp(0.016f, 0.0125f, u), cotton,
                       (s - 1) / (float)MopSegs, u, 0.05f, mopRnd[i]);
                prev = p;
            }
        }

        mopMesh.vertices = mopPos;
        mopMesh.normals = mopNor;
        mopMesh.tangents = mopTan;
        mopMesh.uv = mopUv;
        mopMesh.uv2 = mopUv2;
        mopMesh.colors = mopCol;
        var mid = (top + mopHead) * 0.5f;
        mopMesh.bounds = new Bounds(mid, new Vector3(Math.Abs(top.x - mopHead.x) + 0.6f, Math.Abs(top.y - mopHead.y) + 0.6f, Math.Abs(top.z - mopHead.z) + 0.6f));
        mopMat.SetFloat(Id("_MopBlood"), Math.Clamp(mopShownMl / MopCapacity, 0f, 1f));
        mopMat.SetFloat(Id("_MopStain"), mopStain);
        if (!mopShown) { mopGo.SetActive(true); mopShown = true; }
    }

    // one camera-facing quad from p0 to p1 (w0 / w1 wide at each end)
    private void Ribbon(Vector3 cam, Vector3 p0, Vector3 p1, float w0, float w1, Color col, float v0, float v1, float gloss, float rnd)
    {
        int q = mopQuad;
        if ((q + 1) * 4 > mopPos.Length) return;
        var along = p1 - p0;
        var mid = (p0 + p1) * 0.5f;
        var toCam = cam - mid;
        float lc = toCam.magnitude;
        toCam = lc > 1e-4f ? toCam / lc : Vector3.up;
        var side = Vector3.Cross(toCam, along);
        float ls = side.magnitude;
        side = ls > 1e-6f ? side / ls : Vector3.right;
        int o = q * 4;
        MopVertex(o,     p0 - side * (w0 * 0.5f), toCam, side, -1f, v0, col, gloss, rnd);
        MopVertex(o + 1, p0 + side * (w0 * 0.5f), toCam, side,  1f, v0, col, gloss, rnd);
        MopVertex(o + 2, p1 + side * (w1 * 0.5f), toCam, side,  1f, v1, col, gloss, rnd);
        MopVertex(o + 3, p1 - side * (w1 * 0.5f), toCam, side, -1f, v1, col, gloss, rnd);
        mopQuad = q + 1;
    }

    private void MopVertex(int i, Vector3 p, Vector3 n, Vector3 side, float u, float v, Color col, float gloss, float rnd)
    {
        mopPos[i] = p;
        mopNor[i] = n;
        mopTan[i] = new Vector4(side.x, side.y, side.z, 1f);
        mopUv[i] = new Vector2(u, v);
        mopUv2[i] = new Vector2(gloss, rnd);
        mopCol[i] = col;
    }

    private void EnsureMopMesh()
    {
        if (mopGo != null) return;
        int quads = 2 + MopStrands * MopSegs, verts = quads * 4;
        mopPos = new Il2CppStructArray<UnityEngine.Vector3>(verts);
        mopNor = new Il2CppStructArray<UnityEngine.Vector3>(verts);
        mopTan = new Il2CppStructArray<UnityEngine.Vector4>(verts);
        mopUv = new Il2CppStructArray<UnityEngine.Vector2>(verts);
        mopUv2 = new Il2CppStructArray<UnityEngine.Vector2>(verts);
        mopCol = new Il2CppStructArray<Color>(verts);
        var tri = new int[quads * 6];
        for (int q = 0; q < quads; q++)
        {
            int v = q * 4, k = q * 6;
            tri[k] = v; tri[k + 1] = v + 1; tri[k + 2] = v + 2;
            tri[k + 3] = v; tri[k + 4] = v + 2; tri[k + 5] = v + 3;
        }
        mopMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        mopMesh.MarkDynamic();
        mopMesh.vertices = mopPos;
        mopMesh.triangles = tri;
        mopGo = new GameObject("CarlFlowMop");
        mopGo.transform.SetParent(root.transform, false);
        mopGo.transform.position = Vector3.zero;
        mopGo.transform.rotation = NoRotation();
        var mf = new MeshFilter(mopGo.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        mf.sharedMesh = mopMesh;
        var mr = new MeshRenderer(mopGo.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mr.sharedMaterial = mopMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;                 // (the shader has no shadow pass)
        mr.receiveShadows = true;
        mr.lightProbeUsage = LightProbeUsage.BlendProbes;   // (0.6.4) lit by the level's probes (AirLight)
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        mopGo.SetActive(false);
        mopShown = false;
    }

    private void HideMop()
    {
        if (mopShown && mopGo != null) mopGo.SetActive(false);
        mopShown = false;
    }

    // ---- the player's first-person arms hold the handle (GameHooks.FpHandWantPostfix, asked inside
    // LabPlayer.FpArmsPose once per hand). The game gives each hand's target on the (hidden) weapon;
    // the weapon's grip is carried over onto the handle as it is: the line from the hand nearer the
    // eye to the other one is laid along the handle, the nearer hand where the mop is held, and both
    // hands keep their place and turn about that line. With one hand on the weapon, the view's
    // forward is its line.
    private static readonly Vector3[] gunHandC = new Vector3[2];
    private static readonly bool[] gunHandOn = new bool[2];

    internal static void MopHand(LabPlayer p, int h, ref Vector3 c, ref Quaternion r, bool wants)
    {
        if (h < 0 || h > 1) return;
        gunHandOn[h] = wants;
        if (!wants) return;
        gunHandC[h] = c;
        var view = p.View;
        if (view == null) return;
        var ct = view.transform;
        Vector3 cam = ct.position, cu = ct.up, cf = ct.forward;
        var hand = cam + ct.right * 0.22f - cu * 0.30f + cf * 0.30f;      // as in UpdateMop
        var down = MopClampAt - hand;
        float dl = down.magnitude;
        if (dl < 0.2f) return;
        down /= dl;

        // the weapon's line, from the hand nearer the eye
        Vector3 rear = c, axis = cf;
        if (gunHandOn[0] && gunHandOn[1])
        {
            Vector3 a = gunHandC[0], b = gunHandC[1];
            var d = b - a;
            if (d.sqrMagnitude > 0.0016f)
            {
                bool aRear = (a - cam).sqrMagnitude <= (b - cam).sqrMagnitude;
                rear = aRear ? a : b;
                axis = (aRear ? d : -d).normalized;
            }
        }
        var gun = Quaternion.LookRotation(axis, Vector3.Cross(axis, cu).sqrMagnitude > 0.01f ? cu : -cf);
        var mop = Quaternion.LookRotation(down, Vector3.Cross(down, cu).sqrMagnitude > 0.01f ? cu : -cf);
        var q = mop * Quaternion.Inverse(gun);
        var was = c;
        c = hand + q * (c - rear);
        r = q * r;
        mopHandsSet++;
        if (Settings.DebugLog.Value && mopHandsLogged < 4)
        {
            mopHandsLogged++;
            Plugin.L.LogInfo($"Sanguine: mop in hand {h}: weapon grip at {(was - cam).magnitude:0.00} m from the eye, " +
                             $"{(gunHandOn[1 - h] ? $"other hand {(gunHandC[1 - h] - was).magnitude:0.00} m away" : "one-handed")}, " +
                             $"put {(c - cam).magnitude:0.00} m from the eye, {Vector3.Dot(c - hand, down):0.00} m down the handle");
        }
    }

    private string MopStatus()
    {
        string s = mopMat == null ? "mop: no shader" : mopBroken ? "mop: off (error)" :
            $"mop {(mopOut ? (mopOnFloor ? "on the floor" : "held up") : "away")}, holds {mopMl:0} of {MopCapacity:0} ml, " +
            $"soaked up {mopSoakedSinceLog:0.#} ml, smeared {mopSmearedSinceLog:0.#} ml, dripped/flung {mopDrippedSinceLog:0.#} ml, " +
            $"wrung out {mopWrungSinceLog:0.#} ml, scrub splats {mopScrubsSinceLog}, prints wiped away {printsWipedSinceLog}, weapon input held off by {GameHooks.MopWeaponHooks} of {GameHooks.MopWeaponHookCount} hooks (trigger pulls blocked {GameHooks.MopTriggersBlocked}, shots {GameHooks.MopShotsBlocked}), arms {(GameHooks.MopArmHooks == 2 ? $"hold it (hand targets moved {mopHandsSet})" : "NOT on it (hook missing)")}, weapon parts hidden {mopHidWeapon.Count}, renderers moved out of view: player {mopMovedPlayer} / weapon {mopMovedWeapon} / Silly Cat {mopMovedCat}";
        mopSoakedSinceLog = mopSmearedSinceLog = mopWrungSinceLog = mopDrippedSinceLog = 0f;
        mopScrubsSinceLog = printsWipedSinceLog = 0;
        GameHooks.MopTriggersBlocked = GameHooks.MopShotsBlocked = 0;
        mopHandsSet = 0;
        return s;
    }
}
