using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;

/// <summary>
/// Hand-tracking planet hopping (no controllers needed).
///
///  - Your tracked hands are shown as real hand models (from the XR Hands "Hand Visualizer" sample).
///  - Each hand casts a pointer ray (from your shoulder through your knuckles, like the Quest system pointer).
///  - Point at a planet: it gets a blue highlight.
///  - Pinch (touch thumb tip to index tip): you land ON that planet, standing on top of it,
///    and travel along with it as it orbits the Sun.
///  - Point at the Sun and pinch: you go back to where you started.
///
/// Put this on any GameObject in the scene. It finds the XR Origin and all planets (objects with
/// PlanetMotion, plus the object named "Sun") by itself.
/// </summary>
[DefaultExecutionOrder(1000)] // run after PlanetMotion so we follow the planet's newest position
public class HandPlanetHopper : MonoBehaviour
{
    [Header("Setup (filled automatically if left empty)")]
    public XROrigin xrOrigin;
    [Tooltip("Planets you can jump to. Empty = every object with PlanetMotion")]
    public List<Transform> planets = new List<Transform>();
    [Tooltip("Pinch at this object to go back to the start. Empty = the object named 'Sun'")]
    public Transform homeTarget;

    [Tooltip("Where the user starts (and returns to when pinching the Sun). Empty = object named 'spawnpoint'")]
    public Transform spawnPoint;

    [Header("Earth (view from the front instead of standing on it)")]
    [Tooltip("Empty = the object named 'Earth'")]
    public Transform frontViewPlanet;
    public float frontViewDistanceInRadii = 3f;
    [Header("Hands")]
    [Tooltip("Hand model prefabs (XR Hands sample: Left/Right Hand Tracking)")]
    public GameObject leftHandPrefab;
    public GameObject rightHandPrefab;
    [Tooltip("Material for the hand models")]
    public Material handMaterial;

    [Header("Jumping")]
    [Tooltip("Extra aiming help: a planet counts as 'pointed at' within this many degrees of its edge")]
    public float aimToleranceDegrees = 3f;
    [Tooltip("How high above the planet's surface your feet are (metres)")]
    public float standHeight = 0.05f;

    [Header("Pinch (metres between thumb tip and index tip)")]
    public float pinchStart = 0.02f;
    public float pinchEnd = 0.04f;

    [Header("Pointer & highlight")]
    public Material highlightMaterial;
    public Color rayColor = new Color(1f, 1f, 1f);
    public Color rayOnTargetColor = new Color(0.3f, 1f, 0.5f);
    public float rayLength = 6f;

    // ---------------------------------------------------------------------------------

    class HandState
    {
        public LineRenderer ray;
        public bool pinching;
    }

    XRHandSubsystem hands;
    readonly List<XRHandSubsystem> subsystemBuffer = new List<XRHandSubsystem>();
    HandState left, right;
    Transform highlight;

    Transform standingOn;
    Vector3 followOffset;
    Vector3 homePosition;
    Quaternion homeRotation;

    // ---- Hooks used by other scripts (e.g. EarthVisit) ----

    /// <summary>Set by other scripts (e.g. the Earth pop-up) to pause pointing and pinching.</summary>
    [System.NonSerialized] public bool inputPaused;

    /// <summary>Called after every jump to a planet (not when going home).</summary>
    public event System.Action<Transform> Jumped;

    public Transform StandingOn => standingOn;

    /// <summary>Jump to a planet as if he had pinched it (used for testing with the keyboard).</summary>
    public void Jump(Transform planet) => JumpTo(planet);

    /// <summary>Put the user at an exact pose on a planet and keep following it from there.</summary>
    public void PlaceOn(Transform planet, Vector3 rigPosition, Quaternion rigRotation)
    {
        standingOn = planet;
        xrOrigin.transform.SetPositionAndRotation(rigPosition, rigRotation);
        followOffset = rigPosition - planet.position;
    }

    void Start()
    {
        if (xrOrigin == null) xrOrigin = FindFirstObjectByType<XROrigin>();
        if (spawnPoint == null)
        {
            GameObject sp = GameObject.Find("spawnpoint");
            if (sp != null) spawnPoint = sp.transform;
        }
        if (frontViewPlanet == null)
        {
            GameObject earth = GameObject.Find("Earth");
            if (earth != null) frontViewPlanet = earth.transform;
        }
        if (xrOrigin != null)
        {
            if (spawnPoint != null)   // keep the user upright, use only the spawnpoint's Y rotation
                xrOrigin.transform.SetPositionAndRotation(spawnPoint.position,
                    Quaternion.Euler(0f, spawnPoint.eulerAngles.y, 0f));
            homePosition = xrOrigin.transform.position;
            homeRotation = xrOrigin.transform.rotation;
        }

        if (planets.Count == 0)
            foreach (PlanetMotion p in FindObjectsByType<PlanetMotion>(FindObjectsSortMode.None))
                planets.Add(p.transform);
        if (homeTarget == null)
        {
            GameObject sun = GameObject.Find("Sun");
            if (sun != null) homeTarget = sun.transform;
        }

        SpawnHandModel(leftHandPrefab);
        SpawnHandModel(rightHandPrefab);

        left = new HandState { ray = CreateRay("Left Pointer") };
        right = new HandState { ray = CreateRay("Right Pointer") };

        if (highlightMaterial != null)
        {
            GameObject h = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            h.name = "Planet Highlight";
            Destroy(h.GetComponent<Collider>());
            var r = h.GetComponent<MeshRenderer>();
            r.sharedMaterial = highlightMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            highlight = h.transform;
            highlight.gameObject.SetActive(false);
        }
    }

    /// <summary>The hand models must live under the XR Origin's tracking space so they move with you.</summary>
    void SpawnHandModel(GameObject prefab)
    {
        if (prefab == null || xrOrigin == null) return;
        GameObject hand = Instantiate(prefab, TrackingSpace(), false);
        if (handMaterial != null)
            foreach (Renderer r in hand.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = handMaterial;
                r.sharedMaterials = mats;
            }
    }

    Transform TrackingSpace() =>
        xrOrigin.CameraFloorOffsetObject != null ? xrOrigin.CameraFloorOffsetObject.transform : xrOrigin.transform;

    // Everything happens in LateUpdate: first move the rig with the planet, THEN read the hands,
    // so hands, pointer and head always agree (otherwise fast-orbiting planets make the hands lag behind).
    void LateUpdate()
    {
        if (xrOrigin == null) return;

        if (standingOn != null)
            xrOrigin.transform.position = standingOn.position + followOffset;

        if (hands == null || !hands.running) hands = FindRunningHandSubsystem();

        Transform aimed = null;
        if (hands != null && !inputPaused)
        {
            aimed = UpdateHand(hands.leftHand, left, -1) ?? aimed;
            aimed = UpdateHand(hands.rightHand, right, +1) ?? aimed;
        }
        else
        {
            left.ray.enabled = right.ray.enabled = false;
        }
        ShowHighlight(aimed);
    }

    XRHandSubsystem FindRunningHandSubsystem()
    {
        SubsystemManager.GetSubsystems(subsystemBuffer);
        foreach (XRHandSubsystem s in subsystemBuffer)
            if (s.running) return s;
        return null;
    }

    bool TryJoint(XRHand hand, XRHandJointID id, out Vector3 world)
    {
        if (hand.GetJoint(id).TryGetPose(out Pose p))
        {
            world = TrackingSpace().TransformPoint(p.position);
            return true;
        }
        world = default;
        return false;
    }

    /// <summary>Handles one hand's pointer and pinch. Returns the planet it points at.</summary>
    Transform UpdateHand(XRHand hand, HandState state, int side)
    {
        if (!hand.isTracked ||
            !TryJoint(hand, XRHandJointID.ThumbTip, out Vector3 thumbTip) ||
            !TryJoint(hand, XRHandJointID.IndexTip, out Vector3 indexTip) ||
            !TryJoint(hand, XRHandJointID.IndexProximal, out Vector3 knuckle))
        {
            state.ray.enabled = false;
            state.pinching = false;
            return null;
        }

        // Pointer: from an estimated shoulder through the index knuckle (steady, like the Quest system pointer)
        Transform head = xrOrigin.Camera.transform;
        Vector3 up = xrOrigin.transform.up;
        Vector3 flatRight = Vector3.ProjectOnPlane(head.right, up).normalized;
        Vector3 shoulder = head.position - up * 0.18f + flatRight * (0.17f * side);
        Vector3 dir = (knuckle - shoulder).normalized;
        Vector3 origin = Vector3.Lerp(knuckle, (thumbTip + indexTip) * 0.5f, 0.5f);

        Transform target = FindAimedPlanet(origin, dir);

        state.ray.enabled = true;
        state.ray.SetPosition(0, origin);
        state.ray.SetPosition(1, origin + dir * rayLength);
        Color c = target != null ? rayOnTargetColor : rayColor;
        state.ray.startColor = new Color(c.r, c.g, c.b, 0.8f);
        state.ray.endColor = new Color(c.r, c.g, c.b, 0f);

        // Pinch detection with a little hysteresis so it doesn't flicker
        float pinchDistance = Vector3.Distance(thumbTip, indexTip);
        if (!state.pinching && pinchDistance < pinchStart)
        {
            state.pinching = true;
            if (target != null) JumpTo(target);
        }
        else if (state.pinching && pinchDistance > pinchEnd)
        {
            state.pinching = false;
        }
        return target;
    }

    Transform FindAimedPlanet(Vector3 origin, Vector3 dir)
    {
        Transform best = null;
        float bestScore = float.MaxValue;

        void Consider(Transform t)
        {
            if (t == null || t == standingOn || t == homeTarget) return;   // the Sun can't be picked
            Vector3 to = t.position - origin;
            float dist = to.magnitude;
            float radius = Radius(t);
            if (dist < radius) return;
            float angle = Vector3.Angle(dir, to);
            float angularRadius = Mathf.Asin(Mathf.Clamp01(radius / dist)) * Mathf.Rad2Deg;
            float slack = angle - angularRadius;               // <= 0 means the ray hits the sphere
            if (slack < aimToleranceDegrees && slack < bestScore) { bestScore = slack; best = t; }
        }

        foreach (Transform p in planets) Consider(p);
        return best;
    }

    static float Radius(Transform t) => Mathf.Max(t.lossyScale.x, t.lossyScale.y, t.lossyScale.z) * 0.5f;

    /// <summary>The spot on top of the planet where your feet go (the XR Origin is at floor level).</summary>
    Vector3 StandPoint(Transform planet) => planet.position + Vector3.up * (Radius(planet) + standHeight);

    void JumpTo(Transform target)
    {
        if (target == homeTarget)
        {
            standingOn = null;
            xrOrigin.transform.SetPositionAndRotation(homePosition, homeRotation);
            return;
        }

        standingOn = target;

        if (target == frontViewPlanet)
        {
            // Earth: float in front of it on the sunlit side, looking at it
            Vector3 side = homeTarget != null ? homeTarget.position - target.position : -Vector3.forward;
            side = Vector3.ProjectOnPlane(side, Vector3.up).normalized;
            Vector3 eye = target.position + side * Radius(target) * frontViewDistanceInRadii;
            xrOrigin.MatchOriginUpCameraForward(Vector3.up, -side);
            xrOrigin.MoveCameraToWorldLocation(eye);
        }
        else
        {
            // Every other planet: stand on top, facing the Sun
            xrOrigin.transform.position = StandPoint(target);
            if (homeTarget != null)
            {
                Vector3 toSun = Vector3.ProjectOnPlane(homeTarget.position - target.position, Vector3.up);
                if (toSun.sqrMagnitude > 0.01f) xrOrigin.MatchOriginUpCameraForward(Vector3.up, toSun.normalized);
            }
            xrOrigin.transform.position = StandPoint(target);
        }

        // Ride along with the planet's orbit from here
        followOffset = xrOrigin.transform.position - target.position;
        Jumped?.Invoke(target);
    }

    void ShowHighlight(Transform target)
    {
        if (highlight == null) return;
        bool show = target != null;
        if (highlight.gameObject.activeSelf != show) highlight.gameObject.SetActive(show);
        if (!show) return;
        highlight.position = target.position;
        highlight.localScale = Vector3.one * Radius(target) * 2f * 1.2f;
    }

    LineRenderer CreateRay(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.widthMultiplier = 0.004f;
        lr.numCapVertices = 4;
        lr.sharedMaterial = new Material(Shader.Find("Sprites/Default"));   // supports per-vertex colour + fade
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.enabled = false;
        return lr;
    }
}
