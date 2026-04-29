using UnityEngine;

/// <summary>
/// 後ろ（左）から敵を画面外に出現させるトリガー。
/// プレーヤーがトリガーゾーンを通過すると、カメラ左端の外に敵を配置してアクティブ化する。
/// </summary>
public class EnemyBackSpawner : MonoBehaviour
{
    [Header("出現させる敵（Inspector で非アクティブにしておく）")]
    [SerializeField] private EnemyAI[] enemies;

    [Header("出現位置")]
    [Tooltip("ON: カメラ左端の外に自動配置（画面外から走ってくる）\nOFF: プレーヤー基準のオフセット指定")]
    [SerializeField] private bool spawnOffScreen = true;

    [Tooltip("spawnOffScreen = ON のとき、カメラ左端からさらに何ユニット外に出すか（1〜3 推奨）")]
    [SerializeField] private float offScreenMargin = 2f;

    [Tooltip("spawnOffScreen = OFF のとき使用。プレーヤーの左に何ユニット離すか（正の値で指定）")]
    [SerializeField] private float[] spawnOffsets = { 5f, 8f };

    [Tooltip("プレーヤーのY座標にそろえる（地面高さが同じなら ON）")]
    [SerializeField] private bool matchPlayerY = true;

    private bool triggered = false;

    void Start()
    {
        foreach (var e in enemies)
            if (e != null) e.gameObject.SetActive(false);
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (triggered) return;
        var pm = other.GetComponent<PlayerMove>();
        if (pm == null) return;

        triggered = true;

        // カメラ左端のX座標を計算
        float screenLeftX = GetScreenLeftX();

        // MultiEnemyManager があれば追加敵を登録する
        var manager = FindFirstObjectByType<MultiEnemyManager>();

        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] == null) continue;

            Vector3 spawnPos = enemies[i].transform.position;

            if (spawnOffScreen)
            {
                // カメラ左端の外に並べる（敵が複数いれば左にずらして並ぶ）
                spawnPos.x = screenLeftX - offScreenMargin - i * 2f;
            }
            else
            {
                // プレーヤーから左に指定距離
                float offset = i < spawnOffsets.Length ? spawnOffsets[i] : 5f + i * 2f;
                spawnPos.x = pm.transform.position.x - offset;
            }

            if (matchPlayerY)
                spawnPos.y = pm.transform.position.y;

            enemies[i].transform.position = spawnPos;
            enemies[i].gameObject.SetActive(true);
            enemies[i].ForceDetect(); // 検知範囲に関係なく即チェイス開始

            // MultiEnemyManager の全滅判定に含める
            manager?.RegisterEnemy(enemies[i]);

            Debug.Log($"[BackSpawner] {enemies[i].name} を X={spawnPos.x:F1} に出現（画面左端={screenLeftX:F1}）");
        }
    }

    float GetScreenLeftX()
    {
        var cam = Camera.main;
        if (cam == null) return -20f;
        // 左端 = カメラX - (orthographicSize × アスペクト比)
        return cam.transform.position.x - cam.orthographicSize * cam.aspect;
    }
}
