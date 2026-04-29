using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>敵の行動モード</summary>
public enum EnemyBehaviorMode
{
    Standby, // 待機：間合い外で前後にゆらゆらしながら待つ
    Chase,   // 追跡：全員がプレイヤーに迫る
}

/// <summary>
/// 1 vs 多敵システム。
/// Inspector に EnemyAI リストと PlayerMove をセットするだけで動く。
/// 0番が最初のアクティブ、残りはスタンバイ。
/// </summary>
public class MultiEnemyManager : MonoBehaviour
{
    [Header("参照")]
    [SerializeField] private PlayerMove    player;
    [SerializeField] private List<EnemyAI> enemies = new();
    [Tooltip("ON にすると、シーン内のすべてのアクティブな EnemyAI を自動で enemies リストに追加します")]
    [SerializeField] private bool autoCollectEnemies = true;

    [Header("スタンバイ配置")]
    [Tooltip("プレイヤーからスタンバイ敵を離す基本距離")]
    [SerializeField] private float standbyDistance       = 7.0f;
    [Tooltip("プレイヤーにこれ以上近づかせない（絶対最小距離）")]
    [SerializeField] private float minStandbyDistance    = 6.0f;
    [Tooltip("プレイヤーがこの距離動いたら追従位置を更新")]
    [SerializeField] private float targetUpdateThreshold = 0.30f;

    [Header("スタンバイ揺れ（Standby モード時）")]
    [Tooltip("左右に揺れる振れ幅（m）")]
    [SerializeField] private float standbySwayAmount = 0.4f;
    [Tooltip("揺れの速さ（大きいほど速い）")]
    [SerializeField] private float standbySwaySpeed  = 0.8f;

    [Header("追従の遊び（Chase モード時）")]
    [Tooltip("追従時の距離ブレ幅。大きいほど同じ距離を保たなくなる")]
    [SerializeField] private float chaseDistanceJitter = 1.0f;
    [Tooltip("追従目標を更新する最短間隔")]
    [SerializeField] private float chaseReactionMin = 0.15f;
    [Tooltip("追従目標を更新する最長間隔")]
    [SerializeField] private float chaseReactionMax = 0.85f;
    [Tooltip("たまに近づきすぎる確率")]
    [SerializeField] private float chaseOvershootChance = 0.18f;

    [Header("行動モード")]
    [Tooltip("Standby：間合い外で待機  Chase：全員が追いかける")]
    [SerializeField] private EnemyBehaviorMode behaviorMode = EnemyBehaviorMode.Standby;

    [Header("タイムリミット（Standby → Chase 自動切替）")]
    [Tooltip("0 以下なら自動切替なし")]
    [SerializeField] private float chaseTimerDuration = 0f;

    [Header("邪魔攻撃")]
    [Tooltip("この距離以内に入ったら邪魔攻撃を判定")]
    [SerializeField] private float interferenceProximity      = 1.4f;
    [Tooltip("毎秒の発動確率")]
    [SerializeField] private float interferenceChancePerSec   = 0.06f;
    [Tooltip("邪魔後スタンバイに戻るまでの秒数")]
    [SerializeField] private float returnToStandbyDelay       = 3f;
    [Tooltip("邪魔後そのままアクティブ昇格する確率")]
    [SerializeField] private float swapChance                 = 0.30f;

    [Header("交代")]
    [Tooltip("アクティブ死亡後、次が動き出すまでの秒数")]
    [SerializeField] private float promotionDelay = 0.8f;

    [Header("リスタート")]
    [SerializeField] private float restartDelay = 2.5f;

    // ---- 内部状態 ----
    private int   activeIndex        = 0;
    private bool  promotionPending   = false;
    private bool  interferenceActive = false;
    private int   interferingIndex   = -1;
    private bool  restartPending     = false;
    private float chaseTimerRemaining = 0f;

    private float[]   lastTargetPlayerX;
    private Vector3[] cachedStandbyTarget;
    private float[]   standbySwayPhase;     // 敵ごとに位相をずらす
    private float[]   chaseTargetDistance;
    private float[]   chaseReactionTimer;

    private float interferenceTimer = 0f;

    // ---- 公開プロパティ ----
    public EnemyBehaviorMode BehaviorMode     => behaviorMode;
    public float ChaseTimerRemaining          => chaseTimerRemaining;

    // AllEnemiesDefeated 用キャッシュ（毎フレーム Find しないよう間引く）
    private EnemyAI[] _sceneEnemyCache;
    private float     _sceneCacheTimer = 0f;

    public bool AllEnemiesDefeated
    {
        get
        {
            // enemies リストの全員が死亡しているかチェック
            bool hasAny = false;
            foreach (var e in enemies)
            {
                if (e == null) continue;
                hasAny = true;
                if (!e.IsDead) return false;
            }

            // シーン内の全 EnemyAI も確認（2秒ごとにキャッシュ更新）
            if (_sceneEnemyCache == null)
                _sceneEnemyCache = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);

            foreach (var e in _sceneEnemyCache)
            {
                if (e == null) continue;
                hasAny = true;
                if (!e.IsDead) return false;
            }

            return hasAny;
        }
    }

    // =========================================================
    void Start()
    {
        if (player == null) player = FindFirstObjectByType<PlayerMove>();

        // シーン内の全 EnemyAI を自動収集（オプション）
        if (autoCollectEnemies)
        {
            var all = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            foreach (var e in all)
                if (!enemies.Contains(e)) enemies.Add(e);
            Debug.Log($"[MultiEnemyManager] autoCollect: 計 {enemies.Count} 体を登録");
        }

        // シーンキャッシュを初期化
        _sceneEnemyCache = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);

        Setup();
    }

    public void Setup()
    {
        lastTargetPlayerX   = new float[enemies.Count];
        cachedStandbyTarget = new Vector3[enemies.Count];
        standbySwayPhase    = new float[enemies.Count];
        chaseTargetDistance = new float[enemies.Count];
        chaseReactionTimer  = new float[enemies.Count];

        for (int i = 0; i < enemies.Count; i++)
        {
            lastTargetPlayerX[i]   = player ? player.transform.position.x : 0f;
            cachedStandbyTarget[i] = enemies[i] != null
                ? enemies[i].transform.position
                : Vector3.zero;
            standbySwayPhase[i]    = Random.Range(0f, Mathf.PI * 2f); // ランダム位相
            chaseTargetDistance[i] = RandomChaseDistance();
            chaseReactionTimer[i]  = RandomChaseReactionDelay();
        }

        // タイマー初期化
        chaseTimerRemaining = chaseTimerDuration > 0f ? chaseTimerDuration : 0f;

        activeIndex = FindFirstAlive();
        if (activeIndex < 0) return;

        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] == null) continue;
            bool isActive = i == activeIndex;
            enemies[i].SetStandbyMode(!isActive);
            if (isActive) LinkActive(i);
        }

        // 敵同士の Collider 衝突を無視
        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] == null) continue;
            for (int j = i + 1; j < enemies.Count; j++)
            {
                if (enemies[j] == null) continue;
                var ca = enemies[i].GetComponent<Collider2D>();
                var cb = enemies[j].GetComponent<Collider2D>();
                if (ca != null && cb != null)
                    Physics2D.IgnoreCollision(ca, cb, true);
            }
        }

        ForceUpdateStandbyPositions();
    }

    void ForceUpdateStandbyPositions()
    {
        if (player == null) return;
        float playerX = player.transform.position.x;
        int side = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] == null || i == activeIndex || enemies[i].IsDead) continue;
            float sign    = (side % 2 == 0) ? -1f : 1f;
            float dist    = standbyDistance + side * 0.8f;
            float targetX = playerX + sign * Mathf.Max(dist, minStandbyDistance);
            cachedStandbyTarget[i] = new Vector3(targetX, enemies[i].transform.position.y, enemies[i].transform.position.z);
            lastTargetPlayerX[i]   = playerX;
            enemies[i].standbyTargetPos = cachedStandbyTarget[i];
            side++;
        }
    }

    /// <summary>
    /// EnemyBackSpawner などが動的に出現させた敵を登録する。
    /// 登録された敵も AllEnemiesDefeated の判定対象になる。
    /// </summary>
    public void RegisterEnemy(EnemyAI enemy)
    {
        if (enemy == null || enemies.Contains(enemy)) return;
        enemies.Add(enemy);

        // 配列サイズを拡張
        System.Array.Resize(ref lastTargetPlayerX,   enemies.Count);
        System.Array.Resize(ref standbySwayPhase,    enemies.Count);
        System.Array.Resize(ref cachedStandbyTarget, enemies.Count);
        System.Array.Resize(ref chaseTargetDistance, enemies.Count);
        System.Array.Resize(ref chaseReactionTimer,  enemies.Count);

        int i = enemies.Count - 1;
        lastTargetPlayerX[i]   = player ? player.transform.position.x : 0f;
        standbySwayPhase[i]    = Random.Range(0f, Mathf.PI * 2f);
        chaseTargetDistance[i] = RandomChaseDistance();
        chaseReactionTimer[i]  = RandomChaseReactionDelay();
        cachedStandbyTarget[i] = enemy.transform.position;

        // 衝突を無視（既存の敵全員と）
        var cb = enemy.GetComponent<Collider2D>();
        if (cb != null)
        {
            for (int j = 0; j < enemies.Count - 1; j++)
            {
                if (enemies[j] == null) continue;
                var ca = enemies[j].GetComponent<Collider2D>();
                if (ca != null) Physics2D.IgnoreCollision(ca, cb, true);
            }
        }

        // キャッシュを再構築
        _sceneEnemyCache = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        Debug.Log($"[MultiEnemyManager] 敵を追加登録: {enemy.name}（計 {enemies.Count} 体）");
    }

    public void ResetForNewRound()
    {
        foreach (var e in enemies) e.ResetForNewRound();
        promotionPending   = false;
        interferenceActive = false;
        interferingIndex   = -1;
        interferenceTimer  = 0f;
        behaviorMode       = EnemyBehaviorMode.Standby;
        Setup();
    }

    // =========================================================
    //  モード切替（Inspector ボタン / コードから呼ぶ）
    // =========================================================
    public void SetBehaviorMode(EnemyBehaviorMode mode)
    {
        if (behaviorMode == mode) return;
        behaviorMode = mode;

        if (mode == EnemyBehaviorMode.Chase)
        {
            // Chase に切り替え：スタンバイ敵も移動開始させる
            // (SetStandbyMode は維持、ただし近くに来るよう目標を更新)
            ForceUpdateChasePositions();
            Debug.Log("[MultiEnemyManager] → Chase モードに切替");
        }
        else
        {
            ForceUpdateStandbyPositions();
            Debug.Log("[MultiEnemyManager] → Standby モードに切替");
        }
    }

    // =========================================================
    void Update()
    {
        if (restartPending) return;
        if (PlayerMove.PlayerIsDead) return;

        if (AllEnemiesDefeated)
        {
            restartPending = true;
            StartCoroutine(RestartAfterDelay());
            return;
        }

        // タイムリミット処理（Standby → Chase 自動切替）
        if (behaviorMode == EnemyBehaviorMode.Standby && chaseTimerRemaining > 0f)
        {
            chaseTimerRemaining -= Time.deltaTime;
            if (chaseTimerRemaining <= 0f)
            {
                chaseTimerRemaining = 0f;
                SetBehaviorMode(EnemyBehaviorMode.Chase);
            }
        }

        // 1. アクティブ死亡チェック
        if (!promotionPending && activeIndex >= 0 && enemies[activeIndex] != null && enemies[activeIndex].IsDead)
        {
            promotionPending = true;
            if (player != null) player.opponent = null;
            StartCoroutine(PromoteAfterDelay());
        }

        // 2. プレーヤーの opponent をアクティブ敵に毎フレーム同期
        if (activeIndex >= 0 && enemies[activeIndex] != null && !enemies[activeIndex].IsDead && player != null)
            player.opponent = enemies[activeIndex].transform;

        // 3. 邪魔攻撃判定（Standby モードのみ）
        if (behaviorMode == EnemyBehaviorMode.Standby && !interferenceActive && !promotionPending)
            TryInterference();

        // 4. スタンバイ位置追従（モード別）
        if (behaviorMode == EnemyBehaviorMode.Standby)
            UpdateStandbyPositions();
        else
            UpdateChasePositions();
    }

    // =========================================================
    //  昇格
    // =========================================================
    IEnumerator PromoteAfterDelay()
    {
        yield return new WaitForSeconds(promotionDelay);
        PromoteNextEnemy();
        promotionPending = false;
    }

    void PromoteNextEnemy()
    {
        int next = FindNextAlive(activeIndex);
        if (next < 0) return;
        ActivateEnemy(next);
    }

    void ActivateEnemy(int index)
    {
        if (activeIndex >= 0 && activeIndex != index && !enemies[activeIndex].IsDead)
            enemies[activeIndex].SetStandbyMode(true);

        activeIndex = index;
        enemies[index].SetStandbyMode(false);
        LinkActive(index);

        if (interferingIndex == index)
        {
            interferenceActive = false;
            interferingIndex   = -1;
        }
    }

    void LinkActive(int index)
    {
        if (player == null) return;
        player.opponent = enemies[index].transform;
    }

    // =========================================================
    //  邪魔攻撃（Standby モードのみ）
    // =========================================================
    void TryInterference()
    {
        if (interferenceActive) return;
        if (player == null) return;

        float playerX = player.transform.position.x;

        for (int i = 0; i < enemies.Count; i++)
        {
            if (i == activeIndex) continue;
            if (enemies[i] == null || enemies[i].IsDead) continue;

            float dist = Mathf.Abs(enemies[i].transform.position.x - playerX);
            if (dist > interferenceProximity) continue;

            interferenceTimer += Time.deltaTime;
            if (interferenceTimer < 1f) continue;
            interferenceTimer = 0f;

            if (Random.value >= interferenceChancePerSec) continue;

            interferenceActive = true;
            interferingIndex   = i;
            enemies[i].SetStandbyMode(false);
            StartCoroutine(CancelInterference(i));
            break;
        }
    }

    IEnumerator CancelInterference(int index)
    {
        yield return new WaitForSeconds(returnToStandbyDelay);

        if (!enemies[index].IsDead)
        {
            if (Random.value < swapChance)
                ActivateEnemy(index);
            else
                enemies[index].SetStandbyMode(true);
        }

        interferenceActive = false;
        interferingIndex   = -1;
    }

    // =========================================================
    //  Standby モード：間合い外でゆらゆら待機
    // =========================================================
    void UpdateStandbyPositions()
    {
        if (player == null) return;
        float playerX = player.transform.position.x;

        int side = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (i == activeIndex)      continue;
            if (enemies[i] == null)    continue;
            if (enemies[i].IsDead)     continue;
            if (i == interferingIndex) continue;

            // プレイヤーが一定以上動いたら基準位置を更新
            if (Mathf.Abs(playerX - lastTargetPlayerX[i]) >= targetUpdateThreshold)
            {
                lastTargetPlayerX[i] = playerX;
                float sign    = (side % 2 == 0) ? -1f : 1f;
                float dist    = standbyDistance + side * 0.8f;
                float targetX = playerX + sign * Mathf.Max(dist, minStandbyDistance);
                cachedStandbyTarget[i] = new Vector3(
                    targetX,
                    enemies[i].transform.position.y,
                    enemies[i].transform.position.z);
            }

            // 基準位置に sine 波で揺れを加える
            float sway = standbySwayAmount
                * Mathf.Sin(Time.time * standbySwaySpeed + standbySwayPhase[i]);
            enemies[i].standbyTargetPos = cachedStandbyTarget[i] + new Vector3(sway, 0f, 0f);
            side++;
        }
    }

    // =========================================================
    //  Chase モード：全員がプレイヤーに迫る
    // =========================================================
    void ForceUpdateChasePositions()
    {
        if (player == null) return;
        float playerX = player.transform.position.x;
        int side = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] == null || i == activeIndex || enemies[i].IsDead) continue;
            float sign    = (side % 2 == 0) ? -1f : 1f;
            chaseTargetDistance[i] = RandomChaseDistance();
            chaseReactionTimer[i]  = RandomChaseReactionDelay();
            float targetX = playerX + sign * chaseTargetDistance[i];
            cachedStandbyTarget[i] = new Vector3(targetX, enemies[i].transform.position.y, enemies[i].transform.position.z);
            lastTargetPlayerX[i]   = playerX;
            enemies[i].standbyTargetPos = cachedStandbyTarget[i];
            side++;
        }
    }

    void UpdateChasePositions()
    {
        if (player == null) return;
        float playerX = player.transform.position.x;

        int side = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (i == activeIndex)   continue;
            if (enemies[i] == null) continue;
            if (enemies[i].IsDead)  continue;

            chaseReactionTimer[i] -= Time.deltaTime;

            // プレイヤーが動いた、または反応タイミングが来たら目標を更新
            if (Mathf.Abs(playerX - lastTargetPlayerX[i]) >= targetUpdateThreshold
                || chaseReactionTimer[i] <= 0f)
            {
                lastTargetPlayerX[i] = playerX;
                chaseTargetDistance[i] = RandomChaseDistance();
                chaseReactionTimer[i] = RandomChaseReactionDelay();
                float sign    = (side % 2 == 0) ? -1f : 1f;
                float targetX = playerX + sign * chaseTargetDistance[i];
                cachedStandbyTarget[i] = new Vector3(
                    targetX,
                    enemies[i].transform.position.y,
                    enemies[i].transform.position.z);
            }

            float sway = standbySwayAmount * 0.5f
                * Mathf.Sin(Time.time * standbySwaySpeed * 1.4f + standbySwayPhase[i]);
            enemies[i].standbyTargetPos = cachedStandbyTarget[i] + new Vector3(sway, 0f, 0f);
            side++;
        }
    }

    float RandomChaseDistance()
    {
        float baseDistance = Mathf.Max(minStandbyDistance * 0.5f, 1.2f);
        float jitter = Random.Range(-chaseDistanceJitter, chaseDistanceJitter);

        if (Random.value < chaseOvershootChance)
            jitter -= Random.Range(0.4f, chaseDistanceJitter + 0.6f);

        return Mathf.Max(0.7f, baseDistance + jitter);
    }

    float RandomChaseReactionDelay()
    {
        float min = Mathf.Max(0f, Mathf.Min(chaseReactionMin, chaseReactionMax));
        float max = Mathf.Max(min, Mathf.Max(chaseReactionMin, chaseReactionMax));
        return Random.Range(min, max);
    }

    // =========================================================
    IEnumerator RestartAfterDelay()
    {
        yield return new WaitForSeconds(restartDelay);
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // =========================================================
    //  ユーティリティ
    // =========================================================
    int FindFirstAlive()
    {
        for (int i = 0; i < enemies.Count; i++)
            if (enemies[i] != null && !enemies[i].IsDead) return i;
        return -1;
    }

    int FindNextAlive(int current)
    {
        for (int i = 1; i < enemies.Count; i++)
        {
            int idx = (current + i) % enemies.Count;
            if (enemies[idx] != null && !enemies[idx].IsDead) return idx;
        }
        return -1;
    }
}
