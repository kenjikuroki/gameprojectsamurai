using UnityEngine;

/// <summary>
/// 手裏剣プロジェクタイル。
/// ガードでは防げない。パリィすると跳ね返って地面に落ちる。
/// </summary>
public class ShurikenProjectile : MonoBehaviour
{
    [Header("移動")]
    [Tooltip("飛行速度（units/s）")]
    [SerializeField] private float speed     = 6f;
    [Tooltip("回転速度（度/s）。0で回転なし")]
    [SerializeField] private float spinSpeed = 180f;
    [Tooltip("最大生存時間（秒）")]
    [SerializeField] private float lifetime  = 3f;
    [Tooltip("当たり判定半径")]
    [SerializeField] private float hitRadius = 0.5f;

    [Header("高さ")]
    [Tooltip("スポーン位置からのY方向オフセット（正=上、負=下）")]
    [SerializeField] private float heightOffset  = 0f;
    [Tooltip("飛行中の上下速度（正=上昇、負=下降、0=水平）")]
    [SerializeField] private float verticalSpeed = 0f;

    [Header("パリィ跳ね返し")]
    [Tooltip("パリィ時の上方向への初速")]
    [SerializeField] private float bounceUpSpeed   = 4f;
    [Tooltip("跳ね返し後の重力加速度")]
    [SerializeField] private float deflectGravity  = 12f;
    [Tooltip("跳ね返し後、スポーンY座標よりこの値だけ下に落ちたら消える")]
    [SerializeField] private float destroyBelowSpawnY = 2f;

    [Header("見た目")]
    [Tooltip("表示サイズの倍率（1=等倍、3=3倍など）")]
    [SerializeField] private float scale = 3f;

    private float      direction;
    private float      elapsed;
    private bool       hitDealt;
    private bool       isDeflected;
    private float      spawnY;
    private PlayerMove playerMove;
    private IDamageable playerDamageable;
    private Transform  playerTransform;

    void Awake()
    {
        transform.localScale = Vector3.one * scale;

        // Rigidbody2D を Kinematic にして物理演算の干渉を完全に止める
        var rb = GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.isKinematic    = true;
            rb.gravityScale   = 0f;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
        }
    }

    /// <summary>生成直後に EnemyAI から呼ぶ</summary>
    public void Init(float dir, Transform player)
    {
        direction       = dir;
        playerTransform = player;
        if (player != null)
        {
            playerDamageable = player.GetComponent<IDamageable>();
            playerMove       = player.GetComponent<PlayerMove>();
        }

        transform.position += new Vector3(0f, heightOffset, 0f);
        spawnY = transform.position.y;

        var sr = GetComponent<SpriteRenderer>();
        if (dir < 0f && sr != null) sr.flipX = true;
    }

    void Update()
    {
        elapsed += Time.deltaTime;
        if (elapsed >= lifetime) { Destroy(gameObject); return; }

        // 跳ね返し後は重力を加算
        if (isDeflected)
        {
            verticalSpeed -= deflectGravity * Time.deltaTime;
            // スポーンY より十分下に落ちたら消える
            if (transform.position.y < spawnY - destroyBelowSpawnY)
            {
                Destroy(gameObject);
                return;
            }
        }

        // 移動
        transform.position += new Vector3(
            direction * speed * Time.deltaTime,
            verticalSpeed * Time.deltaTime,
            0f);

        // 回転
        transform.Rotate(0f, 0f, direction * spinSpeed * Time.deltaTime);

        // ヒット判定（跳ね返し後はプレイヤーへの判定をしない）
        if (!hitDealt && !isDeflected && playerTransform != null)
        {
            float dx = Mathf.Abs(transform.position.x - playerTransform.position.x);
            float dy = Mathf.Abs(transform.position.y - playerTransform.position.y);
            if (dx < hitRadius && dy < 1.2f)
            {
                hitDealt = true;

                if (playerMove != null && playerMove.IsParrying)
                {
                    // パリィ成功：跳ね返す
                    Deflect();
                }
                else
                {
                    // ガードは無効・ダメージを与える
                    if (playerMove != null)
                        playerMove.TakeUnblockableDamage(1);
                    else
                        playerDamageable?.TakeDamage(1);
                    Destroy(gameObject);
                }
            }
        }
    }

    void Deflect()
    {
        isDeflected   = true;
        direction     = -direction;          // 反転
        verticalSpeed = bounceUpSpeed;       // 上へ跳ねる
        speed        *= 0.6f;               // 少し減速

        // スプライト反転
        var sr = GetComponent<SpriteRenderer>();
        if (sr != null) sr.flipX = !sr.flipX;

        Debug.Log("[Shuriken] パリィで跳ね返された！");
    }
}
