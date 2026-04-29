using UnityEngine;

/// <summary>
/// カメラの移動量に parallaxFactor を掛けてスクロールする。
/// 0 = 完全固定（空など）、1 = カメラと同速（地面）
/// </summary>
public class ParallaxLayer : MonoBehaviour
{
    [Tooltip("0=動かない(最奥)  1=カメラと同速(地面)")]
    [Range(0f, 1f)]
    public float parallaxFactor = 0.2f;

    [Tooltip("横方向だけスクロール（縦固定）")]
    public bool horizontalOnly = true;

    private Camera  cam;
    private Vector3 lastCamPos;
    private float   spriteWidth;

    void Start()
    {
        cam        = Camera.main;
        lastCamPos = cam.transform.position;

        // タイリング用：スプライトの横幅を取得
        var sr = GetComponent<SpriteRenderer>();
        if (sr != null && sr.sprite != null)
            spriteWidth = sr.bounds.size.x;
    }

    void LateUpdate()
    {
        Vector3 delta = cam.transform.position - lastCamPos;
        lastCamPos = cam.transform.position;

        float dx = delta.x * parallaxFactor;
        float dy = horizontalOnly ? 0f : delta.y * parallaxFactor;
        transform.position += new Vector3(dx, dy, 0f);

        // 横タイリング：スプライトがカメラ外に出たら折り返す
        if (spriteWidth > 0.1f)
        {
            float camX  = cam.transform.position.x;
            float diffX = transform.position.x - camX;
            if (Mathf.Abs(diffX) >= spriteWidth)
                transform.position += new Vector3(
                    -Mathf.Sign(diffX) * spriteWidth, 0f, 0f);
        }
    }
}
