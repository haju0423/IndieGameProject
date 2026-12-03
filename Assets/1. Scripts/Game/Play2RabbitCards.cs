using UnityEngine;
using UnityEngine.Rendering;

// These cards are a settled-hand display. They never enter the table's board or showdown lists.
internal sealed class Play2RabbitCards
{
    private const float Spacing = .111f;
    private const float CardScale = 1.18f;
    private const float FlipSeconds = .31f;
    private const float FlipGap = .09f;
    private static readonly Vector3 Row = new(0f, .013f, -.245f);
    private static readonly Quaternion FaceUp = Quaternion.Euler(-8f, 0f, 0f);
    private static readonly Quaternion FaceDown = Quaternion.Euler(0f, 0f, 180f);
    private static readonly Color BorderColor = new(.25f, .65f, .65f);
    private static readonly Color HoverColor = new(.49f, .88f, .85f);
    private readonly Transform table;
    private readonly CardVisual prefab;
    private readonly Material face;
    private Material plateMaterial;
    private Transform group;
    private CardVisual[] cards;
    private MeshRenderer[] fronts;
    private MeshRenderer border;
    private MaterialPropertyBlock tint;
    private float flipAt;
    private int sounded;
    private bool finished;
    internal bool Revealed { get; private set; }
    internal bool Visible
    {
        get => group != null && group.gameObject.activeSelf;
        set { if (group != null) group.gameObject.SetActive(value); }
    }
    internal Vector3 LabelPoint => group.TransformPoint(new Vector3(0f, .006f, -.09f));

    internal Play2RabbitCards(Transform table, CardVisual prefab, Material face)
    {
        this.table = table;
        this.prefab = prefab;
        this.face = face;
    }

    internal void Present(int count, int[] values, Quaternion facing, bool visible)
    {
        if (count <= 0)
        {
            Reset();
            return;
        }
        if (cards == null || cards.Length != count)
        {
            Reset();
            Create(count, facing);
        }
        Visible = visible;
        if (Revealed || values?.Length != count) return;
        Revealed = true;
        flipAt = Time.unscaledTime;
        for (int i = 0; i < count; i++) Play2TablePreview.SetCardValue(cards[i], values[i]);
    }

    internal bool Contains(Camera camera, Vector2 screen)
    {
        if (!Visible || Revealed || !camera.pixelRect.Contains(screen)) return false;
        Ray ray = camera.ScreenPointToRay(screen);
        foreach (var card in cards)
        {
            Transform pose = card.transform;
            var plane = new Plane(pose.up, pose.position);
            if (!plane.Raycast(ray, out float distance)) continue;
            Vector3 local = pose.InverseTransformPoint(ray.GetPoint(distance));
            if (Mathf.Abs(local.x) <= .047f && Mathf.Abs(local.z) <= .065f) return true;
        }
        return false;
    }

    internal void SetHover(bool hover)
    {
        if (border != null) Paint(border, hover ? HoverColor : BorderColor);
    }

    internal void Animate(System.Action flipSound)
    {
        if (!Revealed || !Visible || finished) return;
        float elapsed = Time.unscaledTime - flipAt;
        for (int i = 0; i < cards.Length; i++)
        {
            float t = Mathf.SmoothStep(0f, 1f, (elapsed - i * FlipGap) / FlipSeconds);
            Transform pose = cards[i].transform;
            pose.localRotation = Quaternion.Slerp(FaceDown, FaceUp, t);
            pose.localPosition = Rest(i) + Vector3.up * (.043f * Mathf.Sin(Mathf.PI * t));
            fronts[i].enabled = t >= .5f;
            if (t > 0f && i == sounded)
            {
                if (t < 1f) flipSound();
                sounded++;
            }
        }
        finished = elapsed >= FlipSeconds + (cards.Length - 1) * FlipGap;
    }

    internal void Reset()
    {
        if (group != null)
        {
            group.gameObject.SetActive(false);
            Object.Destroy(group.gameObject);
        }
        group = null;
        cards = null;
        Revealed = false;
        finished = false;
        sounded = 0;
    }

    internal void Dispose()
    {
        Reset();
        if (plateMaterial != null) Object.Destroy(plateMaterial);
    }

    private void Create(int count, Quaternion facing)
    {
        group = new GameObject("Rabbit Hunting Cards").transform;
        group.SetParent(table, false);
        group.SetLocalPositionAndRotation(facing * Row, facing);
        plateMaterial ??= new Material(Shader.Find("Universal Render Pipeline/Lit") ?? face.shader);
        tint ??= new MaterialPropertyBlock();
        float width = count * Spacing + .024f;
        border = Plate("Rabbit Tray Rim", new Vector3(width, .003f, .167f), 0f, BorderColor);
        Plate("Rabbit Tray Felt", new Vector3(width - .007f, .003f, .160f), .002f, new Color(.064f, .23f, .25f));
        cards = new CardVisual[count];
        fronts = new MeshRenderer[count];
        for (int i = 0; i < count; i++)
        {
            var card = cards[i] = Object.Instantiate(prefab, group);
            card.name = "Rabbit Card " + (i + 1);
            card.transform.SetLocalPositionAndRotation(Rest(i), FaceDown);
            card.transform.localScale = Vector3.one * CardScale;
            var front = fronts[i] = card.transform.Find("Front").GetComponent<MeshRenderer>();
            front.sharedMaterial = face;
            front.enabled = false;
        }
    }

    private Vector3 Rest(int index) => new((index - (cards.Length - 1) * .5f) * Spacing, .016f, 0f);

    private MeshRenderer Plate(string name, Vector3 size, float height, Color color)
    {
        var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plate.name = name;
        Object.Destroy(plate.GetComponent<Collider>());
        plate.transform.SetParent(group, false);
        plate.transform.localPosition = Vector3.up * height;
        plate.transform.localScale = size;
        var renderer = plate.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = plateMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        Paint(renderer, color);
        return renderer;
    }

    private void Paint(Renderer renderer, Color color)
    {
        tint.SetColor("_BaseColor", color);
        renderer.SetPropertyBlock(tint);
    }
}
