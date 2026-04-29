using UnityEngine;

// テスト用シンプル移動スクリプト
// PlayerController の代わりにこれだけ付けて動くか確認する
public class PlayerMoveSimple : MonoBehaviour
{
    public float speed = 5f;

    private Rigidbody2D rb;

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        if (rb == null)
            Debug.LogError("Rigidbody2D が見つかりません！");
        else
            Debug.Log("PlayerMoveSimple: 起動OK。A/D か 左右矢印キーで移動");
    }

    void Update()
    {
        float h = Input.GetAxisRaw("Horizontal");

#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = new Vector2(h * speed, rb.linearVelocity.y);
#else
        rb.velocity = new Vector2(h * speed, rb.velocity.y);
#endif
    }
}
