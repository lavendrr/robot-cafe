using UnityEngine;
using UnityEngine.VFX;

// Drives one spout's pour VFX. The stream is a world-space height window [BottomY, TopY] plus a
// 0..1 Flow (thickness); the VFX graph only clips and scales to those, so all motion lives here.
// On Begin the lower edge falls from the spout to the liquid surface; on End the upper edge
// detaches and falls after it, and the stream hides once the two meet.
[RequireComponent(typeof(VisualEffect))]
public class PourStream : MonoBehaviour
{
    [Header("Motion")]
    [Tooltip("Speed the fuel leaves the spout, in m/s. Both falling edges start at this speed.")]
    [SerializeField]
    private float exitSpeed = 0.4f;
    [Tooltip("Downward acceleration of the falling edges, in m/s^2. Lower than 9.81 reads slower and softer.")]
    [SerializeField]
    private float gravity = 9.81f;
    [Tooltip("How far below the liquid surface the stream is clipped, hiding the seam under the ripples.")]
    [SerializeField]
    private float surfaceSink = 0.005f;

    [Header("Flow")]
    [Tooltip("Flow the stream starts at when the lever is pulled (a thin trickle).")]
    [Range(0f, 1f)]
    [SerializeField]
    private float trickleFlow = 0.15f;
    [Tooltip("Seconds to ramp from trickleFlow to a full pour.")]
    [SerializeField]
    private float rampInTime = 0.35f;
    [Tooltip("Flow the tail thins toward while it falls after release.")]
    [Range(0f, 1f)]
    [SerializeField]
    private float tailFlow = 0.35f;
    [Tooltip("Seconds to thin from a full pour to tailFlow after release.")]
    [SerializeField]
    private float rampOutTime = 0.15f;

    // Must match the exposed property names in VFX_pour
    static readonly int TopYID = Shader.PropertyToID("TopY");
    static readonly int BottomYID = Shader.PropertyToID("BottomY");
    static readonly int FlowID = Shader.PropertyToID("Flow");
    // Position is a struct type, so VFX Graph exposes its value under "<name>_position"
    static readonly int ImpactPositionID = Shader.PropertyToID("ImpactPosition_position");
    static readonly int SplashingID = Shader.PropertyToID("Splashing");
    static readonly int FuelColorID = Shader.PropertyToID("FuelColor");
    static readonly int SurfaceColorID = Shader.PropertyToID("SurfaceColor");

    private VisualEffect vfx;
    // Tracked while attached; cleared on End so the tail falls to where the surface was
    private Liquid liquid;
    // Linear colour of the fuel being poured; the surface falls back to it while the cup is empty
    private Color fuelColor;

    private bool active;     // a stream is visible (pouring, or its tail still falling)
    private bool attached;   // the lever is held; the upper edge is pinned to the spout
    private bool landed;     // the lower edge has reached the surface
    private bool paused;

    private float topY;
    private float bottomY;
    private float topSpeed;
    private float bottomSpeed;
    private float flow;
    private float surfaceY;

    private void Awake()
    {
        vfx = GetComponent<VisualEffect>();
        Hide();
    }

    private void Start()
    {
        StateManager.Instance.OnGamePausedChanged += OnGamePausedChanged;
    }

    private void OnDestroy()
    {
        if (StateManager.Instance != null)
        {
            StateManager.Instance.OnGamePausedChanged -= OnGamePausedChanged;
        }
    }

    private void OnGamePausedChanged(bool gamePaused)
    {
        paused = gamePaused;
        vfx.pause = gamePaused;
    }

    // Starts a stream of `fuel` from the spout into `target`. Restarts from the spout if a tail is still falling.
    public void Begin(Liquid target, IngredientData fuel)
    {
        // VFX Graph colours are linear; convert like Liquid.SetLayers so the stream matches the cup
        fuelColor = fuel.sliderColor.linear;
        vfx.SetVector4(FuelColorID, fuelColor);

        liquid = target;
        surfaceY = target.SurfaceWorldY;
        active = true;
        attached = true;
        landed = false;
        topY = bottomY = transform.position.y;
        bottomSpeed = exitSpeed;
        flow = trickleFlow;
    }

    // Cuts the stream off at the spout; the tail falls into the cup, then the stream hides.
    public void End()
    {
        if (!attached) return;
        attached = false;
        topSpeed = exitSpeed;
        // The cup becomes grabbable once the pour stops, so stop following it
        liquid = null;
    }

    private void LateUpdate()
    {
        if (!active || paused) return;

        float dt = Time.deltaTime;
        if (liquid != null)
        {
            surfaceY = liquid.SurfaceWorldY;
            // The surface shows the cup's top band, which isn't always the fuel being poured
            vfx.SetVector4(SurfaceColorID, liquid.HasLayers ? liquid.TopLayerColor : fuelColor);
        }
        float floorY = surfaceY - surfaceSink;

        // Lower edge: falls from the spout until it meets the surface, then rides it as it rises
        if (!landed)
        {
            bottomSpeed += gravity * dt;
            bottomY -= bottomSpeed * dt;
            landed = bottomY <= floorY;
        }
        if (landed)
        {
            bottomY = floorY;
        }

        // Upper edge: pinned to the spout while the lever is held, then falls after the stream
        if (attached)
        {
            topY = transform.position.y;
            flow = Mathf.MoveTowards(flow, 1f, dt * (1f - trickleFlow) / Mathf.Max(rampInTime, 1e-4f));
        }
        else
        {
            topSpeed += gravity * dt;
            topY -= topSpeed * dt;
            flow = Mathf.MoveTowards(flow, tailFlow, dt * (1f - tailFlow) / Mathf.Max(rampOutTime, 1e-4f));

            if (topY <= bottomY)
            {
                Hide();
                return;
            }
        }

        Push();
    }

    private void Push()
    {
        Vector3 spout = transform.position;
        vfx.SetFloat(TopYID, topY);
        vfx.SetFloat(BottomYID, bottomY);
        vfx.SetFloat(FlowID, flow);
        vfx.SetVector3(ImpactPositionID, new Vector3(spout.x, surfaceY, spout.z));
        vfx.SetBool(SplashingID, landed);
    }

    private void Hide()
    {
        active = false;
        attached = false;
        landed = false;
        liquid = null;
        flow = 0f;
        topY = bottomY = transform.position.y;
        Push();
    }
}