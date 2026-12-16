using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Hands;

/// <summary>
/// The birthday intro, placed far away from the solar system in the Planetarium scene:
///
///  1. Fades in from black, stars twinkle around the user.
///  2. The board appears in front of wherever he is looking and the message types itself out.
///  3. A "Let's Go" button appears. Point at it and pinch (or poke it) to press.
///     (Testing without the headset: press Space or Enter in Play mode.)
///  4. The board flies away, stars rush past (warp), fade to black...
///  5. ...and he fades in on the spawnpoint, with planet hopping switched on.
///
/// Built by Tools > Planetarium > Add Birthday Intro. Change the texts in the Inspector.
/// Untick "Play Intro" to skip it while you work on the planets.
/// </summary>
[DefaultExecutionOrder(1000)]
public class IntroController : MonoBehaviour
{
    [Tooltip("Untick to skip the intro (e.g. while testing the planets)")]
    public bool playIntro = true;

    [Header("Texts")]
    [TextArea(2, 6)]
    public string message = "Let's make your birthday celebration a little special and on the top of the world";
    public string buttonText = "Let's Go";

    [Header("Scene objects (filled by the builder)")]
    [Tooltip("Switched off during the intro, switched on afterwards (it puts him on the spawnpoint)")]
    public HandPlanetHopper planetHopper;
    [Tooltip("Shown after he arrives at the spawnpoint")]
    public InstructionPanel instructionPanel;
    public XROrigin xrOrigin;
    [Tooltip("Turned to face the user when the intro starts; board and stars are its children")]
    public Transform pivot;
    public CanvasGroup board;
    public TMP_Text messageLabel;
    public RectTransform button;
    public Image buttonImage;
    public TMP_Text buttonLabel;
    public ParticleSystem boardSparkles;
    public ParticleSystem warpStars;
    public Material fadeMaterial;

    [Header("Hands")]
    public GameObject leftHandPrefab;
    public GameObject rightHandPrefab;
    public Material handMaterial;

    [Header("Timing")]
    public float fadeInSeconds = 2.5f;
    public float lettersPerSecond = 22f;

    [Header("Look")]
    public Color buttonColor = new Color(1f, 0.78f, 0.3f);
    public Color buttonHoverColor = new Color(1f, 0.93f, 0.65f);
    public Color rayColor = Color.white;
    public Color rayOnButtonColor = new Color(0.3f, 1f, 0.5f);

    [Header("Pinch (metres between thumb tip and index tip)")]
    public float pinchStart = 0.02f;
    public float pinchEnd = 0.04f;

    // ---------------------------------------------------------------------------------

    class HandState { public LineRenderer ray; public bool pinching; }

    XRHandSubsystem hands;
    readonly List<XRHandSubsystem> subsystemBuffer = new List<XRHandSubsystem>();
    HandState left, right;
    Renderer fadeRenderer;
    Material fadeInstance;
    Vector3 boardScale, boardPosition;
    bool ready, leaving, hovering, finished;
    readonly List<GameObject> introHands = new List<GameObject>();

    void Awake()
    {
        if (!playIntro)
        {
            gameObject.SetActive(false);
            return;
        }
        // Runs before any Start(): keep planet hopping off and bring the user here
        if (xrOrigin == null) xrOrigin = FindFirstObjectByType<XROrigin>();
        if (planetHopper == null) planetHopper = FindFirstObjectByType<HandPlanetHopper>();
        if (planetHopper != null) planetHopper.enabled = false;
        if (xrOrigin != null) xrOrigin.transform.SetPositionAndRotation(transform.position, transform.rotation);
    }

    void Start()
    {
        boardScale = board.transform.localScale;
        boardPosition = board.transform.localPosition;

        SpawnHandModel(leftHandPrefab);
        SpawnHandModel(rightHandPrefab);
        left = new HandState { ray = CreateRay("Left Pointer") };
        right = new HandState { ray = CreateRay("Right Pointer") };
        CreateFade();

        StartCoroutine(PlayIntro());
    }

    // ------------------------------------------------------------------ the sequence

    IEnumerator PlayIntro()
    {
        board.alpha = 0f;
        board.transform.localScale = boardScale * 0.6f;
        messageLabel.text = message;
        messageLabel.maxVisibleCharacters = 0;
        buttonLabel.text = buttonText;
        button.gameObject.SetActive(false);
        SetFade(1f);

        // Give head tracking a moment to start, then put the board where he is looking
        float waited = 0f;
        while (waited < 1.5f && xrOrigin.Camera.transform.localPosition == Vector3.zero)
        {
            waited += Time.deltaTime;
            yield return null;
        }
        yield return null;
        PlaceInFrontOfUser();

        // Out of the darkness: stars first
        yield return Animate(fadeInSeconds, k => SetFade(1f - Smooth(k)));
        yield return new WaitForSeconds(0.5f);

        // The board floats in
        if (boardSparkles != null) boardSparkles.Play();
        yield return Animate(1.4f, k =>
        {
            board.alpha = Smooth(k);
            board.transform.localScale = boardScale * Mathf.LerpUnclamped(0.6f, 1f, EaseOutBack(k));
        });

        // The message writes itself
        messageLabel.ForceMeshUpdate();
        int total = messageLabel.textInfo.characterCount;
        for (float shown = 0f; shown < total; shown += lettersPerSecond * Time.deltaTime)
        {
            messageLabel.maxVisibleCharacters = (int)shown;
            yield return null;
        }
        messageLabel.maxVisibleCharacters = total;
        yield return new WaitForSeconds(0.6f);

        // And the button pops up
        button.gameObject.SetActive(true);
        buttonImage.color = buttonColor;
        yield return Animate(0.6f, k => button.localScale = Vector3.one * EaseOutBack(k));
        ready = true;
    }

    void Press()
    {
        if (!ready || leaving) return;
        leaving = true;
        StartCoroutine(Leave());
    }

    IEnumerator Leave()
    {
        left.ray.enabled = right.ray.enabled = false;
        buttonImage.color = buttonHoverColor;
        yield return Animate(0.25f, k => button.localScale = Vector3.one * Mathf.Lerp(1.08f, 1.25f, k));

        if (boardSparkles != null) boardSparkles.Stop();
        if (warpStars != null)
        {
            var main = warpStars.main;
            main.simulationSpeed = 0.4f;
            warpStars.Play();
        }

        // Board flies off, stars speed up into a warp, then fade to black
        const float duration = 3.2f;
        yield return Animate(duration, k =>
        {
            float t = k * duration;
            float away = Smooth(Mathf.Clamp01(t / 1.2f));
            board.alpha = 1f - away;
            board.transform.localScale = boardScale * (1f + 0.4f * away);
            if (warpStars != null)
            {
                var main = warpStars.main;
                main.simulationSpeed = Mathf.Lerp(0.4f, 3f, k * k);
            }
            SetFade(Smooth(Mathf.Clamp01((t - 2f) / 1.2f)));
        });
        // In the dark: clean up the intro and hand over to planet hopping
        finished = true;
        left.ray.enabled = right.ray.enabled = false;
        foreach (GameObject h in introHands) Destroy(h);   // the planet hopper brings its own hands
        pivot.gameObject.SetActive(false);
        if (planetHopper != null) planetHopper.enabled = true;   // its Start() puts him on the spawnpoint
        yield return null;
        yield return null;
        yield return new WaitForSeconds(0.5f);

        // Fade in on the spawnpoint, then the instruction panel appears
        if (instructionPanel != null) instructionPanel.Show(2f);
        yield return Animate(2.5f, k => SetFade(1f - Smooth(k)));
        if (fadeRenderer != null) Destroy(fadeRenderer.gameObject);
        enabled = false;
    }

    void PlaceInFrontOfUser()
    {
        Transform head = xrOrigin.Camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(xrOrigin.transform.forward, Vector3.up);
        pivot.SetPositionAndRotation(head.position, Quaternion.LookRotation(forward.normalized, Vector3.up));
    }

    // ------------------------------------------------------------------ every frame

    void Update()
    {
        if (finished) return;
        if (!leaving)
            board.transform.localPosition = boardPosition + Vector3.up * (Mathf.Sin(Time.time * 0.8f) * 0.02f);

        if (hands == null || !hands.running) hands = FindRunningHandSubsystem();

        bool hover = false;
        if (hands != null)
        {
            hover |= UpdateHand(hands.leftHand, left, -1);
            hover |= UpdateHand(hands.rightHand, right, +1);
        }
        else
        {
            left.ray.enabled = right.ray.enabled = false;
        }
        hovering = hover;

        if (ready && !leaving)
        {
            float pulse = 1f + 0.03f * Mathf.Sin(Time.time * 3f) + (hovering ? 0.07f : 0f);
            button.localScale = Vector3.one * pulse;
            buttonImage.color = Color.Lerp(buttonImage.color, hovering ? buttonHoverColor : buttonColor, Time.deltaTime * 10f);

            // Testing in the Editor without a headset
            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) Press();
        }
    }

    /// <summary>Pointer, pinch and poke for one hand. Returns true when it points at the button.</summary>
    bool UpdateHand(XRHand hand, HandState state, int side)
    {
        if (leaving || !hand.isTracked ||
            !TryJoint(hand, XRHandJointID.ThumbTip, out Vector3 thumbTip) ||
            !TryJoint(hand, XRHandJointID.IndexTip, out Vector3 indexTip) ||
            !TryJoint(hand, XRHandJointID.IndexProximal, out Vector3 knuckle))
        {
            state.ray.enabled = false;
            state.pinching = false;
            return false;
        }

        // Pointer from an estimated shoulder through the index knuckle (like the Quest system pointer)
        Transform head = xrOrigin.Camera.transform;
        Vector3 up = xrOrigin.transform.up;
        Vector3 flatRight = Vector3.ProjectOnPlane(head.right, up).normalized;
        Vector3 shoulder = head.position - up * 0.18f + flatRight * (0.17f * side);
        Vector3 dir = (knuckle - shoulder).normalized;
        Vector3 origin = Vector3.Lerp(knuckle, (thumbTip + indexTip) * 0.5f, 0.5f);

        bool onButton = false;
        Vector3 end = origin + dir * 4f;
        if (ready && button.gameObject.activeInHierarchy)
        {
            var plane = new Plane(button.forward, button.position);
            var ray = new Ray(origin, dir);
            if (plane.Raycast(ray, out float distance))
            {
                Vector3 hit = ray.GetPoint(distance);
                if (InsideButton(hit, 25f)) { onButton = true; end = hit; }
            }
            // Poking the button with the index finger also works
            if (Mathf.Abs(plane.GetDistanceToPoint(indexTip)) < 0.03f && InsideButton(indexTip, 10f)) Press();
        }

        state.ray.enabled = true;
        state.ray.SetPosition(0, origin);
        state.ray.SetPosition(1, end);
        Color c = onButton ? rayOnButtonColor : rayColor;
        state.ray.startColor = new Color(c.r, c.g, c.b, 0.8f);
        state.ray.endColor = new Color(c.r, c.g, c.b, onButton ? 0.8f : 0f);

        float pinchDistance = Vector3.Distance(thumbTip, indexTip);
        if (!state.pinching && pinchDistance < pinchStart)
        {
            state.pinching = true;
            if (onButton) Press();
        }
        else if (state.pinching && pinchDistance > pinchEnd)
        {
            state.pinching = false;
        }
        return onButton;
    }

    bool InsideButton(Vector3 world, float padding)
    {
        Vector3 local = button.InverseTransformPoint(world);
        Rect r = button.rect;
        r.xMin -= padding; r.xMax += padding; r.yMin -= padding; r.yMax += padding;
        return r.Contains(new Vector2(local.x, local.y));
    }

    // ------------------------------------------------------------------ helpers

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

    void SpawnHandModel(GameObject prefab)
    {
        if (prefab == null || xrOrigin == null) return;
        GameObject hand = Instantiate(prefab, TrackingSpace(), false);
        introHands.Add(hand);
        if (handMaterial == null) return;
        foreach (Renderer r in hand.GetComponentsInChildren<Renderer>(true))
        {
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = handMaterial;
            r.sharedMaterials = mats;
        }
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

    /// <summary>A small black sphere around the head, seen from inside, used to fade in and out.</summary>
    void CreateFade()
    {
        if (fadeMaterial == null || xrOrigin == null) return;
        GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        s.name = "Fade";
        Destroy(s.GetComponent<Collider>());
        s.transform.SetParent(xrOrigin.Camera.transform, false);
        s.transform.localScale = Vector3.one * 0.6f;
        fadeRenderer = s.GetComponent<Renderer>();
        fadeInstance = new Material(fadeMaterial);
        fadeRenderer.sharedMaterial = fadeInstance;
        fadeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void SetFade(float alpha)
    {
        if (fadeInstance == null) return;
        fadeInstance.SetColor("_BaseColor", new Color(0f, 0f, 0f, alpha));
        fadeRenderer.enabled = alpha > 0.001f;
    }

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
