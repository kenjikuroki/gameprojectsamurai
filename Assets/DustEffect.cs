using UnityEngine;

/// <summary>
/// 生成後、指定秒数で自動削除するダストエフェクト用コンポーネント。
/// Samurai2SpecialSetup が作成する DustEffect プレハブにアタッチされる。
/// </summary>
public class DustEffect : MonoBehaviour
{
    [SerializeField] private float lifetime = 0.6f;
    void Start() => Destroy(gameObject, lifetime);
}
