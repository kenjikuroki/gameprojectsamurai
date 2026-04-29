using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(SpriteRenderer))]
public class PlayerController : MonoBehaviour
{
    [SerializeField] private float speed = 5f;
    // 連撃受付ウィンドウ: アニメーションのこの割合以降にボタン入力を受け付ける (0〜1)
    [SerializeField] private float comboWindowStart = 0.6f;

    private Rigidbody2D rb;
    private Animator anim;
    private SpriteRenderer sr;

    private Vector2 moveInput;
    private bool guardHeld;

    private int comboStep;          // 0=なし, 1=攻撃1, 2=攻撃2, 3=攻撃3
    private bool comboQueued;       // 次の連撃がキューされているか
    private bool comboJustAdvanced; // 連撃遷移直後の1フレームをスキップするフラグ

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int ComboHash = Animator.StringToHash("AttackCombo");
    private static readonly int GuardHash = Animator.StringToHash("Guard");

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        anim = GetComponent<Animator>();
        sr = GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        HandleCombo();
        UpdateAnimator();
        Move();
    }

    void HandleCombo()
    {
        if (comboStep == 0) return;

        // 連撃遷移直後の1フレームはスキップ（アニメーター遷移待ち）
        if (comboJustAdvanced)
        {
            comboJustAdvanced = false;
            return;
        }

        AnimatorStateInfo info = anim.GetCurrentAnimatorStateInfo(0);
        bool inAttack = info.IsName("Attack1") || info.IsName("Attack2") || info.IsName("Attack3");
        if (!inAttack) return;

        float t = info.normalizedTime;

        // 連撃ウィンドウ内かつキューあり → 次の連撃へ進む
        if (t >= comboWindowStart && comboQueued && comboStep < 3)
        {
            comboStep++;
            comboQueued = false;
            comboJustAdvanced = true;
            anim.SetInteger(ComboHash, comboStep);
            return;
        }

        // アニメーション終了 → 攻撃状態を解除
        if (t >= 0.99f)
        {
            comboStep = 0;
            comboQueued = false;
            anim.SetInteger(ComboHash, 0);
        }
    }

    void UpdateAnimator()
    {
        anim.SetFloat(SpeedHash, Mathf.Abs(moveInput.x));
        anim.SetBool(GuardHash, guardHeld);
    }

    void Move()
    {
        bool blocked = comboStep > 0 || guardHeld;
        float vx = blocked ? 0f : moveInput.x * speed;
        // Unity 6: linearVelocity / 旧バージョン: velocity
#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
#else
        rb.velocity = new Vector2(vx, rb.velocity.y);
#endif

        if (!blocked && moveInput.x != 0f)
            sr.flipX = moveInput.x < 0f;
    }

    // ---- Input System コールバック（PlayerInputコンポーネント経由） ----

    public void OnMove(InputAction.CallbackContext ctx)
    {
        moveInput = ctx.ReadValue<Vector2>();
    }

    public void OnAttack(InputAction.CallbackContext ctx)
    {
        if (!ctx.started || guardHeld) return;

        if (comboStep == 0)
        {
            comboStep = 1;
            comboQueued = false;
            comboJustAdvanced = false;
            anim.SetInteger(ComboHash, 1);
        }
        else if (comboStep < 3)
        {
            comboQueued = true;
        }
    }

    public void OnGuard(InputAction.CallbackContext ctx)
    {
        guardHeld = ctx.ReadValueAsButton();
        if (guardHeld && comboStep > 0)
        {
            // ガードで攻撃をキャンセル
            comboStep = 0;
            comboQueued = false;
            anim.SetInteger(ComboHash, 0);
        }
    }
}
