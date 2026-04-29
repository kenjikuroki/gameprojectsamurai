using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class EnemyAI : MonoBehaviour, IAttacker, IDamageable, IGuardStamina
{
    public float StaminaRatio  => guardStaminaMax > 0 ? guardStamina / guardStaminaMax : 0f;
    public bool  IsGuardBroken => guardBroken;

    [Header("参照")]
    public Transform player;

    [Header("移動")]
    public float speed       = 3f;
    public float attackRange = 1.8f;

    [Header("間合い（剣道的駆け引き）")]
    [SerializeField] private float idealDistMin    = 2.5f;  // 常時保ちたい最小距離（壁ではない）
    [SerializeField] private float idealDistMax    = 3.5f;  // 理想間合いの上限
    [SerializeField] private float farDistMax      = 5.5f;  // これを越えたら必ず追いかける
    [SerializeField] private float spacingSpeed    = 1.4f;
    [SerializeField] private float spacingChangeMin = 0.4f;
    [SerializeField] private float spacingChangeMax = 1.2f;
    [Tooltip("静止して見合う確率")]
    [SerializeField] private float holdProb        = 0.35f;
    [Tooltip("踏み込み（一気に詰める）確率")]
    [SerializeField] private float lungeProb       = 0.12f;
    [SerializeField] private float lungeSpeedMult  = 2.2f;
    [SerializeField] private float holdTimeMin     = 0.35f;
    [SerializeField] private float holdTimeMax     = 0.9f;
    [Header("攻撃前後の動き")]
    [Tooltip("攻撃直後に後退する距離感")]
    [SerializeField] private float postAttackRetreatTime = 0.5f;
    [Tooltip("攻撃間合い到達時に一瞬張り詰める秒数")]
    [SerializeField] private float tensionPauseMin = 0.12f;
    [SerializeField] private float tensionPauseMax = 0.3f;

    [Header("スプライト設定")]
    [SerializeField] private bool spriteDefaultFacingRight = false; // パンダは左向きデフォルト

    [Header("攻撃判定")]
    [SerializeField] private float hitRange = 2.6f;

    [Header("攻撃タイミング")]
    [Tooltip("ダメージが発生するアニメ進行度（0=開始, 1=終了）。大きくするほどモーションが見えてから当たる")]
    [SerializeField] private float hitTiming       = 0.6f;
    [Tooltip("オートガード/パリィ窓の開始（0〜1）。hitTiming より少し前に設定")]
    [SerializeField] private float hitMomentStart  = 0.5f;
    [Tooltip("オートガード/パリィ窓の終了（0〜1）")]
    [SerializeField] private float hitMomentEnd    = 0.85f;
    [Tooltip("攻撃終わりにガード不能になる開始タイミング（0〜1）")]
    [Range(0f, 1f)]
    [SerializeField] private float attackVulnerableStart = 0.85f;
    [Tooltip("攻撃終わりにガード不能になる終了タイミング（0〜1）")]
    [Range(0f, 1f)]
    [SerializeField] private float attackVulnerableEnd   = 0.99f;
    [Tooltip("ON にすると、攻撃が通る隙の間だけキャラ全体を赤色表示します")]
    [SerializeField] private bool debugShowVulnerableWindow = false;

    [Header("攻撃インターバル（秒）")]
    [SerializeField] private float cooldownMin      = 1.0f;
    [SerializeField] private float cooldownMax      = 2.5f;
    [SerializeField] private float comboWindowStart = 0.55f;

    [Header("スタガー時間（秒）")]
    [SerializeField] private float staggerDuration = 1.5f;

    [Header("ガードスタミナ")]
    [SerializeField] private float guardStaminaMax           = 5f;
    [SerializeField] private float guardRecoveryRate         = 1f;
    [SerializeField] private float guardBreakStaggerDuration = 1f;
    [Tooltip("ガードアニメ終了時に最終フレームで静止する時間（秒）")]
    [SerializeField] private float guardLingerTime           = 0.25f;
    [Tooltip("ガードブレイク時の静止時間（秒）。この間は行動不可。")]
    [Range(0f, 3f)]
    [SerializeField] private float guardBreakFreezeTime      = 1.0f;
    [Tooltip("ガード時の小さなノックバック速度（0=なし）")]
    [SerializeField] private float guardKnockbackForce       = 1.8f;
    private float guardKnockbackTimer          = 0f;
    private bool  guardKnockbackCheckedThisHit = false; // ヒット毎1回だけノックバック
    private float guardStamina;
    private bool  guardBroken;
    private bool  autoGuard;
    private float guardHoldTimer    = 0f;
    private bool     prevAutoGuard     = false; // 前フレームのguard状態（遷移検知用）
    private bool     isGuardLingering  = false; // ガード余韻中フラグ
    private Coroutine _guardLingerCo   = null;  // 余韻コルーチン参照（強制停止用）

    // ---- 性格システム ----
    [Header("性格タイプ")]
    [SerializeField] private EnemyType enemyType = EnemyType.Attacker;
    public EnemyType CurrentType => enemyType;

    // 行動重み（attack : parry : feint）
    private float wAttack = 0.6f, wParry = 0.2f, wFeint = 0.2f;
    // 性格別パラメータ
    private float hesitationChance  = 0.10f;
    private float hesitationDuration= 0.45f;
    private float dodgeChance       = 0f;
    private float dodgeSpeed        = 4f;
    private float dodgeDuration     = 0.4f;
    private float lureAttackChance  = 0.20f;
    private float lureMinRetreatTime= 0.6f;
    private float counterAttackChance= 0.30f;
    private float feintTrickProb_type= 0.30f; // feintReactionChance

    // 引き込み・カウンター用
    private float retreatElapsed;
    private bool  lurePrimed;
    private bool  playerWasAttacking;
    // パリィ判定：ヒット瞬間に入ったときだけ1回チェックするためのフラグ
    private bool  parryCheckedThisHit = false;
    private float counterCooldown;

    [Header("パリィ／フェイント確率")]
    [Tooltip("パリィ成功時に生成するエフェクト Prefab（SpriteEffectPlayer をアタッチしたもの）")]
    [SerializeField] private GameObject parryEffectPrefab;
    [Tooltip("被弾寸前にパリィを試みる確率（0-1）")]
    [SerializeField] private float parryAttemptProb = 0.25f;
    [SerializeField] private float parryCooldown    = 1.5f;
    [Tooltip("攻撃開始時にフェイントにする確率（0-1）")]
    [SerializeField] private float feintProb        = 0.2f;
    [SerializeField] private float feintDuration    = 0.55f;
    private float parryCooldownTimer;
    private float parryAliveTimer;
    private bool  isParrying;
    private bool  attackWasParried = false; // パリィされた攻撃はダメージ無効・アニメは続行
    private bool  parrySuccessHandled;
    private bool  parryStateEntered;
    private bool  parryCounterReady;
    private bool  isFeinting;
    private float feintTimer;

    // ---- オプションアクション状態 ----
    private bool  isShouting          = false;
    private float shoutCooldown       = 0f;
    private bool  isJumpAttacking     = false;
    private float jumpAttackCooldown  = 0f;
    private bool  isDashing           = false;
    private float dashCooldown        = 0f;
    private bool  isDashAttacking     = false;
    private float dashAttackCooldown  = 0f;
    private bool  isThrowing          = false;
    private float throwCooldown       = 0f;
    private bool  isStrongAttacking   = false;
    private float strongAttackCooldown = 0f;
    private bool  isAirAttacking      = false;
    private float airAttackCooldown   = 0f;
    private bool  isHealing           = false;
    private float healCooldown        = 0f;
    private bool  isOnWall            = false;
    [SerializeField] private float parriedStaggerDuration = 1f;
    [SerializeField] private float parryWhiffDuration     = 0.4f;
    private float staggerTimer;
    private float parryWhiffTimer;

    [Header("オプションアクション")]
    // ---- DASH ----
    [Tooltip("DASH を使用する（Animator に Dash Trigger が必要）")]
    [SerializeField] private bool  canDash              = false;
    [SerializeField] private float dashCooldownTime     = 4f;
    [Tooltip("Approach 中に毎秒 DASH を出す確率")]
    [SerializeField] private float dashChance           = 0.20f;
    [Tooltip("ダッシュ中の移動速度")]
    [SerializeField] private float dashSpeed            = 10f;
    [Tooltip("ダッシュ継続時間（秒）")]
    [SerializeField] private float dashDuration         = 0.35f;

    // ---- DASH ATTACK ----
    [Tooltip("DASH ATTACK を使用する（Animator に DashAttack Trigger が必要）")]
    [SerializeField] private bool  canDashAttack            = false;
    [SerializeField] private float dashAttackCooldownTime   = 5f;
    [Tooltip("DecideAction 時に DASH ATTACK を選ぶ確率")]
    [SerializeField] private float dashAttackChance         = 0.30f;
    [Tooltip("ダメージを発生させるタイミング（秒）。FPS12なら7フレーム目 = 0.5）")]
    [SerializeField] private float dashAttackHitTime = 0.5f;

    // ---- THROW（手裏剣）----
    [Tooltip("THROW（手裏剣投擲）を使用する（Animator に Throw Trigger が必要）")]
    [SerializeField] private bool  canThrow             = false;
    [SerializeField] private float throwCooldownTime    = 5f;
    [Tooltip("Approach 中に毎秒 THROW を出す確率")]
    [SerializeField] private float throwChance          = 0.25f;
    [Tooltip("この距離以上のときだけ投げる（近すぎると投げない）")]
    [SerializeField] private float throwMinRange        = 2.5f;

    // ---- エフェクト＆プロジェクタイル参照 ----
    [Tooltip("ダッシュ時に足元に生成するダストエフェクト Prefab")]
    [SerializeField] private GameObject dustEffectPrefab;
    [Tooltip("投擲する手裏剣 Prefab（ShurikenProjectile.cs を持つ）")]
    [SerializeField] private GameObject shurikenPrefab;

    // ---- STRONG ATTACK ----
    [Tooltip("STRONG ATTACK を使用する（Animator に StrongAttack Trigger が必要）")]
    [SerializeField] private bool  canStrongAttack          = false;
    [SerializeField] private float strongAttackCooldownTime = 7f;
    [Tooltip("DecideAction 時に STRONG ATTACK を選ぶ確率")]
    [SerializeField] private float strongAttackChance       = 0.20f;

    // ---- SHOUT ----
    [Tooltip("SHOUT アニメを使用する（Animator に Shout Trigger が必要）")]
    [SerializeField] private bool  canShout           = false;
    [Tooltip("SHOUT の再発動までのクールダウン（秒）")]
    [SerializeField] private float shoutCooldownTime  = 10f;
    [Tooltip("Approach 中に毎秒 SHOUT を出す確率")]
    [SerializeField] private float shoutChance        = 0.12f;

    [Tooltip("JUMP ATTACK を使用する（Animator に JumpAttack Trigger が必要）")]
    [SerializeField] private bool  canJumpAttack          = false;
    [Tooltip("JUMP ATTACK の再発動までのクールダウン（秒）")]
    [SerializeField] private float jumpAttackCooldownTime = 6f;
    [Tooltip("DecideAction 時に JUMP ATTACK を選ぶ確率")]
    [SerializeField] private float jumpAttackChance       = 0.25f;
    [Tooltip("ジャンプの初速（上方向）")]
    [SerializeField] private float jumpForce              = 9f;
    [Tooltip("着地ダメージの有効距離（通常の hitRange より広め）")]
    [SerializeField] private float jumpAttackHitRange     = 3.5f;

    // ---- AIR ATTACK ----
    [Tooltip("AIR ATTACK を使用する（Animator に AirAttack Trigger が必要）")]
    [SerializeField] private bool  canAirAttack          = false;
    [SerializeField] private float airAttackCooldownTime = 5f;
    [Tooltip("DecideAction / Approach 中に選ぶ確率")]
    [SerializeField] private float airAttackChance       = 0.25f;
    [Tooltip("AIR ATTACK 時の上方向ジャンプ初速")]
    [SerializeField] private float airAttackJumpForce    = 5f;
    [Tooltip("AIR ATTACK のダメージ有効距離")]
    [SerializeField] private float airAttackHitRange     = 2.5f;

    // ---- HEAL ----
    [Tooltip("HEALING を使用する（startHp が 2 以上で有効）")]
    [SerializeField] private bool  canHeal          = false;
    [SerializeField] private float healCooldownTime = 15f;
    [Tooltip("Approach/Wait 中に毎秒 HEAL を試みる確率")]
    [SerializeField] private float healChance       = 0.08f;
    [Tooltip("HP がこの割合以下になると回復を試みる（0.0〜1.0）")]
    [SerializeField] private float healHpThreshold  = 0.6f;

    // ---- WALL BEHAVIOR ----
    [Tooltip("壁に当たったとき WALL CONTACT → WALL SLIDE → WALL JUMP で突破する")]
    [SerializeField] private bool  canWallBehavior   = false;
    [Tooltip("壁検知レイキャスト距離")]
    [SerializeField] private float wallDetectDist    = 0.55f;
    [Tooltip("WALL SLIDE の持続時間（秒）")]
    [SerializeField] private float wallSlideTime     = 0.45f;
    [Tooltip("WALL SLIDE 中の落下速度")]
    [SerializeField] private float wallSlideSpeed    = 2.5f;
    [Tooltip("WALL JUMP の水平速度倍率")]
    [SerializeField] private float wallJumpSpeedMult = 1.6f;

    [Header("リスタート")]
    [SerializeField] private float restartDelay = 2.5f;

    // ---- HP ----
    [Header("HP")]
    [Tooltip("開始時の HP（1=従来の1撃死。2以上で HEALING アクションが活きます）")]
    [SerializeField] private int startHp = 1;
    private int hp;
    private int maxHp;
    public bool IsDead => hp <= 0;

    // ---- スタンバイモード（MultiEnemyManager から制御）----
    private bool  isStandby;
    [HideInInspector] public Vector3 standbyTargetPos;
    private float standbyWanderOffset;
    private float standbyWanderTimer;
    private float standbyWanderTarget;
    [SerializeField] private float standbyWanderRange = 0.6f;  // 前後の揺れ幅
    [SerializeField] private float standbyWanderSpeedMin = 0.8f;
    [SerializeField] private float standbyWanderSpeedMax = 2.0f;
    [SerializeField] private float standbyStopDistance = 0.25f;
    [SerializeField] private float standbyResumeDistance = 0.75f;
    private bool standbyHoldingPosition;

    // ---- スタンバイ フェーズ制御 ----
    private enum StandbyPhase { Cruise, Hold, Lunge, Retreat }
    private StandbyPhase _sbPhase      = StandbyPhase.Cruise;
    private float        _sbPhaseTimer = 0f;
    private float        _sbVelX       = 0f;  // スムージング済み速度（ガガガ防止）
    [Tooltip("スタンバイ中にプレーヤーから保ちたい距離")]
    [SerializeField] private float standbyIdealDist      = 5.0f;
    [Tooltip("この幅内に収まれば「到着」とみなす")]
    [SerializeField] private float standbyDistTolerance  = 0.8f;
    [Tooltip("スタンバイ静止の最小時間（秒）")]
    [SerializeField] private float standbyHoldTimeMin    = 0.5f;
    [Tooltip("スタンバイ静止の最大時間（秒）")]
    [SerializeField] private float standbyHoldTimeMax    = 2.0f;
    [Tooltip("踏み込み（シュッと前進）が起きる確率")]
    [SerializeField] private float standbyLungeChance    = 0.35f;
    [Tooltip("踏み込み速度")]
    [SerializeField] private float standbyLungeSpeed     = 6.0f;
    [Tooltip("踏み込みで近づく目標距離（ここまで来たら即後退）")]
    [SerializeField] private float standbyLungeCloseDist = 2.2f;
    [Tooltip("踏み込みのタイムアウト（秒）")]
    [SerializeField] private float standbyLungeMaxTime   = 0.5f;
    [Tooltip("後退が起きる確率")]
    [SerializeField] private float standbyRetreatChance  = 0.40f;
    [Tooltip("後退速度")]
    [SerializeField] private float standbyRetreatSpeed   = 3.5f;
    [Tooltip("後退持続時間（秒）")]
    [SerializeField] private float standbyRetreatTime    = 0.6f;
    [Tooltip("速度スムージング係数（大きいほど素早く追従・小さいほどなめらか）")]
    [SerializeField] private float standbyVelSmooth      = 10f;

    [Tooltip("ON の敵は MultiEnemyManager の Standby 指示と検知待ちを無視して通常AIで追いかける")]
    [SerializeField] public bool forceChase = false;

    [Header("検知範囲")]
    [Tooltip("この距離以内にプレーヤーが入ると追跡を開始（0=無効、常に追跡）")]
    [SerializeField] private float detectionRange = 10f;
    private bool isDetected = false;

    /// <summary>検知範囲を無視して即チェイス開始（BackSpawner から呼ぶ）</summary>
    public void ForceDetect() => isDetected = true;

    /// <summary>true=スタンバイ（移動のみ）、false=通常AI</summary>
    public void SetStandbyMode(bool standby)
    {
        isStandby = standby && !forceChase;
        if (isStandby)
        {
            // 攻撃・パリィ系の状態をリセット
            comboStep         = 0;
            comboQueued       = false;
            isParrying        = false;
            parryCounterReady = false;
            isFeinting        = false;
            isLunging         = false;
            isQuickStep       = false;
            isShouting        = false;
            isJumpAttacking   = false;
            isDashing         = false;
            isDashAttacking   = false;
            isThrowing        = false;
            isStrongAttacking = false;
            isAirAttacking    = false;
            isHealing         = false;
            isOnWall          = false;
            if (anim != null)
            {
                anim.SetInteger(ComboHash, 0);
                anim.SetBool(GuardHash, false);
            }
            state         = State.Approach;
            _sbPhase      = StandbyPhase.Cruise;
            _sbPhaseTimer = 0f;
            _sbVelX       = 0f;
        }
        timer = Random.Range(cooldownMin, cooldownMax);
    }

    public void SetEnemyType(EnemyType type)
    {
        enemyType = type;
        ApplyStatsForType(type);
        timer = Random.Range(cooldownMin, cooldownMax);
    }

    void ApplyStatsForType(EnemyType type)
    {
        // ※ speed / parryAttemptProb / feintProb / parryCooldown / feintTrickProb は
        //    Inspector で個別設定するため上書きしない。
        //    行動の重み・性格パラメータのみ変更する。
        switch (type)
        {
            case EnemyType.ParrySpammer:
                wAttack = 0.20f; wParry = 0.70f; wFeint = 0.10f;
                hesitationChance = 0.55f;
                feintTrickProb_type = 0.80f; lureAttackChance = 0.35f;
                dodgeChance = 0f; counterAttackChance = 0.50f;
                break;
            case EnemyType.Attacker:
                wAttack = 0.80f; wParry = 0.10f; wFeint = 0.10f;
                hesitationChance = 0.10f;
                feintTrickProb_type = 0.20f; lureAttackChance = 0.20f;
                dodgeChance = 0f; counterAttackChance = 0.40f;
                break;
            case EnemyType.Feinter:
                wAttack = 0.20f; wParry = 0.10f; wFeint = 0.70f;
                hesitationChance = 0.65f;
                feintTrickProb_type = 0.30f; lureAttackChance = 0.40f;
                dodgeChance = 0f; counterAttackChance = 0.35f;
                break;
            case EnemyType.Rusher:
                wAttack = 0.60f; wParry = 0.20f; wFeint = 0.20f;
                hesitationChance = 0.00f;
                feintTrickProb_type = 0.10f; lureAttackChance = 0.10f;
                dodgeChance = 0f; counterAttackChance = 0.20f;
                break;
            case EnemyType.Careful:
                wAttack = 0.33f; wParry = 0.33f; wFeint = 0.34f;
                hesitationChance = 0.50f;
                feintTrickProb_type = 0.60f; lureAttackChance = 0.65f;
                dodgeChance = 0f; counterAttackChance = 0.55f;
                break;
            case EnemyType.Dodger:
                wAttack = 0.65f; wParry = 0.15f; wFeint = 0.20f;
                hesitationChance = 0.30f;
                feintTrickProb_type = 0.15f; lureAttackChance = 0.75f;
                dodgeChance = 0.75f; dodgeSpeed = 5f; counterAttackChance = 0.60f;
                break;
        }
        // feintTrickProb は Inspector 値を優先（上書きしない）
        // feintTrickProb_type はタイプ変更時のデフォルト参照のみに使用
    }

    public void ResetForNewRound()
    {
        hp              = maxHp > 0 ? maxHp : 1;
        guardStamina    = guardStaminaMax;
        guardBroken     = false;
        autoGuard       = false;
        staggerTimer    = 0f;
        parryWhiffTimer = 0f;
        isShouting         = false;
        isJumpAttacking    = false;
        isDashing          = false;
        isDashAttacking    = false;
        isThrowing         = false;
        shoutCooldown      = 0f;
        jumpAttackCooldown = 0f;
        dashCooldown         = 0f;
        dashAttackCooldown   = 0f;
        throwCooldown        = 0f;
        isStrongAttacking    = false;
        strongAttackCooldown = 0f;
        isAirAttacking       = false;
        airAttackCooldown    = 0f;
        isHealing            = false;
        healCooldown         = 0f;
        isOnWall             = false;
        state                = State.Approach;
        timer           = Random.Range(cooldownMin, cooldownMax);
        if (anim != null) { anim.speed = 1f; anim.SetBool(DeadHash, false); anim.SetInteger(ComboHash, 0); }
        if (rb  != null)  rb.isKinematic = false;
        foreach (var col in GetComponents<Collider2D>()) col.isTrigger = false;
    }

    // ---- コンポーネント ----
    private Rigidbody2D    rb;
    private Animator       anim;
    private SpriteRenderer sr;
    private Color          originalSpriteColor = Color.white;
    private IDamageable    playerDamageable;

    // ---- ステートマシン ----
    private enum State { Approach, PreAttack, Attack, Stagger, Wait }
    private State state = State.Approach;

    private float timer;
    private float spacingDirTimer;
    private float spacingDir; // -1=下がる, 0=止まる, 1=寄る
    private bool  isLunging;
    private bool  isRetreating;
    private float retreatTimer;
    private bool  isQuickStep;
    private float quickStepTimer;
    private float quickStepCooldown;
    [SerializeField] private float quickStepProb      = 0.4f;  // 近すぎた時に素早く下がる確率
    [SerializeField] private float quickStepSpeed     = 3.5f;
    [SerializeField] private float quickStepDuration  = 0.25f;
    [SerializeField] private float quickStepCooldownTime = 1.5f;
    private int   comboStep;
    private bool  comboQueued;
    private int   maxCombo;
    private int   lastHitComboStep = -1;

    // ---- Animator ハッシュ ----
    private static readonly int SpeedHash    = Animator.StringToHash("Speed");
    private static readonly int ComboHash    = Animator.StringToHash("AttackCombo");
    private static readonly int GuardHash    = Animator.StringToHash("Guard");
    private static readonly int HurtHash     = Animator.StringToHash("Hurt");
    private static readonly int RunSpeedHash = Animator.StringToHash("RunSpeedMult");
    private static readonly int DeadHash     = Animator.StringToHash("Dead");
    private static readonly int ParryHash      = Animator.StringToHash("Parry");
    private static readonly int FeintHash      = Animator.StringToHash("Feint");
    private static readonly int ShoutHash       = Animator.StringToHash("Shout");
    private static readonly int JumpAttackHash  = Animator.StringToHash("JumpAttack");
    private static readonly int DashHash         = Animator.StringToHash("Dash");
    private static readonly int DashAttackHash   = Animator.StringToHash("DashAttack");
    private static readonly int ThrowHash        = Animator.StringToHash("Throw");
    private static readonly int StrongAttackHash = Animator.StringToHash("StrongAttack");
    private static readonly int AirAttackHash   = Animator.StringToHash("AirAttack");
    private static readonly int HealHash        = Animator.StringToHash("Heal");
    private static readonly int HealFailHash    = Animator.StringToHash("HealFail");
    private static readonly int WallContactHash = Animator.StringToHash("WallContact");
    private static readonly int WallSlideHash   = Animator.StringToHash("WallSlide");
    private static readonly int WallJumpHash    = Animator.StringToHash("WallJump");

    // ---- 相手（プレーヤー）参照 ----
    private IAttacker  playerAttacker;
    private PlayerMove playerMove;
    private bool       wasFeinting;
    [Tooltip("プレーヤーのフェイントに騙される確率")]
    [SerializeField] private float feintTrickProb = 0.5f;

    // ---- ごり押し検知 ----
    [Header("ごり押し検知（連続攻撃へのパリィ強化）")]
    [Tooltip("前の攻撃から何秒以内に次が来たら「連続」とカウントするか")]
    [SerializeField] private float gorillaCooldownTime = 1.5f;
    [Tooltip("連続2回目のパリィ確率（Inspector の parryAttemptProb より大きい値が有効）")]
    [SerializeField] private float gorillaParryProb2   = 0.15f;
    [Tooltip("連続3回目のパリィ確率")]
    [SerializeField] private float gorillaParryProb3   = 0.50f;
    [Tooltip("連続4回目以降のパリィ確率")]
    [SerializeField] private float gorillaParryProb4   = 0.85f;
    private int   gorillaPressCount      = 0;   // 連続攻撃カウント
    private float gorillaCooldownTimer   = 0f;  // リセットタイマー
    private bool  prevPlayerAtHitMoment  = false; // 立ち上がりエッジ検知用

    bool HasParam(string name)
    {
        if (anim == null) return false;
        foreach (var p in anim.parameters) if (p.name == name) return true;
        return false;
    }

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
        attackWasParried = true;
        comboQueued      = false;
        autoGuard        = false;
        guardHoldTimer   = 0f;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);

        // パリィ成功 → ガードゲージを50%減らす
        guardStamina -= guardStaminaMax * 0.5f;
        Debug.Log($"★ 敵パリィされた！ ガードゲージ残量={guardStamina:F1}/{guardStaminaMax:F1}");

        if (guardStamina <= 0f)
        {
            // ゲージ0 → ガードブレイク（Hurt アニメに切り替える必要があるため攻撃キャンセル）
            guardStamina     = 0f;
            attackWasParried = false;
            comboStep        = 0;
            lastHitComboStep = -1;
            if (anim != null) anim.SetInteger(ComboHash, 0);
            Camera.main?.GetComponent<CameraParryEffect>()?.TriggerZoom(player);
            StartCoroutine(GuardBreak());
        }
        // ゲージ残存 → 攻撃アニメはそのまま最後まで再生（HandleCombo が自動終了を検知）
        // comboStep・state は触らない。アニメ終了時に HandleCombo が comboStep=0 にする。
    }

    // ---- IDamageable ----
    public bool IsGuarding
    {
        get
        {
            if (guardBroken) return false;
            if (isFeinting) return false;
            if (parryWhiffTimer > 0f) return false;
            if (IsInAttackVulnerableWindow) return false;
            if (isGuardLingering) return false; // 余韻中はガード判定なし（無敵防止）
            if (autoGuard) return true;
            if (anim == null) return false;
            // 現在or次のステートがGuardならガード扱い（遷移中でも守れる）
            if (anim.GetCurrentAnimatorStateInfo(0).IsName("Guard")) return true;
            if (anim.IsInTransition(0) && anim.GetNextAnimatorStateInfo(0).IsName("Guard")) return true;
            return false;
        }
    }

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

        bool guarding = IsInAttackVulnerableWindow ? false : IsGuarding;

        if (guardBroken)
        {
            hp = 0;
            StartCoroutine(HurtThenDie());
            return;
        }

        // パリィ中の被弾は成功扱い（アニメ遷移ラグ対策）
        if (isParrying)
        {
            if (!parrySuccessHandled && playerAttacker != null)
            {
                parrySuccessHandled = true;
                playerAttacker.OnParried();
                if (Random.value < 0.7f)
                {
                    parryCounterReady = true;
                    timer = 0f;
                    Debug.Log("★ 敵パリィ成功（被弾検知）→ 反撃！");
                }
                else
                {
                    Debug.Log("★ 敵パリィ成功（被弾検知・見送り）");
                }
            }
            return;
        }

        if (guarding)
        {
            guardStamina -= amount;
            Debug.Log($"敵ガード！ スタミナ={guardStamina}");
            if (guardStamina <= 0f)
            {
                guardStamina = 0f;
                // ガード解除 → パリィ成功と同じカメラズームを発動
                Camera.main?.GetComponent<CameraParryEffect>()?.TriggerZoom(player);
                StartCoroutine(GuardBreak());
            }
            return;
        }

        hp -= amount;
        Debug.Log($"敵被弾！ HP={hp}");
        if (hp <= 0) StartCoroutine(HurtThenDie());
    }

    IEnumerator GuardBreak()
    {
        guardBroken = true;
        autoGuard   = false;
        StopGuardLinger();                             // 余韻中なら即解除
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        state = State.Stagger;
        timer = guardBreakStaggerDuration;
        if (anim != null)
        {
            anim.speed = 1f;                           // 速度必ずリセット
            anim.SetBool(GuardHash, false);
            anim.SetTrigger(HurtHash);
        }
        Debug.Log("敵ガードブレイク！");

        // Hurt ステートに入るまで待つ（タイムアウト 0.3s）
        float waitHurt = 0.3f;
        while (waitHurt > 0f && (anim == null || !anim.GetCurrentAnimatorStateInfo(0).IsName("Hurt")))
        {
            waitHurt -= Time.unscaledDeltaTime;
            yield return null;
        }

        // Hurt アニメを 0.5s 以内に再生し終わる速度に調整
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
        if (anim != null) anim.speed = 1f; // スタガー中のスロー/フリーズを即解除
        staggerTimer    = 0f;
        parryWhiffTimer = 0f;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        state = State.Stagger;
        if (anim != null)
        {
            anim.SetBool(GuardHash,    false);
            anim.SetInteger(ComboHash, 0);
            anim.SetTrigger(HurtHash);
        }
        yield return new WaitUntil(() =>
            anim == null ||
            anim.GetCurrentAnimatorStateInfo(0).IsName("Hurt") == false ||
            anim.GetCurrentAnimatorStateInfo(0).normalizedTime >= 0.9f);
        yield return new WaitForSeconds(0.1f);

        float feetY = GetComponent<Collider2D>() is Collider2D c ? c.bounds.min.y : transform.position.y;

        WideColliderForDeath();
        rb.isKinematic = true;
        foreach (var col in GetComponents<Collider2D>()) col.isTrigger = true;
        if (anim != null) anim.SetBool(DeadHash, true);
        Debug.Log("★ 敵死亡！");

        StartCoroutine(PinSpriteBottomToGround(feetY));
        StartCoroutine(FreezeDeadAnim());
    }

    // 死亡アニメを1回だけ再生して最終フレームで停止（ループ防止）
    IEnumerator FreezeDeadAnim()
    {
        if (anim == null) yield break;

        // Animator が Dead ステートへ遷移するまで数フレーム待つ
        yield return null;
        yield return null;
        if (anim == null) yield break;

        // 遷移後のステートのクリップ長を取得（ステート名に依存しない）
        float clipLen = anim.GetCurrentAnimatorStateInfo(0).length;
        if (clipLen <= 0.05f) clipLen = 1f; // 取得失敗時フォールバック

        // クリップ1周分（90%）だけ待つ
        yield return new WaitForSeconds(clipLen * 0.9f);

        if (anim == null) yield break;

        // Dead bool を false に戻す → "Any State → Dead" の再遷移を防ぐ
        anim.SetBool(DeadHash, false);
        // 最終フレームで停止
        anim.speed = 0f;
    }

    // =========================================================
    void Start()
    {
        rb   = GetComponent<Rigidbody2D>();
        anim = GetComponent<Animator>();
        sr   = GetComponent<SpriteRenderer>();
        if (sr != null) originalSpriteColor = sr.color;

        if (player == null)
        {
            var pm = FindFirstObjectByType<PlayerMove>();
            if (pm != null) { player = pm.transform; playerDamageable = pm; playerAttacker = pm; playerMove = pm; }
        }
        else
        {
            playerDamageable = player.GetComponent<IDamageable>();
            playerAttacker   = player.GetComponent<IAttacker>();
            playerMove       = player.GetComponent<PlayerMove>();
        }

        // プレーヤーに押されないよう mass を大きくする（摩擦衝突で動かないように）
        if (rb != null) rb.mass = 100f;

        maxHp        = startHp;
        hp           = startHp;
        timer        = Random.Range(cooldownMin, cooldownMax);
        guardStamina = guardStaminaMax;
        if (GetComponent<GuardStaminaGauge>() == null) gameObject.AddComponent<GuardStaminaGauge>();
        ApplyStatsForType(enemyType);
        if (GetComponent<EnemyTypeTestUI>() == null) gameObject.AddComponent<EnemyTypeTestUI>().Setup(this);
    }

    void Update()
    {
        if (IsDead) return;

        // ---- プレーヤー死亡時：他のすべてに優先して完全停止 ----
        if (PlayerMove.PlayerIsDead)
        {
            // 慣性を含む全ての動きを停止
            if (rb != null) rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            // 攻撃・パリィ・コンボ状態を全リセット
            comboStep         = 0;
            comboQueued       = false;
            isParrying        = false;
            parryCounterReady = false;
            isFeinting        = false;
            isLunging         = false;
            isQuickStep       = false;
            isRetreating      = false;
            autoGuard         = false;
            isShouting        = false;
            isJumpAttacking   = false;
            isDashing         = false;
            isDashAttacking   = false;
            isThrowing        = false;
            isStrongAttacking = false;
            isAirAttacking    = false;
            isHealing         = false;
            isOnWall          = false;
            state             = State.Approach;
            if (anim != null)
            {
                anim.SetFloat(SpeedHash, 0f);
                anim.SetBool(GuardHash, false);
                anim.SetInteger(ComboHash, 0);
            }
            // プレーヤー参照もクリア（念のため）
            player = null;
            return;
        }

        if (player == null) return;

        // ---- 検知範囲：プレーヤーが範囲外なら待機（一度検知したら解除しない）----
        if (detectionRange > 0f && !isDetected && !forceChase)
        {
            float detDist = Mathf.Abs(player.position.x - transform.position.x);
            if (detDist > detectionRange)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                if (anim != null) anim.SetFloat(SpeedHash, 0f);
                return;
            }
            isDetected = true;
        }

        // ---- スタンバイモード（フェーズ制御：Cruise / Hold / Lunge / Retreat）----
        if (isStandby && !forceChase)
        {
            UpdateFacing();

            float playerX  = player.position.x;
            float selfX    = transform.position.x;
            float dist     = Mathf.Abs(selfX - playerX);
            float sideSign = (selfX <= playerX) ? -1f : 1f; // プレーヤーから離れる方向

            float targetVelX = 0f;

            switch (_sbPhase)
            {
                case StandbyPhase.Cruise:
                {
                    // 理想距離（standbyIdealDist）へ向かう
                    float idealX = playerX + sideSign * standbyIdealDist;
                    float dx     = idealX - selfX;
                    if (Mathf.Abs(dx) <= standbyDistTolerance)
                    {
                        // 到着 → 静止フェーズへ
                        _sbPhase      = StandbyPhase.Hold;
                        _sbPhaseTimer = Random.Range(standbyHoldTimeMin, standbyHoldTimeMax);
                    }
                    else
                    {
                        targetVelX = Mathf.Sign(dx) * spacingSpeed;
                    }
                    break;
                }
                case StandbyPhase.Hold:
                {
                    // 近づきすぎたら強制クルーズへ（プレーヤーが詰めてきた場合）
                    if (dist < standbyIdealDist - standbyDistTolerance * 2f)
                    {
                        _sbPhase = StandbyPhase.Cruise;
                        break;
                    }
                    targetVelX     = 0f;
                    _sbPhaseTimer -= Time.deltaTime;
                    if (_sbPhaseTimer <= 0f)
                    {
                        // 次のアクションをランダムに決める
                        float roll = Random.value;
                        if (roll < standbyLungeChance)
                        {
                            // 踏み込み：シュッとプレーヤーへ前進
                            _sbPhase      = StandbyPhase.Lunge;
                            _sbPhaseTimer = standbyLungeMaxTime;
                        }
                        else if (roll < standbyLungeChance + standbyRetreatChance)
                        {
                            // 後退：スッと下がる
                            _sbPhase      = StandbyPhase.Retreat;
                            _sbPhaseTimer = standbyRetreatTime;
                        }
                        else
                        {
                            // もう少し静止してから再ロール
                            _sbPhaseTimer = Random.Range(standbyHoldTimeMin, standbyHoldTimeMax);
                        }
                    }
                    break;
                }
                case StandbyPhase.Lunge:
                {
                    // プレーヤーへシュッと踏み込む
                    targetVelX     = Mathf.Sign(playerX - selfX) * standbyLungeSpeed;
                    _sbPhaseTimer -= Time.deltaTime;
                    // 目標距離まで近づいたか、タイムアウト → 即後退
                    if (dist <= standbyLungeCloseDist || _sbPhaseTimer <= 0f)
                    {
                        _sbPhase      = StandbyPhase.Retreat;
                        _sbPhaseTimer = standbyRetreatTime;
                    }
                    break;
                }
                case StandbyPhase.Retreat:
                {
                    // プレーヤーからスッと離れる
                    targetVelX     = sideSign * standbyRetreatSpeed;
                    _sbPhaseTimer -= Time.deltaTime;
                    if (_sbPhaseTimer <= 0f)
                        _sbPhase = StandbyPhase.Cruise;
                    break;
                }
            }

            // 速度スムージング：急激な方向転換を防いでアニメのガガガを解消
            _sbVelX = Mathf.MoveTowards(_sbVelX, targetVelX, standbyVelSmooth * Time.deltaTime);
            rb.linearVelocity = new Vector2(_sbVelX, rb.linearVelocity.y);

            float absVx = Mathf.Abs(_sbVelX);
            if (anim != null)
            {
                anim.SetFloat(SpeedHash, absVx > 0.15f ? absVx : 0f);
                if (absVx > 0.15f)
                {
                    bool fr = player.position.x > transform.position.x;
                    anim.SetFloat(RunSpeedHash, (_sbVelX > 0f) == fr ? 1f : -1f);
                }
                anim.SetBool(GuardHash, false);
            }
            return;
        }

        if (guardBroken)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            return;
        }

        UpdateFacing();

        if (staggerTimer > 0f)
        {
            staggerTimer -= Time.deltaTime;
            if (staggerTimer <= 0f && anim != null)
                anim.speed = 1f;
        }
        if (parryWhiffTimer > 0f) parryWhiffTimer -= Time.deltaTime;
        if (quickStepCooldown > 0f) quickStepCooldown -= Time.deltaTime;

        // スタミナ回復
        if (!autoGuard && guardStamina < guardStaminaMax)
            guardStamina = Mathf.Min(guardStaminaMax, guardStamina + guardRecoveryRate * Time.deltaTime);

        if (parryCooldownTimer  > 0f) parryCooldownTimer  -= Time.deltaTime;
        if (counterCooldown     > 0f) counterCooldown     -= Time.deltaTime;
        if (shoutCooldown       > 0f) shoutCooldown       -= Time.deltaTime;
        if (jumpAttackCooldown  > 0f) jumpAttackCooldown  -= Time.deltaTime;
        if (dashCooldown         > 0f) dashCooldown         -= Time.deltaTime;
        if (dashAttackCooldown   > 0f) dashAttackCooldown   -= Time.deltaTime;
        if (throwCooldown        > 0f) throwCooldown        -= Time.deltaTime;
        if (strongAttackCooldown > 0f) strongAttackCooldown -= Time.deltaTime;
        if (airAttackCooldown    > 0f) airAttackCooldown    -= Time.deltaTime;
        if (healCooldown         > 0f) healCooldown         -= Time.deltaTime;

        // ドッジ：Dodger タイプがプレーヤーの攻撃を回避
        if (dodgeChance > 0f && !isQuickStep && comboStep == 0
            && playerAttacker != null && playerAttacker.IsAtHitMoment
            && Random.value < dodgeChance)
        {
            float toPlayer = player.position.x > transform.position.x ? 1f : -1f;
            isQuickStep       = true;
            quickStepTimer    = dodgeDuration;
            quickStepCooldown = quickStepCooldownTime;
            rb.linearVelocity = new Vector2(-toPlayer * dodgeSpeed, rb.linearVelocity.y);
        }

        // カウンター攻撃：プレーヤーの攻撃が終わった瞬間を狙う
        bool playerAttacking = playerAttacker != null && playerAttacker.IsAttacking;

        // パリィのヒット判定：攻撃が終わったらリセット
        if (!playerAttacking) parryCheckedThisHit = false;

        // ---- ごり押し検知：IsAtHitMoment の立ち上がりエッジ（1回の攻撃につき1カウント）----
        bool playerAtHitNow2 = playerAttacker != null && playerAttacker.IsAtHitMoment;
        if (playerAtHitNow2 && !prevPlayerAtHitMoment)
        {
            gorillaPressCount++;
            gorillaCooldownTimer = gorillaCooldownTime;
            Debug.Log($"[GorillaDet] 連続攻撃カウント={gorillaPressCount}");
        }
        else if (!playerAtHitNow2)
        {
            if (gorillaCooldownTimer > 0f)
            {
                gorillaCooldownTimer -= Time.deltaTime;
                if (gorillaCooldownTimer <= 0f)
                {
                    gorillaPressCount = 0;
                    Debug.Log("[GorillaDet] カウントリセット（間隔空きすぎ）");
                }
            }
        }
        prevPlayerAtHitMoment = playerAtHitNow2;

        // フェイントを挟んだらカウントリセット（フェイント = 読みのある行動）
        bool playerFeintingNow = playerMove != null && playerMove.IsFeinting;
        if (playerFeintingNow && !wasFeinting)
        {
            gorillaPressCount = 0;
            Debug.Log("[GorillaDet] フェイント検知→カウントリセット");
        }

        if (playerWasAttacking && !playerAttacking && counterCooldown <= 0f
            && comboStep == 0 && !isParrying && !isFeinting && state == State.Approach)
        {
            if (Random.value < counterAttackChance)
            {
                counterCooldown = 2f;
                state = State.PreAttack;
                timer = 0.1f;
            }
        }
        playerWasAttacking = playerAttacking;

        // パリィ・フェイント進行
        HandleParry();
        HandleFeint();

        // パリィ試行：攻撃もせず、被弾寸前 & ランダムに成功
        TryStartParry();

        // フェイント検知：騙されると50%でパリィ発動
        bool nowFeinting = playerMove != null && playerMove.IsFeinting;
        if (nowFeinting && !wasFeinting) TryParryOnFeint();
        wasFeinting = nowFeinting;

        // 特殊アクション中は他のすべてをスキップ
        if (isShouting || isJumpAttacking || isDashing || isDashAttacking || isThrowing || isStrongAttacking
            || isAirAttacking || isHealing)
        {
            UpdateAnimator();
            return;
        }

        // オプションアクション発動チェック
        TryShout();
        TryDash();
        TryThrow();
        TryAirAttack();
        TryHeal();
        TryWallBehavior();

        // オートガード先に判定（移動ロジック前に確定して動きを止める）
        // ガードに最低保持時間を設ける（連撃の合間にチラつくのを防ぐ）
        bool wantsGuard = !isParrying && !isFeinting && comboStep == 0 && ShouldAutoGuard();
        if (wantsGuard) guardHoldTimer = 0.4f;            // ガード開始でタイマーセット（0.4s＝アニメループ0.5sより短くエフェクト2回防止）
        else if (guardHoldTimer > 0f) guardHoldTimer -= Time.deltaTime;
        autoGuard = wantsGuard || guardHoldTimer > 0f;    // タイマー中はガード継続

        if (guardKnockbackTimer > 0f) guardKnockbackTimer -= Time.deltaTime;

        // ガードノックバック：ヒット瞬間に1回だけ発生
        bool playerAtHitNow = playerAttacker != null && playerAttacker.IsAtHitMoment;
        if (!playerAtHitNow) guardKnockbackCheckedThisHit = false;
        if (autoGuard && playerAtHitNow && !guardKnockbackCheckedThisHit && guardKnockbackForce > 0f && player != null)
        {
            guardKnockbackCheckedThisHit = true;
            float dir = transform.position.x > player.position.x ? 1f : -1f;
            rb.linearVelocity   = new Vector2(dir * guardKnockbackForce, rb.linearVelocity.y);
            guardKnockbackTimer = 0.15f;
        }

        if (autoGuard)
        {
            // ノックバックタイマー中は速度を維持、終わったら停止
            if (guardKnockbackTimer <= 0f)
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }
        else
        {
            switch (state)
            {
                case State.Approach:  DoApproach();  break;
                case State.PreAttack: DoPreAttack(); break;
                case State.Attack:    DoAttack();    break;
                case State.Stagger:   DoStagger();   break;
                case State.Wait:      DoWait();      break;
            }
        }

        UpdateAnimator();
    }

    bool ShouldAutoGuard()
    {
        if (staggerTimer > 0f || parryWhiffTimer > 0f) return false;
        if (guardBroken || isParrying) return false;
        if (playerAttacker == null) playerAttacker = player.GetComponent<IAttacker>();
        if (playerAttacker == null) { Debug.LogWarning("[敵] playerAttacker null"); return false; }
        if (!playerAttacker.IsAttacking) return false;
        float dist = Mathf.Abs(player.position.x - transform.position.x);
        if (dist > hitRange) return false;
        return true;
    }

    void TryParryOnFeint()
    {
        if (parryAttemptProb <= 0f) return;  // 0 なら完全無効
        if (isParrying || isFeinting || comboStep > 0) return;
        if (guardBroken || staggerTimer > 0f || parryWhiffTimer > 0f) return;
        float dist = Mathf.Abs(player.position.x - transform.position.x);
        if (dist > hitRange) return;
        if (Random.value >= feintTrickProb) { Debug.Log("敵：フェイント見破り"); return; }

        isParrying          = true;
        parrySuccessHandled = false;
        parryStateEntered   = false;
        parryCooldownTimer  = parryCooldown;
        parryAliveTimer     = 0.8f;
        rb.linearVelocity   = new Vector2(0f, rb.linearVelocity.y);
        if (HasParam("Parry")) anim.SetTrigger(ParryHash);
        Debug.Log("敵：フェイントに騙されてパリィ！");
    }

    void TryStartParry()
    {
        if (parryAttemptProb <= 0f) return;  // 0 なら完全無効
        if (isParrying || isFeinting || comboStep > 0) return;
        if (guardBroken) return;
        if (parryCooldownTimer > 0f) return;
        if (playerAttacker == null || !playerAttacker.IsAtHitMoment) return;
        float dist = Mathf.Abs(player.position.x - transform.position.x);
        if (dist > hitRange) return;

        // ヒット瞬間に入った最初の1回だけ確率チェック（毎フレームチェックすると
        // 0.1 設定でも 20フレーム×10% = 実質88% になってしまうため）
        if (parryCheckedThisHit) return;
        parryCheckedThisHit = true;

        // ごり押し段階に応じてパリィ確率を上昇させる
        // 1回目：通常確率、2回目：15%以上、3回目：50%以上、4回目以降：85%以上
        float effectiveProb;
        if      (gorillaPressCount <= 1) effectiveProb = parryAttemptProb;
        else if (gorillaPressCount == 2) effectiveProb = Mathf.Max(parryAttemptProb, gorillaParryProb2);
        else if (gorillaPressCount == 3) effectiveProb = Mathf.Max(parryAttemptProb, gorillaParryProb3);
        else                             effectiveProb = Mathf.Max(parryAttemptProb, gorillaParryProb4);

        if (gorillaPressCount > 1)
            Debug.Log($"[GorillaDet] パリィ確率={effectiveProb:P0}（連続{gorillaPressCount}回目）");

        if (Random.value >= effectiveProb) return;

        isParrying          = true;
        parrySuccessHandled = false;
        parryStateEntered   = false;
        parryCooldownTimer  = parryCooldown;
        parryAliveTimer     = 0.8f;
        rb.linearVelocity   = new Vector2(0f, rb.linearVelocity.y);
        if (HasParam("Parry")) anim.SetTrigger(ParryHash);
    }

    void HandleParry()
    {
        if (!isParrying) return;

        // 安全弁：タイマー経過で必ず解除
        parryAliveTimer -= Time.deltaTime;
        if (parryAliveTimer <= 0f)
        {
            isParrying = false;
            parryStateEntered = false;
            if (!parrySuccessHandled) parryWhiffTimer = parryWhiffDuration;
            return;
        }

        if (anim == null) return;
        var info = anim.GetCurrentAnimatorStateInfo(0);
        if (info.IsName("Parry"))
        {
            parryStateEntered = true;
            if (!parrySuccessHandled && playerAttacker != null && playerAttacker.IsAttacking)
            {
                parrySuccessHandled = true;
                playerAttacker.OnParried();
                gorillaPressCount = 0; // パリィ成功でカウントリセット
                Debug.Log("[GorillaDet] パリィ成功→カウントリセット");

                // パリィエフェクトを自分とプレーヤーの中間点に生成
                if (parryEffectPrefab != null)
                {
                    Vector3 effectPos = (transform.position + player.position) * 0.5f;
                    effectPos.z = 0f;
                    var fx = Instantiate(parryEffectPrefab, effectPos, Quaternion.identity);
                    fx.transform.localScale = parryEffectPrefab.transform.localScale * 5f;
                }
                // 70%で反撃、30%は見送り（遊び）
                if (Random.value < 0.7f)
                {
                    parryCounterReady = true;
                    timer = 0f; // クールダウン即無視で直ちに攻撃へ
                    Debug.Log("★ 敵パリィ成功 → 反撃！");
                }
                else
                {
                    Debug.Log("★ 敵パリィ成功（見送り）");
                }
            }
            if (info.normalizedTime >= 0.95f)
            {
                isParrying = false;
                if (!parrySuccessHandled) parryWhiffTimer = parryWhiffDuration;
            }
        }
        else if (parryStateEntered)
        {
            isParrying = false;
            if (!parrySuccessHandled) parryWhiffTimer = parryWhiffDuration;
        }
    }

    void HandleFeint()
    {
        if (!isFeinting) return;
        feintTimer -= Time.deltaTime;
        if (feintTimer <= 0f)
        {
            isFeinting = false;
            timer = Random.Range(0.3f, 0.8f);
            state = State.Wait;
        }
    }

    // =========================================================
    void DoApproach()
    {
        if (isParrying || isFeinting)
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            return;
        }

        float dist     = Mathf.Abs(player.position.x - transform.position.x);
        float toPlayer = player.position.x > transform.position.x ? 1f : -1f;

        // クイックステップ中
        if (isQuickStep)
        {
            quickStepTimer -= Time.deltaTime;
            rb.linearVelocity = new Vector2(-toPlayer * quickStepSpeed, rb.linearVelocity.y);
            if (quickStepTimer <= 0f) isQuickStep = false;
            return;
        }

        // 近すぎ → 確率でシュッと下がる
        if (dist < idealDistMin && quickStepCooldown <= 0f && comboStep == 0
            && !isRetreating && Random.value < quickStepProb)
        {
            isQuickStep        = true;
            quickStepTimer     = quickStepDuration;
            quickStepCooldown  = quickStepCooldownTime;
            spacingDir         = 0f;
            spacingDirTimer    = 0f;
            rb.linearVelocity  = new Vector2(-toPlayer * quickStepSpeed, rb.linearVelocity.y);
            return;
        }
        float useSpeed = spacingSpeed;
        float moveDir;

        // プレーヤーがこちらを向いているか（対面 = true、背中 = false）
        bool playerFacingMe = IsPlayerFacingMe();

        // 対面時は hold を大幅に増やし、lunge を消す
        float activeHoldProb  = playerFacingMe ? Mathf.Min(holdProb * 3f, 0.9f) : holdProb;
        float activeLungeProb = playerFacingMe ? 0f : lungeProb;

        // ── ゾーン1：離れすぎ ──
        if (dist > farDistMax)
        {
            if (playerFacingMe)
            {
                // 対面中：全速ダッシュしない。じわじわ寄るだけ
                rb.linearVelocity = new Vector2(toPlayer * spacingSpeed, rb.linearVelocity.y);
            }
            else
            {
                // 背中向き：全速追跡
                moveDir  = toPlayer;
                useSpeed = speed;
                timer   -= Time.deltaTime;
                rb.linearVelocity = new Vector2(moveDir * useSpeed, rb.linearVelocity.y);
            }
            return;
        }

        // ── ゾーン2：理想間合い外（遠め）→ じわじわ前進 ──
        if (dist > idealDistMax)
        {
            spacingDirTimer -= Time.deltaTime;
            if (spacingDirTimer <= 0f)
            {
                isLunging = false;
                float r = Random.value;
                if (r < activeHoldProb * 0.5f)
                {
                    spacingDir = 0f;
                    spacingDirTimer = Random.Range(holdTimeMin, holdTimeMax * 0.6f);
                }
                else
                {
                    spacingDir = toPlayer;
                    spacingDirTimer = Random.Range(spacingChangeMin, spacingChangeMax);
                }
            }
            moveDir = spacingDir;
            timer  -= Time.deltaTime;
            rb.linearVelocity = new Vector2(moveDir * useSpeed, rb.linearVelocity.y);
            return;
        }

        // ── ゾーン3：理想間合い（剣道の立ち合い空間）──
        if (dist <= attackRange && timer <= 0f)
        {
            isLunging = false;
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            state = State.PreAttack;
            timer = Random.Range(tensionPauseMin, tensionPauseMax);
            return;
        }

        spacingDirTimer -= Time.deltaTime;
        if (spacingDirTimer <= 0f)
        {
            isLunging = false;
            float r = Random.value;

            bool nearAttackRange = dist <= attackRange + 0.4f;
            float effectiveHoldProb = nearAttackRange
                ? Mathf.Min(activeHoldProb * 1.6f, 0.95f)
                : activeHoldProb;

            if (r < effectiveHoldProb)
            {
                // 見合い：止まって威圧
                spacingDir = 0f;
                spacingDirTimer = Random.Range(holdTimeMin, holdTimeMax);
            }
            else if (r < effectiveHoldProb + activeLungeProb)
            {
                // 踏み込み（対面時は発生しない）
                spacingDir = toPlayer;
                isLunging = true;
                spacingDirTimer = Random.Range(0.2f, 0.4f);
            }
            else
            {
                float bias = Mathf.InverseLerp(idealDistMin, idealDistMax, dist);
                float forwardProb = Mathf.Lerp(0.15f, 0.75f, bias);
                spacingDir = Random.value < forwardProb ? toPlayer : -toPlayer;
                spacingDirTimer = Random.Range(spacingChangeMin, spacingChangeMax);
            }
        }

        moveDir = spacingDir;
        if (isLunging) useSpeed = spacingSpeed * lungeSpeedMult;

        timer -= Time.deltaTime;
        if (timer <= 0f && dist <= attackRange + 0.3f)
        {
            isLunging = false;
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            state = State.PreAttack;
            timer = Random.Range(tensionPauseMin, tensionPauseMax);
            return;
        }

        rb.linearVelocity = new Vector2(moveDir * useSpeed, rb.linearVelocity.y);
    }

    /// <summary>プレーヤーがこの敵の方を向いているか（対面判定）</summary>
    bool IsPlayerFacingMe()
    {
        // playerMove が取れていない場合は再取得を試みる
        if (playerMove == null && player != null)
            playerMove = player.GetComponent<PlayerMove>();
        // それでも null なら「対面中」として慎重に行動（バカっぽい全力疾走を防ぐ）
        if (playerMove == null || player == null) return true;
        bool playerFacingRight = playerMove.FacingRight;
        bool enemyIsToRight    = transform.position.x > player.position.x;
        return playerFacingRight == enemyIsToRight;
    }

    void DoPreAttack()
    {
        float dist     = Mathf.Abs(player.position.x - transform.position.x);
        float toPlayer = player.position.x > transform.position.x ? 1f : -1f;
        float creepVx  = dist > attackRange * 0.8f ? toPlayer * spacingSpeed * 0.4f : 0f;
        rb.linearVelocity = new Vector2(creepVx, rb.linearVelocity.y);
        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            // タメ（Hesitation）：性格に応じて一瞬止まる
            if (hesitationChance > 0f && Random.value < hesitationChance)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                timer = hesitationDuration;
                hesitationChance = 0f; // 同じ攻撃で2回タメしない
                return;
            }
            hesitationChance = GetHesitationForType(enemyType);
            DecideAction();
        }
    }

    float GetHesitationForType(EnemyType t) => t switch
    {
        EnemyType.ParrySpammer => 0.55f,
        EnemyType.Attacker     => 0.10f,
        EnemyType.Feinter      => 0.65f,
        EnemyType.Rusher       => 0.00f,
        EnemyType.Careful      => 0.50f,
        EnemyType.Dodger       => 0.30f,
        _                      => 0.10f,
    };

    void DoAttack()
    {
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        HandleCombo();

        if (comboStep == 0)
        {
            // 攻撃後は後退フェーズへ
            isRetreating = true;
            retreatTimer = postAttackRetreatTime;
            state = State.Wait;
            timer = Random.Range(0.3f, 0.7f);
        }
    }

    void DoStagger()
    {
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        timer -= Time.deltaTime;
        if (timer <= 0f) state = State.Approach;
    }

    void DoWait()
    {
        // 攻撃直後：まず後退してから次の間合いへ
        if (isRetreating)
        {
            retreatTimer   -= Time.deltaTime;
            retreatElapsed += Time.deltaTime;
            float toPlayer  = player.position.x > transform.position.x ? 1f : -1f;
            rb.linearVelocity = new Vector2(-toPlayer * spacingSpeed * 1.3f, rb.linearVelocity.y);

            // 引き込み：後退中にプレーヤーが追いかけてきたら反転攻撃
            float dist = Mathf.Abs(player.position.x - transform.position.x);
            if (!lurePrimed && retreatElapsed >= lureMinRetreatTime)
                lurePrimed = true;

            if (lurePrimed && dist < attackRange + 0.5f && Random.value < lureAttackChance * Time.deltaTime * 3f)
            {
                lurePrimed = false; isRetreating = false; retreatElapsed = 0f;
                state = State.PreAttack; timer = 0.1f;
                return;
            }

            if (retreatTimer <= 0f) { isRetreating = false; lurePrimed = false; retreatElapsed = 0f; }
            return;
        }

        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            timer = Random.Range(cooldownMin, cooldownMax);
            spacingDirTimer = 0f;
            state = State.Approach;
        }
    }

    // =========================================================
    // 行動重みで attack / parry / feint を選択
    void DecideAction()
    {
        // JumpAttack：クールダウン完了＆確率で通常行動に割り込む
        if (canJumpAttack && jumpAttackCooldown <= 0f && HasParam("JumpAttack"))
        {
            float dist = player != null ? Mathf.Abs(player.position.x - transform.position.x) : 999f;
            if (dist > attackRange * 0.8f && Random.value < jumpAttackChance)
            {
                StartCoroutine(ExecuteJumpAttack());
                return;
            }
        }

        // DashAttack：ダッシュしながら攻撃
        if (canDashAttack && dashAttackCooldown <= 0f && HasParam("DashAttack"))
        {
            if (Random.value < dashAttackChance)
            {
                StartCoroutine(ExecuteDashAttack());
                return;
            }
        }

        // AirAttack：ジャンプして空中から攻撃
        if (canAirAttack && airAttackCooldown <= 0f && HasParam("AirAttack"))
        {
            float dist = player != null ? Mathf.Abs(player.position.x - transform.position.x) : 999f;
            if (dist > attackRange * 0.5f && Random.value < airAttackChance)
            {
                StartCoroutine(ExecuteAirAttack());
                return;
            }
        }

        // StrongAttack：大振りの強攻撃
        if (canStrongAttack && strongAttackCooldown <= 0f && HasParam("StrongAttack"))
        {
            if (Random.value < strongAttackChance)
            {
                StartCoroutine(ExecuteStrongAttack());
                return;
            }
        }

        float total = wAttack + wParry + wFeint;
        float r = Random.value * total;
        if (r < wAttack)
        {
            // 通常攻撃
            feintProb = 0f;
            StartCombo();
        }
        else if (r < wAttack + wParry)
        {
            // パリィ狙い：parryAttemptProb が 0 なら攻撃に切り替え
            if (parryAttemptProb <= 0f)
            {
                feintProb = 0f;
                StartCombo();
            }
            else if (!isParrying && parryCooldownTimer <= 0f)
            {
                isParrying = true; parrySuccessHandled = false;
                parryStateEntered = false; parryCooldownTimer = parryCooldown;
                parryAliveTimer = 0.8f;
                if (HasParam("Parry")) anim?.SetTrigger(ParryHash);
                state = State.Approach;
            }
            else
            {
                state = State.Approach;
            }
        }
        else
        {
            // フェイント確定
            feintProb = 1f;
            StartCombo();
        }
    }

    void StartCombo()
    {
        // パリィカウンター：Attack3を直接発動（連撃なし）
        if (parryCounterReady)
        {
            parryCounterReady = false;
            maxCombo          = 3;
            comboStep         = 3;
            comboQueued       = false;
            lastHitComboStep  = -1;
            if (anim != null)
            {
                anim.SetInteger(ComboHash, 3);
                anim.CrossFade("Attack3", 0.15f, 0); // 0.15秒のブレンドで間を作る
            }
            state = State.Attack;
            return;
        }

        // フェイント判定
        if (Random.value < feintProb && HasParam("Feint"))
        {
            isFeinting = true;
            feintTimer = feintDuration;
            if (anim != null) anim.SetTrigger(FeintHash);
            return;
        }

        maxCombo    = Random.Range(1, 4);
        comboStep   = 1;
        comboQueued = maxCombo >= 2;
        if (anim != null) anim.SetInteger(ComboHash, 1);
        state = State.Attack;
    }

    void HandleCombo()
    {
        if (comboStep == 0 || anim == null) return;

        AnimatorStateInfo info = anim.GetCurrentAnimatorStateInfo(0);
        if (!info.IsName("Attack" + comboStep)) return;

        float t = info.normalizedTime;

        // ヒット判定（hitTiming = Inspector で調整可能）
        if (comboStep != lastHitComboStep && t >= hitTiming)
        {
            lastHitComboStep = comboStep;
            TryDealDamage();
        }

        if (comboQueued && t >= comboWindowStart && comboStep < maxCombo && comboStep < 3)
        {
            comboStep++;
            comboQueued = comboStep < maxCombo && comboStep < 3;
            anim.SetInteger(ComboHash, comboStep);
            return;
        }

        if (t >= 0.99f)
        {
            comboStep        = 0;
            comboQueued      = false;
            lastHitComboStep = -1;
            attackWasParried = false; // アニメ終了でフラグクリア
            anim.SetInteger(ComboHash, 0);
        }
    }

    void TryDealDamage()
    {
        if (attackWasParried) { Debug.Log("[TryDealDamage] パリィ済みのため無効"); return; }
        if (player == null) return;
        float dist = Mathf.Abs(player.position.x - transform.position.x);
        if (dist > hitRange) return;
        // 相打ち：相手もヒット瞬間なら双方無効
        if (playerAttacker != null && playerAttacker.IsAtHitMoment)
        {
            Debug.Log("★ 相打ち（敵側）！");
            return;
        }
        playerDamageable?.TakeDamage(1);
    }

    // =========================================================
    //  オプションアクション：DASH
    // =========================================================
    void TryDash()
    {
        if (!canDash || isDashing || dashCooldown > 0f) return;
        if (isParrying || isFeinting || comboStep > 0)  return;
        if (guardBroken || staggerTimer > 0f)           return;
        if (state != State.Approach)                    return;
        if (player == null)                             return;

        float dist = Mathf.Abs(player.position.x - transform.position.x);
        // 攻撃レンジより少し遠め〜farDistMax の間でダッシュ
        if (dist < attackRange + 0.3f || dist > farDistMax) return;

        if (Random.value < dashChance * Time.deltaTime)
            StartCoroutine(ExecuteDash());
    }

    IEnumerator ExecuteDash()
    {
        isDashing    = true;
        dashCooldown = dashCooldownTime;

        float toPlayer = player.position.x > transform.position.x ? 1f : -1f;
        SpawnDustEffect();
        if (HasParam("Dash")) anim?.SetTrigger(DashHash);

        float elapsed = 0f;
        while (elapsed < dashDuration)
        {
            elapsed += Time.deltaTime;
            if (player == null) break;
            float dist = Mathf.Abs(player.position.x - transform.position.x);
            if (dist <= attackRange) break; // 攻撃レンジに入ったら止まる
            rb.linearVelocity = new Vector2(toPlayer * dashSpeed, rb.linearVelocity.y);
            yield return null;
        }

        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        isDashing = false;
        state     = State.Approach;
    }

    // =========================================================
    //  オプションアクション：DASH ATTACK
    // =========================================================
    IEnumerator ExecuteDashAttack()
    {
        isDashAttacking    = true;
        dashAttackCooldown = dashAttackCooldownTime;

        float toPlayer = player != null
            ? (player.position.x > transform.position.x ? 1f : -1f)
            : 1f;

        SpawnDustEffect();
        if (HasParam("DashAttack")) anim?.SetTrigger(DashAttackHash);

        float elapsed  = 0f;
        float duration = 0.4f;
        bool  hitDealt = false;

        // ヒットタイミング（Inspector で設定した秒数）
        float hitTime = dashAttackHitTime;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            if (player == null) break;

            float dist = Mathf.Abs(player.position.x - transform.position.x);

            // 当たり判定：7フレーム目のタイミングで1回（距離チェックも行う）
            if (!hitDealt && elapsed >= hitTime)
            {
                hitDealt = true;
                if (dist <= hitRange)
                {
                    if (playerAttacker == null || !playerAttacker.IsAtHitMoment)
                        playerDamageable?.TakeDamage(1);
                    else
                        Debug.Log("★ 相打ち（DASH ATTACK）");
                }
            }

            // まだ届いていなければ走り続ける
            rb.linearVelocity = dist > 0.3f
                ? new Vector2(toPlayer * dashSpeed, rb.linearVelocity.y)
                : new Vector2(0f, rb.linearVelocity.y);

            yield return null;
        }

        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        isDashAttacking = false;
        isRetreating    = true;
        retreatTimer    = postAttackRetreatTime;
        state           = State.Wait;
        timer           = Random.Range(0.5f, 1.0f);
    }

    // =========================================================
    //  オプションアクション：THROW（手裏剣）
    // =========================================================
    void TryThrow()
    {
        if (!canThrow || isThrowing || throwCooldown > 0f) return;
        if (isParrying || isFeinting || comboStep > 0)     return;
        if (guardBroken || staggerTimer > 0f)              return;
        if (state != State.Approach && state != State.Wait) return;
        if (player == null)                                return;

        float dist = Mathf.Abs(player.position.x - transform.position.x);
        // 近すぎると投げない、遠すぎても投げない
        if (dist < throwMinRange || dist > farDistMax) return;

        if (Random.value < throwChance * Time.deltaTime)
            StartCoroutine(ExecuteThrow());
    }

    IEnumerator ExecuteThrow()
    {
        isThrowing    = true;
        throwCooldown = throwCooldownTime;

        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        if (HasParam("Throw")) anim?.SetTrigger(ThrowHash);

        // throwReleaseTime のタイミングで手裏剣を発射
        float throwDelay = (throwClip != null) ? throwClip.length * throwReleaseTime : 0.3f;
        yield return new WaitForSeconds(throwDelay);

        // 手裏剣スポーン
        if (shurikenPrefab != null && player != null)
        {
            float toPlayer = player.position.x > transform.position.x ? 1f : -1f;
            float spawnY   = (GetComponent<Collider2D>()?.bounds.max.y ?? transform.position.y) * 0.7f
                           + transform.position.y * 0.3f;
            var spawnPos   = new Vector3(transform.position.x + toPlayer * 0.4f, spawnY, 0f);

            var go = Instantiate(shurikenPrefab, spawnPos, Quaternion.identity);
            var proj = go.GetComponent<ShurikenProjectile>();
            proj?.Init(toPlayer, player);
        }

        // アニメの残りを待つ
        float remain = (throwClip != null) ? throwClip.length * (1f - throwReleaseTime) : 0.2f;
        yield return new WaitForSeconds(remain);
        isThrowing = false;
        state      = State.Wait;
        timer      = Random.Range(0.8f, 1.5f);
    }

    // ---- 手裏剣クリップを一時キャッシュ ----
    // ※ ExecuteThrow が length を参照するためフィールドとして保持
    [SerializeField] private AnimationClip throwClip;
    [Tooltip("手裏剣を発射するタイミング（0=アニメ開始直後、1=アニメ終了時）")]
    [Range(0f, 1f)]
    [SerializeField] private float throwReleaseTime = 0.5f;

    // =========================================================
    //  ダストエフェクトを足元にスポーン
    // =========================================================
    void SpawnDustEffect()
    {
        if (dustEffectPrefab == null) return;
        float groundY = GetComponent<Collider2D>()?.bounds.min.y ?? transform.position.y;
        var dust = Instantiate(dustEffectPrefab,
            new Vector3(transform.position.x, groundY, transform.position.z),
            Quaternion.identity);
        // キャラと同じ向きに反転
        if (sr != null)
        {
            var dustSr = dust.GetComponent<SpriteRenderer>();
            if (dustSr != null) dustSr.flipX = sr.flipX;
        }
    }

    // =========================================================
    //  オプションアクション：STRONG ATTACK
    // =========================================================
    IEnumerator ExecuteStrongAttack()
    {
        isStrongAttacking    = true;
        strongAttackCooldown = strongAttackCooldownTime;

        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        if (HasParam("StrongAttack")) anim?.SetTrigger(StrongAttackHash);

        float toPlayer = player != null
            ? (player.position.x > transform.position.x ? 1f : -1f)
            : 1f;

        // 前半：ためながらじわじわ前進（大振りのモーション）
        float windUp  = 0.45f;
        float elapsed = 0f;
        while (elapsed < windUp)
        {
            elapsed += Time.deltaTime;
            rb.linearVelocity = new Vector2(toPlayer * spacingSpeed * 0.25f, rb.linearVelocity.y);
            yield return null;
        }

        // ヒット判定（通常攻撃より少し広い範囲）
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        if (player != null)
        {
            float dist = Mathf.Abs(player.position.x - transform.position.x);
            if (dist <= hitRange * 1.2f)
            {
                if (playerAttacker == null || !playerAttacker.IsAtHitMoment)
                    playerDamageable?.TakeDamage(1);
                else
                    Debug.Log("★ 相打ち（STRONG ATTACK）");
            }
        }

        // 後半：アニメ終了まで静止
        yield return new WaitForSeconds(0.45f);

        isStrongAttacking = false;
        isRetreating      = true;
        retreatTimer      = postAttackRetreatTime * 1.3f; // 大振り後は少し長めに後退
        state             = State.Wait;
        timer             = Random.Range(1.0f, 1.8f);
    }

    // =========================================================
    //  オプションアクション：SHOUT
    // =========================================================
    void TryShout()
    {
        if (!canShout || isShouting || shoutCooldown > 0f) return;
        if (isParrying || isFeinting || comboStep > 0)     return;
        if (guardBroken || staggerTimer > 0f)              return;
        // Approach / Wait 状態のときだけ（攻撃直前などでは叫ばない）
        if (state != State.Approach && state != State.Wait) return;
        if (player == null) return;

        float dist = Mathf.Abs(player.position.x - transform.position.x);
        // 近すぎるときは叫ばない（理想間合い以遠）
        if (dist < idealDistMin * 1.2f) return;

        if (Random.value < shoutChance * Time.deltaTime)
            StartCoroutine(ExecuteShout());
    }

    IEnumerator ExecuteShout()
    {
        isShouting    = true;
        shoutCooldown = shoutCooldownTime;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);

        if (HasParam("Shout")) anim?.SetTrigger(ShoutHash);

        // アニメーションステートに入るまで少し待つ
        yield return new WaitForSeconds(0.1f);

        // Shout ステートが終わるまで待機
        float timeout = 3f;
        float elapsed = 0f;
        while (elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            if (anim == null) break;
            var info = anim.GetCurrentAnimatorStateInfo(0);
            if (info.IsName("Shout") && info.normalizedTime >= 0.9f) break;
            // すでに別ステートに遷移していたら終了とみなす
            if (!info.IsName("Shout") && elapsed > 0.3f) break;
            yield return null;
        }

        isShouting = false;
    }

    // =========================================================
    //  オプションアクション：JUMP ATTACK
    // =========================================================
    IEnumerator ExecuteJumpAttack()
    {
        isJumpAttacking    = true;
        jumpAttackCooldown = jumpAttackCooldownTime;
        state              = State.Attack; // 攻撃中扱いにしてコンボなどを止める

        float groundY  = transform.position.y;
        float targetX  = player != null ? player.position.x : transform.position.x;
        float dx       = targetX - transform.position.x;

        // 飛翔時間から水平速度を計算
        float jumpDuration = 0.65f;
        float vx = dx / jumpDuration;

        // アニメ再生してジャンプ
        if (HasParam("JumpAttack")) anim?.SetTrigger(JumpAttackHash);
        rb.linearVelocity = new Vector2(vx, jumpForce);

        // ── 上昇フェーズを待つ ──
        yield return new WaitForSeconds(0.1f);

        // ── 着地を待つ（降下して元の高さに戻ったら着地）──
        float timeout = 2f;
        float elapsed = 0f;
        bool  landed  = false;
        while (elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            // 降下中かつ地面近辺 → 着地
            if (rb.linearVelocity.y <= 0.5f && transform.position.y <= groundY + 0.4f)
            {
                landed = true;
                break;
            }
            yield return null;
        }

        // ── 着地処理 ──
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);

        if (landed && player != null)
        {
            float dist = Mathf.Abs(player.position.x - transform.position.x);
            if (dist <= jumpAttackHitRange)
            {
                // 相打ちチェック
                if (playerAttacker == null || !playerAttacker.IsAtHitMoment)
                    playerDamageable?.TakeDamage(1);
                else
                    Debug.Log("★ 相打ち（JUMP ATTACK）");
            }
        }

        yield return new WaitForSeconds(0.25f);

        isJumpAttacking = false;
        isRetreating    = true;
        retreatTimer    = postAttackRetreatTime;
        state           = State.Wait;
        timer           = Random.Range(0.5f, 1.2f);
    }

    // =========================================================
    //  オプションアクション：AIR ATTACK
    // =========================================================
    void TryAirAttack()
    {
        if (!canAirAttack || isAirAttacking || airAttackCooldown > 0f) return;
        if (isParrying || isFeinting || comboStep > 0)                  return;
        if (guardBroken || staggerTimer > 0f)                           return;
        if (state != State.Approach)                                     return;
        if (player == null)                                              return;

        float dist = Mathf.Abs(player.position.x - transform.position.x);
        // 攻撃レンジより少し遠め〜それほど遠くない距離でのみ使用
        if (dist < attackRange * 0.5f || dist > farDistMax * 0.8f) return;

        if (Random.value < airAttackChance * Time.deltaTime)
            StartCoroutine(ExecuteAirAttack());
    }

    IEnumerator ExecuteAirAttack()
    {
        isAirAttacking    = true;
        airAttackCooldown = airAttackCooldownTime;
        state             = State.Attack;

        float groundY  = transform.position.y;
        float toPlayer = player != null
            ? (player.position.x > transform.position.x ? 1f : -1f)
            : 1f;

        if (HasParam("AirAttack")) anim?.SetTrigger(AirAttackHash);
        // 前方に短く跳躍
        rb.linearVelocity = new Vector2(toPlayer * speed * 1.2f, airAttackJumpForce);

        yield return new WaitForSeconds(0.1f);

        // 着地または一定時間後に判定
        bool  hitDealt = false;
        float timeout  = 1.5f;
        float elapsed  = 0f;
        while (elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            if (player == null) break;

            float dist = Mathf.Abs(player.position.x - transform.position.x);
            if (!hitDealt && dist <= airAttackHitRange)
            {
                hitDealt = true;
                if (playerAttacker == null || !playerAttacker.IsAtHitMoment)
                    playerDamageable?.TakeDamage(1);
                else
                    Debug.Log("★ 相打ち（AIR ATTACK）");
            }
            // 着地判定（下降中かつほぼ元の高さ）
            if (rb.linearVelocity.y <= 0f && transform.position.y <= groundY + 0.3f) break;
            yield return null;
        }

        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        isAirAttacking = false;
        isRetreating   = true;
        retreatTimer   = postAttackRetreatTime;
        state          = State.Wait;
        timer          = Random.Range(0.5f, 1.2f);
    }

    // =========================================================
    //  オプションアクション：HEALING
    //  HP が閾値以下のとき HEALING アニメで回復。
    //  既に満タンなら HEALING NO EFFECT アニメを再生。
    // =========================================================
    void TryHeal()
    {
        if (!canHeal || isHealing || healCooldown > 0f)     return;
        if (isParrying || isFeinting || comboStep > 0)      return;
        if (guardBroken || staggerTimer > 0f)               return;
        if (state != State.Approach && state != State.Wait) return;
        if (player == null)                                  return;

        // maxHp が 1 以下なら HP 回復の意味がない（HEALING NO EFFECT は流せる）
        if (maxHp > 1 && (float)hp / maxHp > healHpThreshold) return;

        float dist = Mathf.Abs(player.position.x - transform.position.x);
        if (dist < idealDistMin) return; // 近すぎるときは回復しない

        if (Random.value < healChance * Time.deltaTime)
            StartCoroutine(ExecuteHeal());
    }

    IEnumerator ExecuteHeal()
    {
        isHealing    = true;
        healCooldown = healCooldownTime;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);

        bool willRestore = hp < maxHp;

        if (willRestore)
        {
            // HP を回復できる → HEALING アニメ
            if (HasParam("Heal")) anim?.SetTrigger(HealHash);
        }
        else
        {
            // すでに満タン（または maxHp=1）→ HEALING NO EFFECT アニメ
            if (HasParam("HealFail")) anim?.SetTrigger(HealFailHash);
        }

        yield return new WaitForSeconds(0.1f);

        // アニメ終了まで待機
        string targetState = willRestore ? "Heal" : "HealFail";
        float  timeout     = 4f;
        float  elapsed     = 0f;
        while (elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            if (anim == null) break;
            var info = anim.GetCurrentAnimatorStateInfo(0);
            if (info.IsName(targetState) && info.normalizedTime >= 0.85f) break;
            if (!info.IsName(targetState) && elapsed > 0.4f) break; // 別ステートに抜けた
            yield return null;
        }

        // アニメ完了後に HP 回復
        if (willRestore)
        {
            hp = Mathf.Min(hp + 1, maxHp);
            Debug.Log($"★ 敵 HP 回復！ HP={hp}/{maxHp}");
        }
        else
        {
            Debug.Log($"★ 敵 HEALING NO EFFECT（HP={hp}/{maxHp} 満タン）");
        }

        isHealing = false;
        state     = State.Wait;
        timer     = Random.Range(0.5f, 1.0f);
    }

    // =========================================================
    //  オプションアクション：WALL BEHAVIOR
    //  壁に当たったとき WALL CONTACT → WALL SLIDE → WALL JUMP で突破する。
    // =========================================================
    bool DetectWall(float dir)
    {
        if (Mathf.Abs(dir) < 0.1f) return false;
        // 自身の Collider の端から水平にレイキャスト
        var col    = GetComponent<Collider2D>();
        float originY = col != null ? col.bounds.center.y : transform.position.y + 0.5f;
        float originX = transform.position.x;
        // 自分以外のコライダーだけ検出（Enemy・Player レイヤーを除外）
        int mask = ~(LayerMask.GetMask("Enemy") | LayerMask.GetMask("Player") | LayerMask.GetMask("Ignore Raycast"));
        var hit = Physics2D.Raycast(new Vector2(originX, originY), new Vector2(dir, 0), wallDetectDist, mask);
        return hit.collider != null && hit.collider.gameObject != gameObject;
    }

    void TryWallBehavior()
    {
        if (!canWallBehavior || isOnWall) return;
        if (state != State.Approach)      return;
        if (player == null)               return;

        float toPlayer = player.position.x > transform.position.x ? 1f : -1f;
        float dist     = Mathf.Abs(player.position.x - transform.position.x);
        if (dist < attackRange) return; // 攻撃範囲内なら壁乗り越え不要

        if (DetectWall(toPlayer))
            StartCoroutine(ExecuteWallBehavior(toPlayer));
    }

    IEnumerator ExecuteWallBehavior(float wallSide)
    {
        isOnWall = true;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);

        // ── WALL CONTACT ──
        if (HasParam("WallContact")) anim?.SetTrigger(WallContactHash);
        yield return new WaitForSeconds(0.25f);

        // ── WALL SLIDE（ゆっくり落下）──
        if (HasParam("WallSlide")) anim?.SetTrigger(WallSlideHash);
        float slideElapsed = 0f;
        while (slideElapsed < wallSlideTime)
        {
            slideElapsed += Time.deltaTime;
            rb.linearVelocity = new Vector2(wallSide * 0.3f, -wallSlideSpeed);
            yield return null;
        }

        // ── WALL JUMP（反対側 or プレーヤー方向へ跳躍）──
        float jumpDir = player != null
            ? (player.position.x > transform.position.x ? 1f : -1f)
            : -wallSide;

        if (HasParam("WallJump")) anim?.SetTrigger(WallJumpHash);
        rb.linearVelocity = new Vector2(jumpDir * speed * wallJumpSpeedMult, jumpForce * 0.85f);

        // 着地まで待機
        float timeout = 2f;
        float elapsed = 0f;
        float startY  = transform.position.y;
        yield return new WaitForSeconds(0.15f); // 上昇フェーズを少し待つ
        while (elapsed < timeout)
        {
            elapsed += Time.deltaTime;
            if (rb.linearVelocity.y <= 0f && transform.position.y <= startY + 0.4f) break;
            yield return null;
        }

        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        isOnWall = false;
        state    = State.Approach;
    }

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

    void UpdateFacing()
    {
        bool facingRight = player.position.x > transform.position.x;
        if (sr != null)
            sr.flipX = spriteDefaultFacingRight ? !facingRight : facingRight;
    }

    void UpdateAnimator()
    {
        if (anim == null) return;

        // パリィ・フェイント・攻撃・特殊アクション中は移動アニメを出さない
        if (isParrying || isFeinting || comboStep > 0 ||
            isShouting || isJumpAttacking || isDashing || isDashAttacking || isThrowing || isStrongAttacking
            || isAirAttacking || isHealing || isOnWall)
        {
            StopGuardLinger();  // 余韻中なら即キャンセルして行動アニメへ
            anim.SetFloat(SpeedHash, 0f);
            anim.SetBool(GuardHash, false);
            prevAutoGuard = false;
            return;
        }

        if (autoGuard)
        {
            anim.SetBool(GuardHash, true);
            anim.SetFloat(SpeedHash, 0f);
            anim.SetFloat(RunSpeedHash, 1f);

            if (!prevAutoGuard)
            {
                // ガード開始（余韻中でも再度ガードが来たら即リスタート）
                StopGuardLinger();
                anim.speed = 1f;
                anim.CrossFade("Guard", 0f, 0);
            }
            else
            {
                // ガード継続中：最終フレームに達したら停止（ループ防止）
                var gInfo = anim.GetCurrentAnimatorStateInfo(0);
                if (gInfo.IsName("Guard") && gInfo.normalizedTime >= 0.95f)
                    anim.speed = 0f;
            }

            // SpriteRenderer が null になっていたら最後の有効スプライトを守る
            if (sr != null && sr.sprite == null && lastValidSprite != null)
                sr.sprite = lastValidSprite;

            prevAutoGuard = true;
            return;
        }

        if (prevAutoGuard)
        {
            // ガード解除：最終フレームで静止してからアイドルへ
            prevAutoGuard = false;
            _guardLingerCo = StartCoroutine(GuardLinger());
            return;
        }
        prevAutoGuard = false;

        float vx = rb.linearVelocity.x;
        float absVx = Mathf.Abs(vx);
        anim.SetFloat(SpeedHash, absVx > 0.2f ? absVx : 0f);

        if (absVx > 0.2f)
        {
            bool facingRight   = player.position.x > transform.position.x;
            bool movingForward = (vx > 0f) == facingRight;
            anim.SetFloat(RunSpeedHash, movingForward ? 1f : -1f);
        }
    }

    // LateUpdate でスプライトが null になったら最後の有効スプライトを復元
    private Sprite lastValidSprite;
    void LateUpdate()
    {
        if (sr == null) return;
        if (sr.sprite != null)
            lastValidSprite = sr.sprite;   // 有効なスプライトをキャッシュ
        else if (lastValidSprite != null)
            sr.sprite = lastValidSprite;   // null になったら復元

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
    //  デバッグ UI（エディタ専用 / ビルド時は完全除去）
    // =========================================================
#if UNITY_EDITOR
    [Header("─── デバッグ（エディタ専用）───")]
    [Tooltip("ON にすると Game ビューに操作ボタンが出る")]
    [SerializeField] private bool debugMode = false;

    void OnGUI()
    {
        if (!debugMode || !Application.isPlaying) return;
        if (IsDead) return;

        // 敵の頭上をスクリーン座標に変換
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.2f);
        if (sp.z < 0f) return;

        float gx  = sp.x - 82f;
        float gy  = Screen.height - sp.y;   // GUI 座標は Y が逆
        float bw  = 164f;
        float bh  = 22f;
        float gap = 2f;
        int   row = 0;

        Rect B() => new Rect(gx, gy + row++ * (bh + gap), bw, bh);

        // ---- 状態表示 ----
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.Box(new Rect(gx - 2, gy - 68, bw + 4, 66), "");
        GUI.color = Color.white;
        GUI.Label(new Rect(gx, gy - 66, bw, 64),
            $"  [{gameObject.name}]\n" +
            $"  State : {state}  combo:{comboStep}\n" +
            $"  HP    : {hp}/{maxHp}\n" +
            $"  Guard : {guardStamina:F1}/{guardStaminaMax:F1}  broken:{guardBroken}");

        // ---- ガードブレイク中は行動ボタンを全ブロック ----
        if (guardBroken)
        {
            GUI.color = new Color(1f, 0.4f, 0.1f);
            GUI.Label(new Rect(gx, gy + row++ * (bh + gap), bw, bh * 1.5f),
                "  ⛔ ガードブレイク中（行動不可）");
            GUI.color = Color.white;
        }
        else
        {
            // ---- 通常攻撃 ----
            if (GUI.Button(B(), "Attack 1")) DbgForceAttack(1);
            if (GUI.Button(B(), "Attack 2")) DbgForceAttack(2);
            if (GUI.Button(B(), "Attack 3")) DbgForceAttack(3);

            // ---- ガード系 ----
            if (GUI.Button(B(), "Guard Break"))  StartCoroutine(GuardBreak());
            if (GUI.Button(B(), "Parry"))        DbgForceParry();
            if (GUI.Button(B(), "Feint"))        DbgForceFeint();

            // ---- オプション（ON のもののみ表示）----
            if (canDash         && GUI.Button(B(), "Dash"))         StartCoroutine(ExecuteDash());
            if (canDashAttack   && GUI.Button(B(), "Dash Attack"))  StartCoroutine(ExecuteDashAttack());
            if (canJumpAttack   && GUI.Button(B(), "Jump Attack"))  StartCoroutine(ExecuteJumpAttack());
            if (canThrow        && GUI.Button(B(), "Throw"))        StartCoroutine(ExecuteThrow());
            if (canStrongAttack && GUI.Button(B(), "Strong Attack"))StartCoroutine(ExecuteStrongAttack());
            if (canAirAttack    && GUI.Button(B(), "Air Attack"))   StartCoroutine(ExecuteAirAttack());
            if (canHeal         && GUI.Button(B(), "Heal"))         StartCoroutine(ExecuteHeal());
            if (canShout        && GUI.Button(B(), "Shout"))        StartCoroutine(ExecuteShout());
        }

        // ---- ユーティリティ ----
        GUI.color = new Color(1f, 0.4f, 0.4f);
        if (GUI.Button(B(), "Kill")) { hp = 0; StartCoroutine(HurtThenDie()); }
        GUI.color = Color.white;

        bool slow = Time.timeScale < 0.9f;
        if (GUI.Button(B(), slow ? "▶ 通常速度に戻す" : "🐢 スロー (0.3x)"))
            Time.timeScale = slow ? 1f : 0.3f;
    }

    void DbgForceAttack(int step)
    {
        StopAllCoroutines();
        comboStep         = step;
        comboQueued       = false;
        lastHitComboStep  = -1;
        isParrying        = false;
        isFeinting        = false;
        isShouting        = false;
        isDashing         = false;
        isDashAttacking   = false;
        isThrowing        = false;
        isStrongAttacking = false;
        isAirAttacking    = false;
        isHealing         = false;
        guardBroken       = false;   // 安全のためリセット（本来 OnGUI でブロック済み）
        isGuardLingering  = false;
        _guardLingerCo    = null;
        state             = State.Attack;
        if (anim != null)
        {
            anim.speed = 1f;         // speed=0 が残っていても確実にリセット
            anim.SetInteger(ComboHash, step);
            anim.CrossFade("Attack" + step, 0f, 0);
        }
    }

    void DbgForceParry()
    {
        bool hasParry = HasParam("Parry");
        Debug.Log($"[DbgParry] HasParam(Parry)={hasParry}  anim={anim != null}");
        if (!hasParry)
        {
            Debug.LogWarning("[DbgParry] ❌ PandaController に 'Parry' パラメータがありません。\n" +
                             "Tools > Panda > PARRY・FEINT セットアップ を実行してください。");
            return;
        }
        isParrying          = true;
        parrySuccessHandled = false;
        parryStateEntered   = false;
        parryAliveTimer     = 0.8f;
        anim?.SetTrigger(ParryHash);
        Debug.Log("[DbgParry] ✅ Parry トリガー発火");
    }

    void DbgForceFeint()
    {
        bool hasFeint = HasParam("Feint");
        Debug.Log($"[DbgFeint] HasParam(Feint)={hasFeint}  anim={anim != null}");
        if (!hasFeint)
        {
            Debug.LogWarning("[DbgFeint] ❌ PandaController に 'Feint' パラメータがありません。\n" +
                             "Tools > Panda > PARRY・FEINT セットアップ を実行してください。");
            return;
        }
        isFeinting = true;
        feintTimer = feintDuration;
        anim?.SetTrigger(FeintHash);
        Debug.Log("[DbgFeint] ✅ Feint トリガー発火");
    }
#endif
}
