using System.Collections;
using UnityEngine;

/// <summary>
/// 指定したスプライト配列をコマ送りで再生し、終了後に自動削除する。
/// Prefab に SpriteRenderer と一緒にアタッチして使う。
/// </summary>
public class SpriteEffectPlayer : MonoBehaviour
{
    [Tooltip("再生するスプライト（順番に表示）")]
    [SerializeField] private Sprite[] frames;

    [Tooltip("再生FPS")]
    [SerializeField] private float fps = 12f;

    [Tooltip("再生終了後に自動削除するか")]
    [SerializeField] private bool destroyOnFinish = true;

    private SpriteRenderer sr;

    void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();
        // エフェクトは描画順を最前面に
        sr.sortingOrder = 10;
    }

    void Start()
    {
        if (frames == null || frames.Length == 0)
        {
            if (destroyOnFinish) Destroy(gameObject);
            return;
        }
        StartCoroutine(Play());
    }

    IEnumerator Play()
    {
        float delay = fps > 0f ? 1f / fps : 1f / 12f;
        foreach (var frame in frames)
        {
            sr.sprite = frame;
            yield return new WaitForSeconds(delay);
        }
        if (destroyOnFinish) Destroy(gameObject);
    }
}
