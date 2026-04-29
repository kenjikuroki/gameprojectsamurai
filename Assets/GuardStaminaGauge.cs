using UnityEngine;

[DisallowMultipleComponent]
public class GuardStaminaGauge : MonoBehaviour
{
    [SerializeField] private float headOffsetY  = 1.2f;
    [SerializeField] private float width        = 80f;
    [SerializeField] private float height       = 8f;
    [SerializeField] private float fadeSpeed    = 2f; // 満タン復帰後のフェードアウト速度

    private static readonly Color GaugeColor  = new Color(0.5f, 1f, 0.15f); // 黄緑
    private static readonly Color BrokenColor = Color.red;

    private IGuardStamina source;
    private SpriteRenderer sr;
    private float alpha = 0f;

    void Awake()
    {
        source = GetComponent<IGuardStamina>();
        sr     = GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        if (source == null) return;
        bool full = source.StaminaRatio >= 1f && !source.IsGuardBroken;
        // 満タン以外は即表示、満タンになったらフワッとフェードアウト
        if (!full) alpha = 1f;
        else       alpha = Mathf.MoveTowards(alpha, 0f, fadeSpeed * Time.deltaTime);
    }

    void OnGUI()
    {
        if (source == null || alpha <= 0f) return;
        var cam = Camera.main;
        if (cam == null) return;

        float topY = sr != null ? sr.bounds.max.y : transform.position.y + headOffsetY;
        Vector3 sp = cam.WorldToScreenPoint(new Vector3(transform.position.x, topY + 0.2f, 0f));
        if (sp.z < 0) return;

        float x = sp.x - width * 0.5f;
        float y = Screen.height - sp.y;

        float ratio = Mathf.Clamp01(source.StaminaRatio);
        Color bar   = source.IsGuardBroken ? BrokenColor : GaugeColor;

        // 背景
        GUI.color = new Color(0f, 0f, 0f, 0.55f * alpha);
        GUI.DrawTexture(new Rect(x - 1, y - 1, width + 2, height + 2), Texture2D.whiteTexture);

        // ゲージ本体
        GUI.color = new Color(bar.r, bar.g, bar.b, alpha);
        GUI.DrawTexture(new Rect(x, y, width * ratio, height), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
}
