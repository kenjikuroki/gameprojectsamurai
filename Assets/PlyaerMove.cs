using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;

public class PlayerMove : MonoBehaviour, IDamageable, IAttacker, IGuardStamina
{
    public float StaminaRatio  => guardStaminaMax > 0 ? guardStamina / guardStaminaMax : 0f;
    public bool  IsGuardBroken => guardBroken;

    // ---- IAttacker ----
    public bool IsAttacking => comboStep > 0;
    public bool IsAtHitMoment
    {
        get
        {
            if (comboStep == 0 || anim == null) return false;
            var info = anim.GetCurrentAnimatorStateInfo(0);
            if (!info.IsName("Attack" + comboStep)) return false;
            float t = info.normalizedTime % 1f;
            return t >= hitMomentStart && t <= hitMomentEnd;
        }
    }

    private bool IsInAttackVulnerableWindow
    {
        get
        {
            if (IsDead || comboStep == 0 || anim == null) return false;
            var info = anim.GetCurrentAnimatorStateInfo(0);
            if (!info.IsName("Attack" + comboStep)) return false;

            float start = Mathf.Clamp01(Mathf.Min(attackVulnerableStart, attackVulnerableEnd));
            float end   = Mathf.Clamp01(Mathf.Max(attackVulnerableStart, attackVulnerableEnd));
            float t     = info.normalizedTime % 1f;
            return t >= start && t <= end;
        }
    }
    public void OnParried()
    {
        // コンボ継続はキャンセル、ダメージもブロック
        // ただし攻撃アニメは止めない（最後まで再生させる）
        attackWasParried  = true;
        comboQueued       = false;
        parryCounterReady = false;
        if (rb != null) rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);

        // ガードゲージを50%減らす
        guardStamina -= guardStaminaMax * 0.5f;
        Debug.Log($"★ プレーヤーパリィされた！ ゲージ残量={guardStamina:F1}/{guardStaminaMax:F1}");

        if (guardStamina <= 0f)
        {
            // ゲージ0 → ガードブレイク（Hurt アニメに切り替えるため攻撃キャンセル）
            guardStamina     = 0f;
            attackWasParried = false;
            comboStep        = 0;
            lastHitComboStep = -1;
            comboStarted     = false;
            comboStuckTimer  = 0f;
            if (anim != null) { anim.SetInteger(ComboHash, 0); }
            StartCoroutine(GuardBreak());
        }
        // ゲージ残存 → 攻撃アニメはそのまま再生（HandleCombo がアニメ終了を検知）
    }

    [SerializeField] private float parriedStaggerDuration = 1f;
    [SerializeField] private float parryWhiffDuration    = 0.4f;
    private float staggerTimer;
    private float parryWhiffTimer;
    public bool IsStaggered => staggerTimer > 0f;
    public bool IsParryWhiff => parryWhiffTimer > 0f;

    [Header("移動")]
    public float speed = 5f;

    [Header("連撃")]
    [SerializeField] private float comboWindowStart = 0.55f;

    [Header("対戦相手")]
    public Transform opponent;

    [Header("パリィ")]
    // パリィはアニメ再生中に敵攻撃が当たると成功（タイミング予測型）

    [Header("攻撃判定")]
    [SerializeField] private float hitRange       = 2.6f;

    [Header("攻撃タイミング")]
    [Tooltip("ダメージが発生するアニメ進行度（大きいほどモーションが見えてから当たる）")]
    [SerializeField] private float hitTiming      = 0.6f;
    [Tooltip("オートガード/パリィ窓の開始")]
    [SerializeField] private float hitMomentStart = 0.5f;
    [Tooltip("オートガード/パリィ窓の終了")]
    [SerializeField] private float hitMomentEnd   = 0.85f;
    [Tooltip("攻撃終わりにガード不能になる開始タイミング（0〜1）")]
    [Range(0f, 1f)]
    [SerializeField] private float attackVulnerableStart = 0.85f;
    [Tooltip("攻撃終わりにガード不能になる終了タイミング（0〜1）")]
    [Range(0f, 1f)]
    [SerializeField] private float attackVulnerableEnd   = 0.99f;
    [Tooltip("ON にすると、攻撃が通る隙の間だけキャラ全体を赤色表示します")]
    [SerializeField] private bool debugShowVulnerableWindow = false;

    // ---- HP ----
    private int hp = 1;
    public bool IsDead => hp <= 0;

    /// <summary>シーン全体で参照可能なプレーヤー死亡フラグ（参照なしで敵から確認できる）</summary>
    public static bool PlayerIsDead { get; private set; }

    // ---- ガードスタミナ ----
    [Header("ガードスタミナ")]
    [SerializeField] private float guardStaminaMax          = 5f;
    [SerializeField] private float guardRecoveryRate        = 1f;   // 毎秒回復量
    [SerializeField] private float guardBreakStaggerDuration = 1f;  // ブレイク硬直秒数
    [Tooltip("ガードアニメ終了時に最終フレームで静止する時間（秒）")]
    [SerializeField] private float guardLingerTime           = 0.25f;
    [Tooltip("ガードブレイク時の静止時間（秒）。この間は行動不可。")]
    [Range(0f, 3f)]
    [SerializeField] private float guardBreakFreezeTime      = 1.0f;
    [Tooltip("ガード時の小さなノックバック速度（0=なし）")]
    [SerializeField] private float guardKnockbackForce            = 1.8f;
    private float guardKnockbackTimer          = 0f;
    private bool  guardKnockbackCheckedThisHit = false;
    private float guardStamina;
    private bool  guardBroken;
    private bool      prevGuardHeld    = false;
    private bool      isGuardLingering = false;
    private Coroutine _guardLingerCo   = null;

    // ---- コンポーネント ----
    private Rigidbody2D    rb;
    private Animator       anim;
    private SpriteRenderer sr;
    private Color          originalSpriteColor = Color.white;
    private IAttacker      opponentAttacker;
    private IDamageable    opponentDamageable;

    // ---- 向き ----
    private bool facingRight = true;
    /// <summary>プレーヤーが右を向いているか（敵が参照できる）</summary>
    public bool FacingRight => facingRight;

    [Header("振り向きディレイ")]
    [Tooltip("敵を倒してから次の敵に振り向くまでの秒数")]
    [SerializeField] private float facingSwitchDelay = 0.6f;
    private float facingSwitchTimer = 0f;  // タイマー中は次の敵を取得しない
    private bool  opponentWasAlive  = false;

    // ---- ガード／パリィ状態 ----
    private bool guardHeld;
    private bool isParrying;
    private bool parrySuccessHandled;
    private bool parryStateEntered;

    // ---- 攻撃 ----
    private int   comboStep;
    private bool  comboQueued;
    private int   lastHitComboStep = -1;
    private bool  attackWasParried = false; // パリィされた攻撃はダメージ無効・アニメは続行
    private bool  parryCounterReady;
    private bool  comboStarted;
    private float comboStuckTimer;

    // ---- フェイント ----
    private bool isFeinting;

    // ---- カメラエフェクト ----
    private CameraParryEffect cameraEffect;

    // ---- パリィエフェクト ----
    [Header("パリィエフェクト")]
    [Tooltip("SpriteEffectPlayer をアタッチした Prefab（パリィ成功時に生成）")]
    [SerializeField] private GameObject parryEffectPrefab;

    // ---- Animator ハッシュ ----
    private static readonly int SpeedHash    = Animator.StringToHash("Speed");
    private static readonly int ComboHash    = Animator.StringToHash("AttackCombo");
    private static readonly int GuardHash    = Animator.StringToHash("Guard");
    private static readonly int RunSpeedHash = Animator.StringToHash("RunSpeedMult");
    private static readonly int FeintHash    = Animator.StringToHash("Feint");
    private static readonly int DeadHash     = Animator.StringToHash("Dead");
    private static readonly int HurtHash     = Animator.StringToHash("Hurt");
    private static readonly int ParryHash    = Animator.StringToHash("Parry");

    // ---- 外部公開 ----
    public bool IsGuarding     => guardHeld && !isFeinting && parryWhiffTimer <= 0f && !IsInAttackVulnerableWindow;
    public bool IsAttackingNow => comboStep > 0;
    public bool IsParrying     => isParrying;
    public bool IsFeinting     => isFeinting;

    [Header("リスタート")]
    [SerializeField] private float restartDelay = 2.5f;

    /// <summary>ガードを無視するダメージ（手裏剣など飛び道具用）</summary>
    public void TakeUnblockableDamage(int amount)
    {
        if (IsDead) return;
        if (guardBroken) { hp = 0; StartCoroutine(HurtThenDie()); return; }
        hp -= amount;
        Debug.Log($"プレーヤー被弾（ガード無効）！ HP={hp}");
        if (hp <= 0) StartCoroutine(HurtThenDie());
    }

    // IDamageable
    public void TakeDamage(int amount)
    {
        if (IsDead) return;

        // スタガー中／パリィ空振り中は即死
        if (staggerTimer > 0f || parryWhiffTimer > 0f)
        {
            hp = 0;
            StartCoroutine(HurtThenDie());
            return;
        }

        // ガードブレイク硬直中に被弾 → 即死
        if (guardBroken)
        {
            hp = 0;
            StartCoroutine(HurtThenDie());
            return;
        }

        // ガード中 → スタミナ消費。ただし攻撃終わりの隙はガード不能。
        if (!IsInAttackVulnerableWindow && IsGuarding)
        {
            guardStamina -= amount;
            Debug.Log($"ガード！ スタミナ={guardStamina}");
            if (guardStamina <= 0f)
            {
                guardStamina = 0f;
                StartCoroutine(GuardBreak());
            }
            return;
        }

        hp -= amount;
        Debug.Log($"プレーヤー被弾！ HP={hp}");
        if (hp <= 0) StartCoroutine(HurtThenDie());
    }

    IEnumerator GuardBreak()
    {
        guardBroken = true;
        guardHeld   = false;
        StopGuardLinger();                             // 余韻中なら即解除
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        if (anim != null)
        {
            anim.speed = 1f;                           // 速度必ずリセット
            anim.SetBool(GuardHash, false);
            anim.SetTrigger(HurtHash);
        }
        Debug.Log("ガードブレイク！ 硬直中...");

        // Hurt ステートに入るまで待つ（タイムアウト 0.3s）
        float waitHurt = 0.3f;
        while (waitHurt > 0f && (anim == null || !anim.GetCurrentAnimatorStateInfo(0).IsName("Hurt")))
        {
            waitHurt -= Time.unscaledDeltaTime;
            yield return null;
        }

        // Hurt アニメを 0.5s 以内に再生し終わる速度で再生
        if (anim != null)
        {
            float clipLen = anim.GetCurrentAnimatorStateInfo(0).length;
            anim.speed = Mathf.Max(0.01f, clipLen / Mathf.Min(guardBreakStaggerDuration, 0.5f));
        }

        // 最終フレームまで待つ
        yield return new WaitUntil(() =>
            anim == null || anim.GetCurrentAnimatorStateInfo(0).normalizedTime >= 0.99f);

        // ── 静止フェーズ（この間は行動不可・ガード不可）──
        if (anim != null) anim.speed = 0f;
        float freezeSec = Mathf.Clamp(guardBreakFreezeTime, 0f, 3f);
        Debug.Log($"[GuardBreak] 静止 {freezeSec:F1}s 開始");
        yield return new WaitForSecondsRealtime(freezeSec);

        // 復帰
        if (anim != null)
        {
            anim.speed = 1f;
            anim.CrossFade("Idle", 0.1f, 0);
        }
        guardBroken  = false;
        guardStamina = guardStaminaMax;
        Debug.Log("[GuardBreak] 復帰");
    }

    // ガードアニメ最終フレーム静止 → アイドルへ戻す
    IEnumerator GuardLinger()
    {
        isGuardLingering = true;
        if (anim != null) anim.speed = 0f;
        yield return new WaitForSecondsRealtime(guardLingerTime);
        if (anim != null)
        {
            anim.speed = 1f;
            anim.SetBool(GuardHash, false);
            anim.CrossFade("Idle", 0.15f, 0);
        }
        isGuardLingering = false;
        _guardLingerCo   = null;
    }

    // 余韻コルーチンを強制停止してアニメ速度を戻す
    void StopGuardLinger()
    {
        if (_guardLingerCo != null)
        {
            StopCoroutine(_guardLingerCo);
            _guardLingerCo = null;
        }
        isGuardLingering = false;
        if (anim != null) anim.speed = 1f;
    }

    IEnumerator HurtThenDie()
    {
        // ★ 死亡確定処理（全経路で最初に実行）
        PlayerIsDead = true;
        // 全敵のプレーヤー参照をクリア → enemy.player == null → EnemyAI.Update() が即 return
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
            e.player = null;

        if (anim != null) anim.speed = 1f; // スタガー中のスロー/フリーズを即解除
        staggerTimer    = 0f;
        parryWhiffTimer = 0f;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        if (anim != null)
        {
            anim.SetBool(GuardHash,    false);
            anim.SetInteger(ComboHash, 0);
            anim.SetTrigger(HurtHash);
        }
        // Hurt アニメが終わるのを待つ
        yield return new WaitUntil(() =>
            anim == null ||
            anim.GetCurrentAnimatorStateInfo(0).IsName("Hurt") == false ||
            anim.GetCurrentAnimatorStateInfo(0).normalizedTime >= 0.9f);
        yield return new WaitForSeconds(0.1f);

        // 死亡前の足元Y座標を記録（これが地面の高さ）
        float feetY = GetComponent<Collider2D>() is Collider2D c ? c.bounds.min.y : transform.position.y;

        WideColliderForDeath();
        rb.isKinematic = true;
        foreach (var col in GetComponents<Collider2D>()) col.isTrigger = true;
        if (anim != null) anim.SetBool(DeadHash, true);
        Debug.Log("★ プレーヤー死亡！");

        // 死亡アニメ中ずっとスプライト底辺を地面に追従
        StartCoroutine(PinSpriteBottomToGround(feetY));

        yield return new WaitForSeconds(restartDelay);
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // =========================================================
    void Start()
    {
        PlayerIsDead = false; // シーン再開時にリセット
        rb           = GetComponent<Rigidbody2D>();
        anim         = GetComponent<Animator>();
        sr           = GetComponent<SpriteRenderer>();
        if (sr != null) originalSpriteColor = sr.color;
        cameraEffect  = Camera.main?.GetComponent<CameraParryEffect>();
        guardStamina  = guardStaminaMax;
        if (GetComponent<GuardStaminaGauge>() == null) gameObject.AddComponent<GuardStaminaGauge>();
        if (opponent == null)
        {
            var enemy = FindFirstObjectByType<EnemyAI>();
            if (enemy != null) opponent = enemy.transform;
        }
    }

    void Update()
    {
        if (IsDead) return;

        // ガードブレイク硬直中は操作不能
        if (guardBroken)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            return;
        }

        if (staggerTimer > 0f)
        {
            staggerTimer -= Time.deltaTime;
            if (staggerTimer <= 0f && anim != null)
                anim.speed = 1f; // speed が何であれ必ずリセット
        }
        if (parryWhiffTimer > 0f) parryWhiffTimer -= Time.deltaTime;

        // ガードスタミナ回復（ガード中・ブレイク中以外）
        if (!guardHeld && guardStamina < guardStaminaMax)
            guardStamina = Mathf.Min(guardStaminaMax, guardStamina + guardRecoveryRate * Time.deltaTime);

        CacheOpponent();

        var kb  = Keyboard.current;
        var gp  = Gamepad.current;

        // ---- 移動入力（キーボード or 左スティック or 十字キー）----
        float h = 0f;
        if (kb != null)
        {
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)  h = -1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h =  1f;
        }
        if (gp != null)
        {
            float stickX = gp.leftStick.x.ReadValue();
            if (Mathf.Abs(stickX) > 0.3f) h = Mathf.Sign(stickX);
            if (gp.dpad.left.isPressed)  h = -1f;
            if (gp.dpad.right.isPressed) h =  1f;
        }

        // ---- ボタン入力（キーボード or Xbox コントローラー）----
        bool attackPressed = (kb != null && kb.jKey.wasPressedThisFrame)
                           || (gp != null && gp.buttonWest.wasPressedThisFrame);
        bool parryPressed  = (kb != null && kb.kKey.wasPressedThisFrame)
                           || (gp != null && gp.buttonNorth.wasPressedThisFrame);
        bool feintPressed  = (kb != null && kb.lKey.wasPressedThisFrame)
                           || (gp != null && gp.buttonSouth.wasPressedThisFrame);

        // スタガー中は全操作不能
        if (staggerTimer > 0f)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            UpdateAnimator(0f);
            return;
        }

        if (parryPressed)  TryParry();
        if (attackPressed) TryAttack();
        if (feintPressed)  TryFeint();

        HandleParry();   // パリィ判定＆終了検知

        // パリィ中はオートガード無効（自分で選択した行動優先）
        guardHeld = isParrying ? false : ShouldAutoGuard();

        // ガードノックバック：ヒット瞬間に1回だけ発生
        bool oppAtHitNow = opponentAttacker != null && opponentAttacker.IsAtHitMoment;
        if (!oppAtHitNow) guardKnockbackCheckedThisHit = false;
        if (guardHeld && oppAtHitNow && !guardKnockbackCheckedThisHit && guardKnockbackForce > 0f && opponent != null)
        {
            guardKnockbackCheckedThisHit = true;
            float dir = transform.position.x > opponent.position.x ? 1f : -1f;
            rb.linearVelocity   = new Vector2(dir * guardKnockbackForce, rb.linearVelocity.y);
            guardKnockbackTimer = 0.15f;
        }

        HandleCombo();
        HandleFeint();
        UpdateFacing(h);
        Move(h);
        UpdateAnimator(h);
    }

    void LateUpdate()
    {
        UpdateVulnerableDebugVisual();
    }

    void UpdateVulnerableDebugVisual()
    {
        if (sr == null) return;
        sr.color = debugShowVulnerableWindow && IsInAttackVulnerableWindow
            ? Color.red
            : originalSpriteColor;
    }

    // =========================================================
    //  パリィ開始（K を押した瞬間にアニメ再生）
    // =========================================================
    void TryParry()
    {
        if (comboStep > 0) return;
        if (isParrying)    return;
        if (isFeinting)    return;

        isParrying          = true;
        parrySuccessHandled = false;
        parryStateEntered   = false;
        if (anim != null) anim.SetTrigger(ParryHash);
    }

    // =========================================================
    //  パリィ判定（アニメ中に敵攻撃が来たら成功）
    // =========================================================
    void HandleParry()
    {
        if (!isParrying || anim == null) return;

        var info = anim.GetCurrentAnimatorStateInfo(0);

        if (info.IsName("Parry"))
        {
            parryStateEntered = true;

            // パリィアニメ再生中に「敵の打突タイミング（IsAtHitMoment）」が来たら成功。
            // IsAttacking（comboStep>0）ではなく IsAtHitMoment を使うことで、
            // アニメーションが視覚的に見える打撃瞬間だけに限定する。
            float parryDist = opponent != null ? Mathf.Abs(opponent.position.x - transform.position.x) : float.MaxValue;
            if (!parrySuccessHandled && opponentAttacker != null && opponentAttacker.IsAtHitMoment && parryDist <= hitRange)
            {
                parrySuccessHandled = true;
                opponentAttacker.OnParried();
                parryCounterReady = true;
                Debug.Log("★ パリィ成功！（敵攻撃hitMoment中）");

                // パリィエフェクトをプレイヤーと敵の中間点に生成
                if (parryEffectPrefab != null)
                {
                    Vector3 effectPos = opponent != null
                        ? (transform.position + opponent.position) * 0.5f
                        : transform.position;
                    effectPos.z = 0f;
                    var effect = Instantiate(parryEffectPrefab, effectPos, Quaternion.identity);
                    effect.transform.localScale = parryEffectPrefab.transform.localScale * 5f;
                }
            }

            // Parry クリップが最後まで再生されたら終了
            if (info.normalizedTime >= 0.95f)
            {
                isParrying = false;
                if (!parrySuccessHandled) parryWhiffTimer = parryWhiffDuration;
            }
        }
        else if (parryStateEntered)
        {
            // 一度 Parry に入った後に抜けた → 終了
            isParrying = false;
            if (!parrySuccessHandled) parryWhiffTimer = parryWhiffDuration;
        }
        // まだ Parry ステートに遷移していない場合は待機
    }

    // =========================================================
    //  オートガード判定（パリィ中は無効）
    // =========================================================
    bool ShouldAutoGuard()
    {
        if (staggerTimer > 0f)               return false;
        if (parryWhiffTimer > 0f)            return false;
        if (guardBroken)                     return false;
        if (isParrying)                      return false;
        if (opponentAttacker == null)        return false;
        if (!opponentAttacker.IsAtHitMoment) return false;
        if (comboStep > 0)                   return false;
        // 実際に射程内にいるときのみ（範囲外の攻撃にはガードアニメを出さない）
        if (opponent != null)
        {
            float dist = Mathf.Abs(opponent.position.x - transform.position.x);
            if (dist > hitRange) return false;
        }
        return true;
    }

    // =========================================================
    //  向き更新
    // =========================================================
    void UpdateFacing(float h)
    {
        bool alive = IsOpponentAlive();

        // opponent が死んだ瞬間にタイマーをスタート
        if (opponentWasAlive && !alive)
            facingSwitchTimer = facingSwitchDelay;

        opponentWasAlive = alive;

        // タイマーカウントダウン
        if (facingSwitchTimer > 0f)
            facingSwitchTimer -= Time.deltaTime;

        // opponent が死んでいて、かつタイマーが切れたら次の敵を取得
        if (!alive && facingSwitchTimer <= 0f)
            opponent = FindNearestAliveEnemy();

        Transform liveOpp = IsOpponentAlive() ? opponent : null;
        if (liveOpp != null)
            facingRight = liveOpp.position.x > transform.position.x;
        else
        {
            if (h > 0f) facingRight = true;
            if (h < 0f) facingRight = false;
        }
        if (sr != null) sr.flipX = !facingRight;
    }

    bool IsOpponentAlive()
    {
        if (opponent == null) return false;
        var enemy = opponent.GetComponent<EnemyAI>();
        return enemy != null && !enemy.IsDead;
    }

    Transform FindNearestAliveEnemy()
    {
        EnemyAI best = null;
        float bestDist = float.MaxValue;
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
        {
            if (e == null || e.IsDead) continue;
            float d = Mathf.Abs(e.transform.position.x - transform.position.x);
            if (d < bestDist) { bestDist = d; best = e; }
        }
        return best != null ? best.transform : null;
    }

    // =========================================================
    //  アニメーター更新
    // =========================================================
    void UpdateAnimator(float h)
    {
        if (anim == null) return;

        // 攻撃・フェイント・パリィ中は移動アニメを出さない
        if (comboStep > 0 || isFeinting || isParrying)
        {
            StopGuardLinger();  // 余韻中なら即キャンセルして行動アニメへ
            anim.SetFloat(SpeedHash, 0f);
            anim.SetBool(GuardHash, false);
            prevGuardHeld = false;
            return;
        }

        if (guardHeld)
        {
            anim.SetBool(GuardHash, true);
            anim.SetFloat(SpeedHash, 0f);
            anim.SetFloat(RunSpeedHash, 1f);

            if (!prevGuardHeld)
            {
                // ガード開始（余韻中でも再度ガードが来たら即リスタート）
                StopGuardLinger();
                anim.speed = 1f;
            }
            else
            {
                // ガード継続中：最終フレームに達したら停止（ループ防止）
                var gInfo = anim.GetCurrentAnimatorStateInfo(0);
                if (gInfo.IsName("Guard") && gInfo.normalizedTime >= 0.95f)
                    anim.speed = 0f;
            }

            prevGuardHeld = true;
            return;
        }

        // ガード解除の瞬間：最終フレーム静止してからアイドルへ
        if (prevGuardHeld)
        {
            prevGuardHeld = false;
            _guardLingerCo = StartCoroutine(GuardLinger());
            return;
        }

        anim.SetFloat(SpeedHash, Mathf.Abs(h));
        if (opponent != null && h != 0f)
        {
            bool movingForward = (h > 0f) == facingRight;
            anim.SetFloat(RunSpeedHash, movingForward ? 1f : -1f);
        }
        else
        {
            anim.SetFloat(RunSpeedHash, 1f);
        }
    }

    // =========================================================
    //  フェイント
    // =========================================================
    void TryFeint()
    {
        if (comboStep > 0) return;
        if (guardHeld)     return;
        if (isFeinting)    return;

        isFeinting = true;
        if (anim != null) anim.SetTrigger(FeintHash);
    }

    void HandleFeint()
    {
        if (!isFeinting || anim == null) return;
        var info = anim.GetCurrentAnimatorStateInfo(0);
        if (!info.IsName("Feint")) isFeinting = false;
    }

    // =========================================================
    //  移動
    // =========================================================
    void Move(float h)
    {
        if (guardKnockbackTimer > 0f) guardKnockbackTimer -= Time.deltaTime;

        if (comboStep > 0 || isFeinting || isParrying)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            return;
        }

        // ノックバックタイマー中はガード中でも速度を維持
        if (guardHeld && guardKnockbackTimer > 0f) return;

        if (guardHeld && h != 0f)
        {
            // ガード中でも後退は許可（前進は不可）
            bool movingBackward = opponent != null && ((h > 0f) != facingRight);
            float vx = movingBackward ? h * speed * 0.6f : 0f;
            rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
            return;
        }

        bool movingBack = opponent != null && ((h > 0f) != facingRight);
        float vel = guardHeld ? 0f : h * speed * (movingBack ? 0.5f : 1f);
        rb.linearVelocity = new Vector2(vel, rb.linearVelocity.y);
    }

    // =========================================================
    //  攻撃
    // =========================================================
    void TryAttack()
    {
        if (guardHeld)  return;
        if (isFeinting) return;

        // パリィカウンター：アタック3を直接発動（連撃不可）
        if (parryCounterReady && comboStep == 0)
        {
            parryCounterReady = false;
            isParrying        = false;
            parryStateEntered = false;
            comboStep         = 3;
            comboQueued       = false;
            lastHitComboStep  = -1;
            comboStuckTimer   = 0f;
            comboStarted      = false;
            if (anim != null)
            {
                anim.SetInteger(ComboHash, 3);
                anim.CrossFade("Attack3", 0f, 0); // 強制遷移
            }
            return;
        }

        if (comboStep == 0)
        {
            comboStep    = 1;
            comboQueued  = false;
            comboStarted = false;
            if (anim != null) anim.SetInteger(ComboHash, 1);
        }
        else if (comboStep < 3 && !comboQueued)
        {
            comboQueued = true;
        }
    }

    // =========================================================
    //  連撃管理 + ヒット判定
    // =========================================================
    void HandleCombo()
    {
        if (comboStep == 0 || anim == null) return;

        AnimatorStateInfo info = anim.GetCurrentAnimatorStateInfo(0);
        if (!info.IsName("Attack" + comboStep))
        {
            if (comboStarted)
            {
                // Attack ステートに入った後に抜けた → 終了判定
                if (info.IsName("Idle") || info.IsName("Run") || info.IsName("Backstep"))
                {
                    comboStep = 0; comboQueued = false; lastHitComboStep = -1;
                    comboStarted = false; comboStuckTimer = 0f;
                    anim.SetInteger(ComboHash, 0);
                }
                else
                {
                    comboStuckTimer += Time.deltaTime;
                    if (comboStuckTimer > 0.3f)
                    {
                        comboStep = 0; comboQueued = false; lastHitComboStep = -1;
                        comboStarted = false; comboStuckTimer = 0f;
                        anim.SetInteger(ComboHash, 0);
                    }
                }
            }
            // comboStarted=false ならまだ遷移待ち → 何もしない
            return;
        }
        comboStarted    = true;
        comboStuckTimer = 0f;

        float t = info.normalizedTime;

        // ヒット判定（hitTiming = Inspector で調整可能）
        if (comboStep != lastHitComboStep && t >= hitTiming)
        {
            lastHitComboStep = comboStep;
            TryDealDamage();
        }

        if (comboQueued && t >= comboWindowStart && comboStep < 3)
        {
            comboStep++;
            comboQueued = false;
            anim.SetInteger(ComboHash, comboStep);
            return;
        }

        if (t >= 0.99f)
        {
            comboStep        = 0;
            comboQueued      = false;
            lastHitComboStep = -1;
            attackWasParried = false; // アニメ終了でフラグクリア
            comboStarted     = false;
            comboStuckTimer  = 0f;
            anim.SetInteger(ComboHash, 0);
        }
    }

    void TryDealDamage()
    {
        if (attackWasParried) { Debug.Log("[TryDealDamage] パリィ済みのため無効"); return; }
        if (opponent == null) return;
        float dist = Mathf.Abs(opponent.position.x - transform.position.x);
        if (dist > hitRange) return;
        // 相打ち：相手もヒット瞬間なら双方無効（後出しが遅い側は IsAtHitMoment=false で被弾）
        if (opponentAttacker != null && opponentAttacker.IsAtHitMoment)
        {
            Debug.Log("★ 相打ち（プレーヤー側）！");
            return;
        }
        opponentDamageable?.TakeDamage(1);
    }

    // =========================================================
    //  内部ユーティリティ
    // =========================================================
    void WideColliderForDeath()
    {
        var box = GetComponent<BoxCollider2D>();
        if (box != null) { box.size = new Vector2(box.size.y * 2f, box.size.y); return; }
        var cap = GetComponent<CapsuleCollider2D>();
        if (cap != null) cap.size = new Vector2(cap.size.y * 2f, cap.size.y);
    }

    IEnumerator PinSpriteBottomToGround(float groundY)
    {
        // 死亡アニメ中、毎フレームスプライトの底辺を地面に合わせる
        while (true)
        {
            if (sr != null && sr.sprite != null)
            {
                float spriteBotY = sr.bounds.min.y;
                float delta = groundY - spriteBotY;
                if (Mathf.Abs(delta) > 0.001f)
                    transform.position += new Vector3(0f, delta, 0f);
            }
            yield return null;
        }
    }

    void CacheOpponent()
    {
        if (opponent != null)
        {
            opponentAttacker   = opponent.GetComponent<IAttacker>();
            opponentDamageable = opponent.GetComponent<IDamageable>();
        }
        else
        {
            opponentAttacker   = null;
            opponentDamageable = null;
        }
    }

}
