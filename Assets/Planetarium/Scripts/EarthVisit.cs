using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Hands;

/// <summary>
/// The Earth surprise:
///  1. When he jumps to Earth, Earth stops moving and a pop-up asks "Would you like to enter and find her?"
///  2. "Yes": sparkles burst on top of Earth and you (the avatar in "Her Spot") appear there.
///     The screen fades, and he lands on Earth a few metres away from you, facing you.
///  3. He can now walk on Earth: point at the ground and pinch to move there.
///  "Not yet": the pop-up closes, Earth moves again and he can keep exploring;
///  it asks again the next time he comes to Earth.
/// Testing without the headset: Y = Yes, N = Not yet while the pop-up is open.
///
/// Put your avatar as a child of "Her Spot" (and delete the placeholder figure).
/// </summary>
[DefaultExecutionOrder(1001)]   // after HandPlanetHopper
public class EarthVisit : MonoBehaviour
{
    [Header("Texts")]
    public string question = "Would you like to enter and find her?";
    public string yesText = "Yes";
    public string noText = "Not yet";
    public string hintText = "Point at the ground and pinch to walk to her";

    [Header("Pop-up placement")]
    [Tooltip("How far in front of his eyes the pop-up floats (metres); it gently follows his view")]
    public float popupDistance = 1.4f;

    [Header("Landing")]
    [Tooltip("How far from you (metres along the ground) he lands")]
    public float landingDistance = 5f;

    [Header("Scene objects (filled by the builder)")]
    public HandPlanetHopper hopper;
    public XROrigin xrOrigin;
    public Transform earth;
    [Tooltip("Your avatar goes in here, on top of Earth")]
    public Transform herSpot;
    public ParticleSystem revealBurst;
    public ParticleSystem revealColumn;
    public ParticleSystem herSparkles;
    public CanvasGroup popup;
    public TMP_Text questionLabel;
    public RectTransform yesButton, noButton;
    public Image yesImage, noImage;
    public TMP_Text yesLabel, noLabel;
    public CanvasGroup hint;
    public TMP_Text hintLabel;
    public Transform walkTarget;
    public Material fadeMaterial;

    [Header("Look")]
    public Color buttonColor = new Color(0.9f, 0.9f, 0.9f);
    public Color buttonHoverColor = Color.white;
    public Color rayColor = Color.white;
    public Color rayOnTargetColor = new Color(0.3f, 1f, 0.5f);
    public float pinchStart = 0.02f;
    public float pinchEnd = 0.04f;

    // ---------------------------------------------------------------------------------

    enum Mode { Idle, Asking, Busy, Exploring }
    Mode mode = Mode.Idle;

    class HandState { public LineRenderer ray; public bool pinching; }
    XRHandSubsystem hands;
    readonly List<XRHandSubsystem> subsystemBuffer = new List<XRHandSubsystem>();
    HandState left, right;

    PlanetMotion earthMotion;
    Renderer fadeRenderer;
    Material fadeInstance;
    Vector3 herScale;
    float acceptInputAt;
    bool walkedOnce;

    void Start()
    {
        if (hopper == null) hopper = FindFirstObjectByType<HandPlanetHopper>();
        if (xrOrigin == null) xrOrigin = FindFirstObjectByType<XROrigin>();
        if (earth == null) { GameObject e = GameObject.Find("Earth"); if (e != null) earth = e.transform; }
        if (earth != null) earthMotion = earth.GetComponent<PlanetMotion>();

        herScale = herSpot.localScale;
        herSpot.gameObject.SetActive(false);
        popup.gameObject.SetActive(false);
        hint.gameObject.SetActive(false);
        walkTarget.gameObject.SetActive(false);

        left = new HandState { ray = CreateRay("Earth Left Pointer") };
        right = new HandState { ray = CreateRay("Earth Right Pointer") };
        CreateFade();

        if (hopper != null) hopper.Jumped += OnJumped;
    }

    void OnDestroy()
    {
        if (hopper != null) hopper.Jumped -= OnJumped;
    }

    void OnJumped(Transform target)
    {
        if (target == earth && mode == Mode.Idle) StartCoroutine(Ask());
    }

    // ================================================================== the pop-up

    IEnumerator Ask()
    {
        mode = Mode.Busy;
        yield return new WaitForSeconds(0.8f);
        if (hopper.StandingOn != earth) { mode = Mode.Idle; yield break; }

        if (earthMotion != null) earthMotion.enabled = false;   // Earth holds still while he decides
        hopper.inputPaused = true;

        questionLabel.text = question;
        yesLabel.text = yesText;
        noLabel.text = noText;
        yesImage.color = buttonColor;
        noImage.color = buttonColor;

        Transform head = xrOrigin.Camera.transform;
        Vector3 up = xrOrigin.transform.up;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, up);
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(xrOrigin.transform.forward, up);
        forward.Normalize();
        KeepInFront(popup.transform, popupDistance, -0.15f, snap: true);

        popup.gameObject.SetActive(true);
        Vector3 popupScale = popup.transform.localScale;
        yield return Animate(0.6f, k =>
        {
            popup.alpha = Smooth(k);
            popup.transform.localScale = popupScale * Mathf.LerpUnclamped(0.7f, 1f, EaseOutBack(k));
        });
        acceptInputAt = Time.time + 0.4f;
        mode = Mode.Asking;
    }

    IEnumerator HidePopup()
    {
        Vector3 popupScale = popup.transform.localScale;
        yield return Animate(0.35f, k =>
        {
            popup.alpha = 1f - k;
            popup.transform.localScale = popupScale * (1f - 0.2f * k);
        });
        popup.gameObject.SetActive(false);
        popup.transform.localScale = popupScale;
    }

    void Choose(bool yes)
    {
        if (mode != Mode.Asking || Time.time < acceptInputAt) return;
        mode = Mode.Busy;
        HideRays();
        StartCoroutine(yes ? Reveal() : NotYet());
    }

    IEnumerator NotYet()
    {
        yield return HidePopup();
        if (earthMotion != null) earthMotion.enabled = true;
        hopper.inputPaused = false;
        mode = Mode.Idle;
    }

    // ================================================================== the surprise

    IEnumerator Reveal()
    {
        yield return HidePopup();

        float radius = Radius(earth);
        Vector3 center = earth.position;
        Vector3 top = center + Vector3.up * radius;

        // He lands on his side of Earth, a few metres from you, and you face him
        Vector3 side = Vector3.ProjectOnPlane(xrOrigin.Camera.transform.position - center, Vector3.up);
        if (side.sqrMagnitude < 1e-4f) side = Vector3.forward;
        side.Normalize();
        float angle = landingDistance / radius;
        Vector3 landing = center + (Vector3.up * Mathf.Cos(angle) + side * Mathf.Sin(angle)) * radius;

        herSpot.position = top;
        herSpot.rotation = Quaternion.LookRotation(side, Vector3.up);
        herSpot.localScale = Vector3.zero;
        herSpot.gameObject.SetActive(true);
        if (revealBurst != null) revealBurst.Play();
        if (revealColumn != null) revealColumn.Play();
        yield return new WaitForSeconds(0.4f);
        yield return Animate(1.4f, k => herSpot.localScale = herScale * EaseOutBack(k));
        if (herSparkles != null) herSparkles.Play();
        yield return new WaitForSeconds(1.6f);

        // Fade out, put him on Earth, fade in
        yield return Animate(1f, k => SetFade(Smooth(k)));
        PlaceOnSurface(landing, herSpot.position + herSpot.up * 1.5f);
        yield return new WaitForSeconds(0.4f);
        yield return Animate(1.5f, k => SetFade(1f - Smooth(k)));

        StartCoroutine(ShowHint());
        mode = Mode.Exploring;
    }

    IEnumerator ShowHint()
    {
        hintLabel.text = hintText;
        Transform head = xrOrigin.Camera.transform;
        Vector3 up = xrOrigin.transform.up;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, up).normalized;
        KeepInFront(hint.transform, popupDistance, -0.4f, snap: true);
        hint.gameObject.SetActive(true);
        yield return Animate(0.8f, k => hint.alpha = Smooth(k));

        float until = Time.time + 12f;
        while (Time.time < until && !walkedOnce) yield return null;
        yield return Animate(0.8f, k => hint.alpha = 1f - Smooth(k));
        hint.gameObject.SetActive(false);
    }

    // ================================================================== every frame

    void LateUpdate()
    {
        // The pop-up and the hint stay right in front of him, gently following where he looks
        if (popup.gameObject.activeSelf) KeepInFront(popup.transform, popupDistance, -0.15f);
        if (hint.gameObject.activeSelf) KeepInFront(hint.transform, popupDistance, -0.4f);

        if (hands == null || !hands.running) hands = FindRunningHandSubsystem();

        // Testing without the headset: E = go to Earth, Y = Yes, N = Not yet
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (mode == Mode.Idle && kb.eKey.wasPressedThisFrame && hopper.isActiveAndEnabled) hopper.Jump(earth);
            if (mode == Mode.Asking && kb.yKey.wasPressedThisFrame) Choose(true);
            else if (mode == Mode.Asking && kb.nKey.wasPressedThisFrame) Choose(false);
        }

        if (mode != Mode.Asking && mode != Mode.Exploring || hands == null)
        {
            HideRays();
            walkTarget.gameObject.SetActive(false);
            return;
        }

        bool yesHover = false, noHover = false, targetShown = false;
        foreach (var (hand, state, side) in new[] { (hands.leftHand, left, -1), (hands.rightHand, right, 1) })
        {
            if (!ReadHand(hand, state, side, out Vector3 origin, out Vector3 dir, out Vector3 indexTip, out bool pinchStarted))
                continue;

            Vector3 end = origin + dir * 4f;
            bool onTarget = false;

            if (mode == Mode.Asking)
            {
                bool overYes = PointsAt(yesButton, origin, dir, out Vector3 hitYes);
                Vector3 hitNo = default;
                bool overNo = !overYes && PointsAt(noButton, origin, dir, out hitNo);
                if (overYes) { end = hitYes; onTarget = true; yesHover = true; }
                if (overNo) { end = hitNo; onTarget = true; noHover = true; }
                if (pinchStarted && overYes) Choose(true);
                else if (pinchStarted && overNo) Choose(false);
                else if (Poked(yesButton, indexTip)) Choose(true);
                else if (Poked(noButton, indexTip)) Choose(false);
            }
            else if (mode == Mode.Exploring && RayHitsEarth(origin, dir, out Vector3 ground))
            {
                end = ground;
                onTarget = true;
                if (!targetShown)
                {
                    targetShown = true;
                    Vector3 n = (ground - earth.position).normalized;
                    walkTarget.gameObject.SetActive(true);
                    walkTarget.SetPositionAndRotation(ground + n * 0.03f, Quaternion.LookRotation(-n));
                }
                if (pinchStarted) StartCoroutine(WalkTo(ground));
            }

            if (mode == Mode.Busy) { HideRays(); break; }
            state.ray.enabled = true;
            state.ray.SetPosition(0, origin);
            state.ray.SetPosition(1, end);
            Color c = onTarget ? rayOnTargetColor : rayColor;
            state.ray.startColor = new Color(c.r, c.g, c.b, 0.8f);
            state.ray.endColor = new Color(c.r, c.g, c.b, onTarget ? 0.8f : 0f);
        }

        if (!targetShown) walkTarget.gameObject.SetActive(false);
        if (mode == Mode.Asking)
        {
            float pulse = 1f + 0.03f * Mathf.Sin(Time.time * 3f);
            yesButton.localScale = Vector3.one * (pulse + (yesHover ? 0.07f : 0f));
            noButton.localScale = Vector3.one * (noHover ? 1.07f : 1f);
            yesImage.color = Color.Lerp(yesImage.color, yesHover ? buttonHoverColor : buttonColor, Time.deltaTime * 10f);
            noImage.color = Color.Lerp(noImage.color, noHover ? buttonHoverColor : buttonColor, Time.deltaTime * 10f);
        }
    }

    void KeepInFront(Transform panel, float distance, float down, bool snap = false)
    {
        Transform head = xrOrigin.Camera.transform;
        Vector3 up = xrOrigin.transform.up;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, up);
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(xrOrigin.transform.forward, up);
        forward.Normalize();
        Vector3 target = head.position + forward * distance + up * down;
        float k = snap ? 1f : 1f - Mathf.Exp(-Time.deltaTime * 3f);
        panel.position = Vector3.Lerp(panel.position, target, k);
        panel.rotation = Quaternion.LookRotation(panel.position - head.position, up);
    }

    // ================================================================== walking on Earth

    IEnumerator WalkTo(Vector3 ground)
    {
        mode = Mode.Busy;
        walkedOnce = true;
        HideRays();
        walkTarget.gameObject.SetActive(false);

        // keep looking the same way, just moved to the new spot (a quick blink is comfortable in VR)
        Vector3 n = (ground - earth.position).normalized;
        Vector3 look = ground + Vector3.ProjectOnPlane(xrOrigin.Camera.transform.forward, n).normalized;
        yield return Animate(0.12f, k => SetFade(k));
        PlaceOnSurface(ground, look);
        yield return Animate(0.2f, k => SetFade(1f - k));
        mode = Mode.Exploring;
    }

    /// <summary>Stand on Earth at "feet" (upright on the surface), looking towards "lookAt".</summary>
    void PlaceOnSurface(Vector3 feet, Vector3 lookAt)
    {
        Transform rig = xrOrigin.transform;
        Transform cam = xrOrigin.Camera.transform;
        Vector3 n = (feet - earth.position).normalized;
        Vector3 f = Vector3.ProjectOnPlane(lookAt - feet, n);
        if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(cam.forward, n);
        if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(Vector3.forward, n);

        // Turn so that his HEAD faces f (not just the rig), and put his head - not the rig centre - above the spot
        Vector3 camForwardInRig = rig.InverseTransformDirection(cam.forward);
        camForwardInRig.y = 0f;
        if (camForwardInRig.sqrMagnitude < 1e-4f) camForwardInRig = Vector3.forward;
        Quaternion headYaw = Quaternion.LookRotation(camForwardInRig.normalized, Vector3.up);
        Quaternion rotation = Quaternion.LookRotation(f.normalized, n) * Quaternion.Inverse(headYaw);

        Vector3 camInRig = rig.InverseTransformPoint(cam.position);
        camInRig.y = 0f;
        Vector3 position = feet + n * 0.02f - rotation * camInRig;
        hopper.PlaceOn(earth, position, rotation);
    }

    bool RayHitsEarth(Vector3 origin, Vector3 dir, out Vector3 hit)
    {
        hit = default;
        float r = Radius(earth);
        Vector3 oc = origin - earth.position;
        float b = Vector3.Dot(oc, dir);
        float c = oc.sqrMagnitude - r * r;
        float disc = b * b - c;
        if (disc < 0f) return false;
        float t = -b - Mathf.Sqrt(disc);
        if (t < 0.3f || t > 40f) return false;
        hit = origin + dir * t;
        return true;
    }

    // ================================================================== hands

    bool ReadHand(XRHand hand, HandState state, int side, out Vector3 origin, out Vector3 dir, out Vector3 indexTip, out bool pinchStarted)
    {
        origin = dir = indexTip = default;
        pinchStarted = false;
        if (!hand.isTracked ||
            !TryJoint(hand, XRHandJointID.ThumbTip, out Vector3 thumbTip) ||
            !TryJoint(hand, XRHandJointID.IndexTip, out indexTip) ||
            !TryJoint(hand, XRHandJointID.IndexProximal, out Vector3 knuckle))
        {
            state.ray.enabled = false;
            state.pinching = false;
            return false;
        }

        Transform head = xrOrigin.Camera.transform;
        Vector3 up = xrOrigin.transform.up;
        Vector3 flatRight = Vector3.ProjectOnPlane(head.right, up).normalized;
        Vector3 shoulder = head.position - up * 0.18f + flatRight * (0.17f * side);
        dir = (knuckle - shoulder).normalized;
        origin = Vector3.Lerp(knuckle, (thumbTip + indexTip) * 0.5f, 0.5f);

        float pinchDistance = Vector3.Distance(thumbTip, indexTip);
        if (!state.pinching && pinchDistance < pinchStart) { state.pinching = true; pinchStarted = true; }
        else if (state.pinching && pinchDistance > pinchEnd) state.pinching = false;
        return true;
    }

    bool PointsAt(RectTransform button, Vector3 origin, Vector3 dir, out Vector3 hit)
    {
        hit = default;
        var plane = new Plane(button.forward, button.position);
        var ray = new Ray(origin, dir);
        if (!plane.Raycast(ray, out float distance)) return false;
        hit = ray.GetPoint(distance);
        return Inside(button, hit, 20f);
    }

    bool Poked(RectTransform button, Vector3 tip)
    {
        if (Time.time < acceptInputAt) return false;
        var plane = new Plane(button.forward, button.position);
        return Mathf.Abs(plane.GetDistanceToPoint(tip)) < 0.03f && Inside(button, tip, 10f);
    }

    static bool Inside(RectTransform rt, Vector3 world, float padding)
    {
        Vector3 local = rt.InverseTransformPoint(world);
        Rect r = rt.rect;
        r.xMin -= padding; r.xMax += padding; r.yMin -= padding; r.yMax += padding;
        return r.Contains(new Vector2(local.x, local.y));
    }

    XRHandSubsystem FindRunningHandSubsystem()
    {
        SubsystemManager.GetSubsystems(subsystemBuffer);
        foreach (XRHandSubsystem s in subsystemBuffer)
            if (s.running) return s;
        return null;
    }

    Transform TrackingSpace() =>
        xrOrigin.CameraFloorOffsetObject != null ? xrOrigin.CameraFloorOffsetObject.transform : xrOrigin.transform;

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

    void HideRays()
    {
        if (left != null) left.ray.enabled = false;
        if (right != null) right.ray.enabled = false;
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
        lr.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.enabled = false;
        return lr;
    }

    // ================================================================== fade & helpers

    void CreateFade()
    {
        if (fadeMaterial == null || xrOrigin == null) return;
        GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        s.name = "Earth Fade";
        Destroy(s.GetComponent<Collider>());
        s.transform.SetParent(xrOrigin.Camera.transform, false);
        s.transform.localScale = Vector3.one * 0.6f;
        fadeRenderer = s.GetComponent<Renderer>();
        fadeInstance = new Material(fadeMaterial);
        fadeRenderer.sharedMaterial = fadeInstance;
        fadeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SetFade(0f);
    }

    void SetFade(float alpha)
    {
        if (fadeInstance == null) return;
        fadeInstance.SetColor("_BaseColor", new Color(0f, 0f, 0f, alpha));
        fadeRenderer.enabled = alpha > 0.001f;
    }

    static float Radius(Transform t) => Mathf.Max(t.lossyScale.x, t.lossyScale.y, t.lossyScale.z) * 0.5f;

    static IEnumerator Animate(float seconds, System.Action<float> step)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            step(t / seconds);
            yield return null;
        }
        step(1f);
    }

    static float Smooth(float x) => x * x * (3f - 2f * x);

    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }
}
