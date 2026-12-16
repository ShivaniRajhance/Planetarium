using System.Collections;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// The proposal: when he comes close, she goes down on one knee, brings a ring box forward
/// in her right hand, the lid opens (a silver ring band with a soft glow), hearts float up
/// and your voice plays.
///
/// Add your recording to "Voice" (drag the audio file from the Project window onto it).
/// Testing without the headset: press K in Play mode to start it.
/// Needs AvatarLife on the same object (it does the posing).
/// </summary>
[RequireComponent(typeof(AvatarLife))]
[DefaultExecutionOrder(100)]   // after AvatarLife, so the ring follows her hand in the final pose
public class Proposal : MonoBehaviour
{
    [Header("Your voice")]
    [Tooltip("Drag your audio file here")]
    public AudioClip voice;
    [Range(0f, 1f)] public float voiceVolume = 1f;
    [Tooltip("Seconds after the box opens before your voice starts")]
    public float delayBeforeVoice = 0.8f;

    [Header("Ending message (floats above her head after your voice)")]
    public string endMessage = "You may take off the headset";
    [Tooltip("Seconds after your voice ends before the message appears")]
    public float endMessageDelay = 1f;
    [Tooltip("How high above her head it floats (metres)")]
    public float endMessageHeight = 0.55f;

    [Header("When it starts")]
    [Tooltip("Starts when he is closer than this (metres)")]
    public float startWhenCloserThan = 1.8f;
    public float kneelSeconds = 1.8f;

    [Header("Look")]
    public Texture2D heartTexture;
    public Material sparkleMaterial;
    public Color boxColor = new Color(0.5f, 0.03f, 0.12f);
    [Tooltip("Where the box sits relative to her right hand (right, up, forward, metres)")]
    public Vector3 boxOffset = new Vector3(0f, 0.03f, 0.07f);

    [Header("Box size (centimetres)")]
    [Range(4f, 12f)] public float boxWidth = 7f;
    [Range(2f, 8f)] public float boxBaseHeight = 4f;
    [Tooltip("Must be tall enough to cover the ring (it sits about 2 cm above the cushion)")]
    [Range(2f, 6f)] public float boxLidHeight = 3f;

    [Header("The ring: a silver band (you can change these while playing)")]
    public Color ringColor = new Color(0.86f, 0.88f, 0.92f);
    [Tooltip("How shiny / mirror-like the silver is (lower = softer)")]
    [Range(0f, 1f)] public float ringShine = 0.7f;
    [Tooltip("A soft glow of the ring itself (0 = none)")]
    [Range(0f, 1f)] public float ringGlow = 0.1f;
    [Tooltip("The small light that shines on the ring when the box opens")]
    [Range(0f, 2f)] public float ringLightIntensity = 0.3f;
    [Tooltip("Little sparkles around the ring (0 = none)")]
    [Range(0f, 30f)] public float sparklesPerSecond = 4f;

    AvatarLife life;
    Animator animator;
    Transform viewer, rightHand;
    Transform box, lidHinge;
    Transform endPanel, headBone;
    ParticleSystem gemSparkle, hearts;
    Light gemLight;
    Material ringMat;
    AudioSource voiceSource;
    bool started;

    void Start()
    {
        life = GetComponent<AvatarLife>();
        animator = GetComponent<Animator>();
        if (animator != null && animator.isHuman) rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

        BuildRingBox();
        box.gameObject.SetActive(false);
        hearts = BuildHearts();

        voiceSource = gameObject.AddComponent<AudioSource>();
        voiceSource.playOnAwake = false;
        voiceSource.spatialBlend = 1f;        // comes from her
        voiceSource.minDistance = 1.5f;
        voiceSource.maxDistance = 15f;
        voiceSource.rolloffMode = AudioRolloffMode.Linear;
    }

    void Update()
    {
        if (started) return;
        if (viewer == null)
        {
            XROrigin origin = FindFirstObjectByType<XROrigin>();
            if (origin != null && origin.Camera != null) viewer = origin.Camera.transform;
        }

        bool testKey = Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame;
        bool close = false;
        // only once she has fully appeared (she grows in from size 0 during the sparkle entrance)
        if (viewer != null && life.FullyGrown)
        {
            Vector3 d = viewer.position - transform.position;      // real-world metres
            float vertical = Vector3.Dot(d, transform.up);
            float horizontal = (d - transform.up * vertical).magnitude;
            close = horizontal < startWhenCloserThan && Mathf.Abs(vertical) < 4f;
        }
        if (testKey || close) StartCoroutine(Propose());
    }

    void LateUpdate()
    {
        ApplyBrightness();
        PlaceEndMessage();
        if (box == null || !box.gameObject.activeSelf || rightHand == null) return;
        // keep the box in her hand, upright, opening towards him
        box.SetPositionAndRotation(
            rightHand.position + transform.right * boxOffset.x + transform.up * boxOffset.y + transform.forward * boxOffset.z,
            Quaternion.LookRotation(transform.forward, transform.up));
    }

    IEnumerator Propose()
    {
        started = true;
        life.allowWave = false;

        // down on one knee
        yield return Animate(kneelSeconds, k => life.kneel = k);
        yield return new WaitForSeconds(0.3f);

        // bring the hand forward, the box appears in it
        StartCoroutine(Animate(1.2f, k => life.present = k));
        yield return new WaitForSeconds(0.5f);
        box.localScale = Vector3.zero;
        box.gameObject.SetActive(true);
        yield return Animate(0.6f, k => box.localScale = Vector3.one * EaseOutBack(k));
        yield return new WaitForSeconds(0.4f);

        // open the lid: the ring sparkles
        yield return Animate(1.1f, k => lidHinge.localRotation = Quaternion.Euler(-110f * Smooth(k), 0f, 0f));
        gemSparkle.Play();
        gemLight.enabled = true;
        if (hearts != null) hearts.Play();

        yield return new WaitForSeconds(delayBeforeVoice);
        if (voice != null)
        {
            voiceSource.clip = voice;
            voiceSource.volume = voiceVolume;
            voiceSource.Play();
        }

        // after your voice: the ending message above her head
        yield return new WaitForSeconds((voice != null ? voice.length : 3f) + endMessageDelay);
        yield return ShowEndMessage();
    }

    IEnumerator ShowEndMessage()
    {
        if (string.IsNullOrEmpty(endMessage)) yield break;
        // same look as the Earth pop-up: copy it, keep the text, drop the buttons
        EarthVisit visit = FindFirstObjectByType<EarthVisit>(FindObjectsInactive.Include);
        if (visit == null || visit.popup == null) yield break;

        GameObject panel = Instantiate(visit.popup.gameObject);
        panel.name = "End Message";
        foreach (string button in new[] { "Yes Button", "Not Yet Button" })
        {
            Transform b = panel.transform.Find(button);
            if (b != null) Destroy(b.gameObject);
        }
        Transform question = panel.transform.Find("Question");
        if (question != null && question.TryGetComponent(out TMP_Text text))
        {
            text.text = endMessage;
            text.maxVisibleCharacters = 99999;
            RectTransform rt = text.rectTransform;
            rt.anchorMin = new Vector2(0.08f, 0.12f);
            rt.anchorMax = new Vector2(0.92f, 0.88f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        var group = panel.GetComponent<CanvasGroup>();
        Vector3 scale = Vector3.one * 0.001f;   // about 90 x 52 cm
        panel.transform.localScale = scale * 0.7f;
        if (group != null) group.alpha = 0f;
        if (animator != null && animator.isHuman) headBone = animator.GetBoneTransform(HumanBodyBones.Head);
        endPanel = panel.transform;
        PlaceEndMessage();
        panel.SetActive(true);

        yield return Animate(1.2f, k =>
        {
            if (group != null) group.alpha = Smooth(k);
            panel.transform.localScale = scale * Mathf.LerpUnclamped(0.7f, 1f, EaseOutBack(k));
        });
    }

    void PlaceEndMessage()
    {
        if (endPanel == null) return;
        Vector3 top = (headBone != null ? headBone.position : transform.position + transform.up * 1.2f)
                      + transform.up * (endMessageHeight + Mathf.Sin(Time.time * 0.8f) * 0.02f);
        endPanel.position = top;
        if (viewer != null)
            endPanel.rotation = Quaternion.LookRotation(top - viewer.position, transform.up);   // always facing him
    }

    void ApplyBrightness()
    {
        if (ringMat != null)
        {
            ringMat.SetColor("_BaseColor", ringColor);
            ringMat.SetFloat("_Smoothness", ringShine);
            ringMat.SetColor("_EmissionColor", ringColor * ringGlow);
            if (ringGlow > 0f) ringMat.EnableKeyword("_EMISSION"); else ringMat.DisableKeyword("_EMISSION");
        }
        if (gemLight != null) gemLight.intensity = ringLightIntensity;
        if (gemSparkle != null) { var e = gemSparkle.emission; e.rateOverTime = sparklesPerSecond; }
    }

    // ================================================================== the ring box (built in code)

    void BuildRingBox()
    {
        Material velvet = NewLit(boxColor, 0.15f, 0f);
        Material silver = ringMat = NewLit(ringColor, ringShine, 1f);
        Material satin = NewLit(new Color(0.95f, 0.92f, 0.9f), 0.4f, 0f);

        box = new GameObject("Ring Box").transform;
        box.SetParent(transform, false);

        float w = boxWidth * 0.01f, hb = boxBaseHeight * 0.01f, hl = boxLidHeight * 0.01f;

        // base with a soft cushion on top
        Cube("Base", box, new Vector3(0f, hb * 0.5f, 0f), new Vector3(w, hb, w), velvet);
        Cube("Cushion", box, new Vector3(0f, hb - 0.001f, 0f), new Vector3(w * 0.87f, 0.004f, w * 0.87f), satin);

        // lid hinged at the back (her side), opens upwards towards her
        lidHinge = new GameObject("Lid Hinge").transform;
        lidHinge.SetParent(box, false);
        lidHinge.localPosition = new Vector3(0f, hb, -w * 0.5f);
        Cube("Lid", lidHinge, new Vector3(0f, hl * 0.5f, w * 0.5f), new Vector3(w, hl, w), velvet);
        Cube("Lid Lining", lidHinge, new Vector3(0f, -0.0005f, w * 0.5f), new Vector3(w * 0.87f, 0.002f, w * 0.87f), satin);

        // a plain silver band, standing upright in the cushion with the circle facing him
        var ring = new GameObject("Ring");
        ring.transform.SetParent(box, false);
        // sunk into a slit in the cushion so its top stays well inside the closed lid
        const float ringOuter = 0.011f + 0.0022f;
        float ringRise = Mathf.Min(0.006f, hl - ringOuter - 0.003f);
        ring.transform.localPosition = new Vector3(0f, hb + ringRise, 0f);
        ring.transform.localScale = new Vector3(1f, 1f, 1.8f);   // flattened into a band about 8 mm wide
        ring.AddComponent<MeshFilter>().sharedMesh = Torus(0.011f, 0.0022f, 48, 16);
        ring.AddComponent<MeshRenderer>().sharedMaterial = silver;

        gemLight = new GameObject("Ring Light").AddComponent<Light>();
        gemLight.transform.SetParent(box, false);
        gemLight.transform.localPosition = new Vector3(0f, hb + hl + 0.02f, w);
        gemLight.type = LightType.Point;
        gemLight.color = new Color(0.95f, 0.97f, 1f);
        gemLight.intensity = 1.2f;
        gemLight.range = 0.6f;
        gemLight.shadows = LightShadows.None;
        gemLight.enabled = false;

        gemSparkle = BuildGemSparkle(ring.transform);
    }

    static void Cube(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = name;
        Destroy(c.GetComponent<Collider>());
        c.transform.SetParent(parent, false);
        c.transform.localPosition = pos;
        c.transform.localScale = size;
        var r = c.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    static Material NewLit(Color color, float smoothness, float metallic)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        return m;
    }

    /// <summary>A ring shape; the hole faces forward (+Z), so he sees the circle.</summary>
    static Mesh Torus(float radius, float thickness, int segments, int sides)
    {
        var verts = new Vector3[(segments + 1) * (sides + 1)];
        var normals = new Vector3[verts.Length];
        var tris = new int[segments * sides * 6];
        for (int i = 0; i <= segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            Vector3 centre = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius;
            Vector3 outward = centre.normalized;
            for (int j = 0; j <= sides; j++)
            {
                float b = j / (float)sides * Mathf.PI * 2f;
                Vector3 n = outward * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                verts[i * (sides + 1) + j] = centre + n * thickness;
                normals[i * (sides + 1) + j] = n;
            }
        }
        int t = 0;
        for (int i = 0; i < segments; i++)
            for (int j = 0; j < sides; j++)
            {
                int a0 = i * (sides + 1) + j, a1 = a0 + 1, b0 = a0 + sides + 1, b1 = b0 + 1;
                tris[t++] = a0; tris[t++] = b0; tris[t++] = a1;
                tris[t++] = a1; tris[t++] = b0; tris[t++] = b1;
            }
        var mesh = new Mesh { name = "Ring", vertices = verts, normals = normals, triangles = tris };
        mesh.RecalculateBounds();
        return mesh;
    }

    // ================================================================== particles

    ParticleSystem BuildGemSparkle(Transform gem)
    {
        var go = new GameObject("Ring Sparkle");
        go.transform.SetParent(gem.parent, false);
        go.transform.localPosition = gem.localPosition;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.05f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.012f);
        main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.8f, 0.9f, 1f));
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = ps.emission;
        emission.rateOverTime = sparklesPerSecond;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.013f;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparkleMaterial != null ? sparkleMaterial : ParticleMaterial(null, additive: true);
        return ps;
    }

    ParticleSystem BuildHearts()
    {
        var go = new GameObject("Floating Hearts");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0.3f, 0.6f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.45f, 0.65f), new Color(1f, 0.75f, 0.85f));
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.02f;   // drift upwards
        var emission = ps.emission;
        emission.rateOverTime = 6f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(2.2f, 0.2f, 1.6f);
        shape.rotation = new Vector3(-90f, 0f, 0f);   // emit upwards
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = ParticleMaterial(heartTexture, additive: false);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        return ps;
    }

    static Material ParticleMaterial(Texture texture, bool additive)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        if (texture != null) m.SetTexture("_BaseMap", texture);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = 3000;
        return m;
    }

    // ================================================================== helpers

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
