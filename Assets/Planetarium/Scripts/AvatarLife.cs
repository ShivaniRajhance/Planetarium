using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Brings the avatar to life without any animation files:
///  - relaxed standing pose (arms down, soft hands) instead of the T-pose,
///  - gentle breathing and a little sway,
///  - she turns her head to look at him,
///  - she waves when he comes close.
/// Works on any Humanoid avatar (needs an Animator with a Humanoid Avatar on the same object).
/// The numbers below are "muscle" values from -1 to 1; tweak them in the Inspector while playing.
/// </summary>
[RequireComponent(typeof(Animator))]
public class AvatarLife : MonoBehaviour
{
    [Header("Size")]
    [Tooltip("Her height in metres (0 = keep the model's own size). He sees the world at his real height.")]
    public float height = 1.6f;

    [Header("Who she looks at (empty = the player's camera)")]
    public Transform lookTarget;

    [Header("Standing pose")]
    [Range(-1f, 1f)] public float armsDown = -0.6f;
    [Range(-1f, 1f)] public float armsForward = 0.15f;
    [Range(-1f, 1f)] public float elbowsStraight = 0.85f;
    [Range(-1f, 1f)] public float fingersStraight = 0.35f;

    [Header("Breathing")]
    public float breathsPerMinute = 14f;
    [Range(0f, 0.2f)] public float breathAmount = 0.06f;

    [Header("Looking at him")]
    public float lookWithinDistance = 15f;
    [Range(0f, 1f)] public float headTurnStrength = 0.8f;

    [Header("Waving")]
    public float waveWhenCloserThan = 6.5f;
    public float waveSeconds = 4.5f;
    public float waveAgainAfterSeconds = 12f;
    [Range(-1f, 1f)] public float waveArmUp = 1f;
    [Range(-1f, 1f)] public float waveArmForward = 0.1f;
    [Range(-1f, 1f)] public float waveElbow = 0.55f;
    [Range(0f, 1f)] public float waveSwing = 0.18f;
    public float wavesPerSecond = 1.6f;

    [Header("Kneeling with the ring (driven by Proposal)")]
    [Range(0f, 1f)] public float kneel;      // 0 = standing, 1 = on one knee
    [Range(0f, 1f)] public float present;    // 0 = arms relaxed, 1 = holding the ring out
    [System.NonSerialized] public bool allowWave = true;

    [Header("Kneel pose (left leg in front, right knee on the ground)")]
    public float kneelDrop = 0.45f;
    [Range(-1f, 1f)] public float frontThigh = 0.6f;
    [Range(-1f, 1f)] public float frontKnee = -0.55f;
    [Range(-1f, 1f)] public float backThigh = -0.15f;
    [Range(-1f, 1f)] public float backKnee = -0.75f;
    [Range(-1f, 1f)] public float backFoot = 0.4f;
    [Range(-1f, 1f)] public float kneelLean = 0.15f;

    [Header("Holding the ring out (right hand)")]
    [Range(-1f, 1f)] public float ringArmUp = -0.1f;
    [Range(-1f, 1f)] public float ringArmForward = 0.7f;
    [Range(-1f, 1f)] public float ringElbow = 0.35f;
    [Range(-1f, 1f)] public float ringForearmTwist = 0f;
    [Range(-1f, 1f)] public float restHandOnKneeUp = -0.45f;
    [Range(-1f, 1f)] public float restHandOnKneeForward = 0.45f;

    Animator animator;
    float fullScale = 1f;

    /// <summary>True once she is at her full size (she grows in from 0 during the sparkle entrance).</summary>
    public bool FullyGrown => transform.lossyScale.y > fullScale * 0.9f;
    HumanPoseHandler handler;
    HumanPose pose;
    Vector3 bodyPosition;
    Quaternion bodyRotation;
    float[] restMuscles;
    float lookYaw, lookPitch, waveWeight, waveStart = -999f, lastWave = -999f;

    int armDownL, armDownR, armFrontL, armFrontR, forearmL, forearmR, handInOutR,
        chest, spine, spineSide, headTurn, headNod, neckTurn, neckNod,
        thighL, thighR, kneeL, kneeR, footR, twistR;
    int[] fingerL, fingerR;

    // Awake (not Start): runs when the scene loads, while she is still full size, so the pose is read correctly
    void Awake()
    {
        animator = GetComponent<Animator>();
        if (height > 0.5f)
        {
            float measured = MeasureHeight();
            if (measured > 0.1f) transform.localScale *= height / measured;
        }
        fullScale = transform.lossyScale.y;   // Awake runs at scene load, while she is full size
        if (animator.avatar == null || !animator.avatar.isHuman)
        {
            Debug.LogWarning("[AvatarLife] The avatar is not Humanoid, so it can't be posed.", this);
            enabled = false;
            return;
        }
        handler = new HumanPoseHandler(animator.avatar, transform);
        handler.GetHumanPose(ref pose);
        bodyPosition = pose.bodyPosition;
        bodyRotation = pose.bodyRotation;
        restMuscles = (float[])pose.muscles.Clone();

        armDownL = M("Left Arm Down-Up"); armDownR = M("Right Arm Down-Up");
        armFrontL = M("Left Arm Front-Back"); armFrontR = M("Right Arm Front-Back");
        forearmL = M("Left Forearm Stretch"); forearmR = M("Right Forearm Stretch");
        handInOutR = M("Right Hand In-Out");
        chest = M("Chest Front-Back"); spine = M("Spine Front-Back"); spineSide = M("Spine Left-Right");
        headTurn = M("Head Turn Left-Right"); headNod = M("Head Nod Down-Up");
        neckTurn = M("Neck Turn Left-Right"); neckNod = M("Neck Nod Down-Up");
        fingerL = Fingers("Left"); fingerR = Fingers("Right");
        thighL = M("Left Upper Leg Front-Back"); thighR = M("Right Upper Leg Front-Back");
        kneeL = M("Left Lower Leg Stretch"); kneeR = M("Right Lower Leg Stretch");
        footR = M("Right Foot Up-Down"); twistR = M("Right Forearm Twist In-Out");
    }

    float MeasureHeight()
    {
        var renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0f;
        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        return b.size.y;
    }

    static int M(string name) => System.Array.IndexOf(HumanTrait.MuscleName, name);

    static int[] Fingers(string side)
    {
        var list = new System.Collections.Generic.List<int>();
        foreach (string f in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
            for (int j = 1; j <= 3; j++)
            {
                int i = M($"{side} {f} {j} Stretched");
                if (i >= 0) list.Add(i);
            }
        return list.ToArray();
    }

    void LateUpdate()
    {
        if (handler == null) return;
        if (lookTarget == null)
        {
            // the headset camera (Camera.main can be a different camera in this project)
            XROrigin origin = FindFirstObjectByType<XROrigin>();
            if (origin != null && origin.Camera != null) lookTarget = origin.Camera.transform;
            else if (Camera.main != null) lookTarget = Camera.main.transform;
        }

        float[] m = (float[])restMuscles.Clone();
        float t = Time.time;

        // Relaxed standing
        Set(m, armDownL, armsDown); Set(m, armDownR, armsDown);
        Set(m, armFrontL, armsForward); Set(m, armFrontR, armsForward);
        Set(m, forearmL, elbowsStraight); Set(m, forearmR, elbowsStraight);
        foreach (int i in fingerL) Set(m, i, fingersStraight);
        foreach (int i in fingerR) Set(m, i, fingersStraight);

        // Breathing and a little sway
        float breath = Mathf.Sin(t * breathsPerMinute / 60f * Mathf.PI * 2f);
        Add(m, chest, breath * breathAmount);
        Add(m, spine, breath * breathAmount * 0.4f);
        Add(m, spineSide, Mathf.Sin(t * 0.35f) * 0.03f);

        // Look at him
        float targetYaw = 0f, targetPitch = 0f, distance = float.MaxValue;
        if (lookTarget != null)
        {
            Vector3 local = transform.InverseTransformPoint(lookTarget.position);
            // real-world distance (local space is wrong while she grows in from size 0)
            distance = FullyGrown ? Vector3.Distance(transform.position, lookTarget.position) : float.MaxValue;
            Vector3 fromHead = local - Vector3.up * 1.5f;
            if (distance < lookWithinDistance && fromHead.z > 0f)
            {
                targetYaw = Mathf.Clamp(Mathf.Atan2(fromHead.x, fromHead.z) * Mathf.Rad2Deg / 70f, -1f, 1f);
                targetPitch = Mathf.Clamp(Mathf.Atan2(fromHead.y, new Vector2(fromHead.x, fromHead.z).magnitude) * Mathf.Rad2Deg / 45f, -1f, 1f);
            }
        }
        lookYaw = Mathf.Lerp(lookYaw, targetYaw * headTurnStrength, Time.deltaTime * 3f);
        lookPitch = Mathf.Lerp(lookPitch, targetPitch * headTurnStrength, Time.deltaTime * 3f);
        Add(m, headTurn, lookYaw * 0.6f); Add(m, neckTurn, lookYaw * 0.4f);
        Add(m, headNod, lookPitch * 0.6f); Add(m, neckNod, lookPitch * 0.4f);

        // Wave when he comes close
        if (allowWave && kneel < 0.01f && distance < waveWhenCloserThan && t - lastWave > waveAgainAfterSeconds)
        {
            waveStart = t;
            lastWave = t;
        }
        bool waving = t - waveStart < waveSeconds && kneel < 0.01f;
        waveWeight = Mathf.MoveTowards(waveWeight, waving ? 1f : 0f, Time.deltaTime * 2.5f);
        if (waveWeight > 0f)
        {
            float w = Smooth(waveWeight);
            // arm raised high, swinging side to side from the shoulder, open hand
            float swing = Mathf.Sin(t * wavesPerSecond * Mathf.PI * 2f);
            Blend(m, armDownR, waveArmUp, w);
            Blend(m, armFrontR, waveArmForward + swing * waveSwing, w);
            Blend(m, forearmR, waveElbow, w);
            Blend(m, handInOutR, swing * 0.5f, w);
            foreach (int i in fingerR) Blend(m, i, 1f, w);
        }

        // On one knee
        if (kneel > 0f)
        {
            float k = Smooth(kneel);
            Blend(m, thighL, frontThigh, k);
            Blend(m, kneeL, frontKnee, k);
            Blend(m, thighR, backThigh, k);
            Blend(m, kneeR, backKnee, k);
            Blend(m, footR, backFoot, k);
            Add(m, spine, kneelLean * k);
        }
        // Holding the ring out with the right hand, left hand resting on the knee
        if (present > 0f)
        {
            float p = Smooth(present);
            Blend(m, armDownR, ringArmUp, p);
            Blend(m, armFrontR, ringArmForward, p);
            Blend(m, forearmR, ringElbow, p);
            Blend(m, twistR, ringForearmTwist, p);
            Blend(m, armDownL, restHandOnKneeUp, p);
            Blend(m, armFrontL, restHandOnKneeForward, p);
        }

        pose.bodyPosition = bodyPosition - Vector3.up * (kneelDrop * Smooth(kneel));
        pose.bodyRotation = bodyRotation;
        pose.muscles = m;
        handler.SetHumanPose(ref pose);
    }

    static void Set(float[] m, int i, float v) { if (i >= 0) m[i] = v; }
    static void Add(float[] m, int i, float v) { if (i >= 0) m[i] = Mathf.Clamp(m[i] + v, -1f, 1f); }
    static void Blend(float[] m, int i, float v, float w) { if (i >= 0) m[i] = Mathf.Lerp(m[i], v, w); }
    static float Smooth(float x) => x * x * (3f - 2f * x);

    void OnDestroy() => handler?.Dispose();
}
